using System;
using System.IO;
using System.Reflection;
using MSCLoader;
using UnityEngine;

namespace WinterTogether
{
    // Bind the documented public API after the base mod loads. The standalone game can
    // still load this MSCLoader mod without resolving any third-party game DLL.
    internal sealed class Transport
    {
        internal readonly Func<bool> Active, InGame, Host;
        internal readonly Action<string, Action<int, byte[]>> Listen, Stop;
        internal readonly Action<int, string, byte[]> Send;
        internal readonly Action<Action<int>> AddLeft, RemoveLeft;
        internal readonly Func<int[]> Players;

        private static T Bind<T>(Type api, string name) where T : class
        {
            return (T)(object)Delegate.CreateDelegate(typeof(T), api.GetMethod(name, BindingFlags.Public | BindingFlags.Static));
        }

        internal Transport(Type api)
        {
            Active = Bind<Func<bool>>(api, "get_InSession");
            InGame = Bind<Func<bool>>(api, "get_InGame");
            Host = Bind<Func<bool>>(api, "get_IsHost");
            Listen = Bind<Action<string, Action<int, byte[]>>>(api, "Listen");
            Stop = Bind<Action<string, Action<int, byte[]>>>(api, "StopListening");
            AddLeft = Bind<Action<Action<int>>>(api, "add_PlayerLeft");
            RemoveLeft = Bind<Action<Action<int>>>(api, "remove_PlayerLeft");
            Send = Bind<Action<int, string, byte[]>>(api, "SendTo");
            Players = Bind<Func<int[]>>(api, "PlayerIds");
        }
    }

    public sealed class WinterTogetherMod : Mod
    {
        public override string ID { get { return "WinterTogether"; } }
        public override string Name { get { return "Winter Together"; } }
        public override string Version { get { return GetType().Assembly.GetName().Version.ToString(3); } }
        public override string Author { get { return "Winter Together"; } }
        public override string Description { get { return "Shares world progression in Winter Together. Ctrl+F9 shows session status. Ctrl+Shift+F9 resyncs."; } }
        public override Game SupportedGames { get { return Game.MyWinterCar; } }

        private Transport api;
        private GameWorld world;
        private Catalog fields;
        private Session session;
        private FlatbedCompatibility flatbed;
        private float nextTick, scanAt, listScanAt;
        private bool show, failed, loaded;
        private string logFile;

        public override void ModSetup()
        {
            string data = Environment.GetEnvironmentVariable("MWCOOP_DATA");
            if (!string.IsNullOrEmpty(data))
            {
                logFile = Path.Combine(Path.Combine(data, "logs"), "WinterTogether.log");
                SteamStartup.Install(Log);
                GameCompatibility.Install(Log);
            }
            SetupFunction(Setup.OnLoad, StartWorld);
            SetupFunction(Setup.OnMenuLoad, StopWorld);
            SetupFunction(Setup.OnModDisabled, StopWorld);
            SetupFunction(Setup.OnModEnabled, StartWorld);
            SetupFunction(Setup.Update, Step);
            SetupFunction(Setup.OnGUI, Draw);
        }

        private void Log(string line)
        {
            try
            {
                if (logFile != null)
                    File.AppendAllText(logFile, DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void StartWorld()
        {
            StopWorld();
            loaded = true; failed = false; nextTick = 0;
            string data = Environment.GetEnvironmentVariable("MWCOOP_DATA");
            if (!string.IsNullOrEmpty(data))
            {
                logFile = Path.Combine(Path.Combine(data, "logs"), "WinterTogether.log");
                Log("Winter Together " + Version + " loaded");
            }
        }

        private void StopWorld()
        {
            loaded = false;
            Disconnect();
        }

        private void Disconnect()
        {
            if (session != null)
            {
                api.Stop(ID, Receive);
                api.RemoveLeft(session.Leave);
                Log("Session ended");
            }
            session = null; world = null; fields = null; show = false;
        }

        private void Receive(int sender, byte[] data)
        {
            if (session != null && api.Active() && api.InGame() && api.Host() == session.Host)
                session.Receive(sender, data, Time.realtimeSinceStartup);
        }

        private void Step()
        {
            if (!loaded || failed) return;
            float now = Time.realtimeSinceStartup;
            try
            {
                if (session != null && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                    && Input.GetKeyDown(KeyCode.F9))
                {
                    if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                    {
                        session.Resync(); world.Refresh(); show = true;
                    }
                    else show = !show;
                }
                if (now < nextTick) return;
                nextTick = now + 0.5f;
                if (api == null)
                {
                    foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type type = assembly.GetType("MWCoop.CoopApi", false);
                        if (type != null) { api = new Transport(type); break; }
                    }
                    if (api == null) { nextTick = now + 5; return; }
                }
                if (!api.Active() || !api.InGame()) { Disconnect(); return; }
                if (session != null && api.Host() != session.Host) Disconnect();
                if (session == null)
                {
                    fields = new Catalog();
                    Story.Register(fields);
                    December.Register(fields);
                    world = new GameWorld(fields, api.Active.Method.DeclaringType.Assembly, Log);
                    flatbed = new FlatbedCompatibility(api.Active.Method.DeclaringType.Assembly, Log);
                    session = new Session(api.Host(), fields, world, (id, bytes) => api.Send(id, ID, bytes), Log);
                    api.AddLeft(session.Leave);
                    api.Listen(ID, Receive);
                    scanAt = now + 8;
                    listScanAt = now + 2;
                    string message = (session.Host ? "Host" : "Guest") + " | " + world.Bound + "/" + fields.Count + " fields | schema " + fields.Schema.ToString("X8");
                    Log(message);
                    ModConsole.Print("[Winter Together] " + message + " | Ctrl+F9 for status");
                }
                if (now >= scanAt)
                {
                    if (world.Bound < fields.Count) world.Refresh();
                    scanAt = now + 60;
                }
                if (now >= listScanAt)
                {
                    if (world.Bound < fields.Count && world.RefreshLists()) session.Resync();
                    listScanAt = now + 2;
                }
                flatbed.Check();
                if (!session.Host) world.Progress.Flush();
                session.Tick(now);
            }
            catch (Exception e)
            {
                failed = true;
                Log("Disabled after error: " + e);
                StopWorld();
                ModConsole.Error("Winter Together stopped: " + e.Message);
            }
        }

        private void Draw()
        {
            if (!show || session == null) return;
            var state = session.Host
                ? "Host  |  " + session.Confirmed + "/" + Math.Max(0, api.Players().Length - 1) + " guests acknowledged"
                : (session.Ready ? "Guest  |  Receiving host progress" : "Guest  |  Waiting for host snapshot");
            GUI.Box(new Rect(16, 84, 330, 92), "Winter Together  /  " + Version + "\n" + state +
                "\nFields " + world.Bound + "/" + fields.Count + "     Packets " + session.Packets +
                "\nCtrl+F9  Hide     Ctrl+Shift+F9  Resync");
        }
    }
}
