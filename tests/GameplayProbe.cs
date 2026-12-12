using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using MSCLoader;
using HutongGames.PlayMaker;
using UnityEngine;

// This test mod is built only inside a disposable two-game workspace.
// Each game observes its own scene. The marker file starts a fixed sequence,
// never specifies a method name and never contains data from the other game.
public sealed class GameplayProbe : Mod
{
    public override string ID { get { return "WinterTogetherGameplay"; } }
    public override string Name { get { return "Winter Together gameplay checks"; } }
    public override string Author { get { return "Winter Together"; } }
    public override string Version { get { return "1.0"; } }
    public override Game SupportedGames { get { return Game.MyWinterCar; } }

    const string Car = "SORBET(190-200psi)", Door = "DoorRear(right)";
    string part;
    const string Store = "PERAPORTTI/ActiveFunctions/Store/Cashier/StoreCashRegister/CashRegisterLogic";
    readonly CultureInfo culture = CultureInfo.InvariantCulture;
    Assembly coop;
    string dir;
    bool host;
    float start, next;
    int step;
    int handoff;
    int towStep;
    PlayMakerFSM mount;
    GameObject trailer;

    public override void ModSetup()
    {
        SetupFunction(Setup.OnLoad, Begin);
        SetupFunction(Setup.Update, Tick);
        SetupFunction(Setup.OnMenuLoad, End);
        SetupFunction(Setup.OnModDisabled, End);
    }
    void End() { dir = null; }
    void Begin()
    {
        string id = Environment.GetEnvironmentVariable("WT_GAMEPLAY_PROFILE");
        if (string.IsNullOrEmpty(id) || !id.StartsWith("WT") ||
            Environment.GetEnvironmentVariable("MWCOOP_PROFIL") != id ||
            Environment.GetEnvironmentVariable("MWCOOP_ARRIEREPLAN") != "1") return;
        string profile = Path.Combine(Path.Combine(Path.Combine(Environment.CurrentDirectory, "MWCoop"), "profils"), id);
        if (profile != Environment.GetEnvironmentVariable("MWCOOP_DATA") ||
            !Application.persistentDataPath.Replace('/', '\\').StartsWith(profile + "\\LocalLow\\")) return;
        dir = Path.Combine(profile, "logs");
        host = id.EndsWith("host", StringComparison.Ordinal);
        start = -1; step = 0; handoff = 0; towStep = 0;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetType("MWCoop.CoopApi", false) != null) coop = assembly;
        if (coop == null) { Log("ERROR missing base mod"); End(); return; }
        Log("Ready");
    }

    void Log(string line)
    {
        File.AppendAllText(Path.Combine(dir, "GameplayProbe.log"), DateTime.UtcNow.ToString("HH:mm:ss.fff") +
            " " + line.Replace("\r", " ").Replace("\n", " ") + Environment.NewLine);
    }
    object Call(string type, string method, params object[] args)
    {
        Type cls = coop.GetType("MWCoop." + type, true);
        MethodInfo fn = cls.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
        if (fn == null) throw new MissingMethodException(type, method);
        return fn.Invoke(null, args);
    }
    string Pos(Transform t)
    {
        if (t == null) return "missing";
        Vector3 v = t.position;
        return string.Format(culture, "{0:F2},{1:F2},{2:F2}", v.x, v.y, v.z);
    }
    string Cash()
    {
        return FsmVariables.GlobalVariables.FindFsmFloat("PlayerMoney").Value.ToString("F2", culture);
    }
    void StoreVisit()
    {
        var register = (GameObject)Call("Game", "FindAny", Store);
        if (!register) throw new InvalidOperationException("Cannot find register");
        StandAt(register.transform.position + Vector3.up * 0.5f - register.transform.forward);
    }
    void StandAt(Vector3 position)
    {
        var cc = (CharacterController)Call("PlayerSync", "get_LocalController");
        if (!cc || !cc.enabled) throw new InvalidOperationException("Cannot position the player");
        cc.enabled = false;
        try { cc.transform.position = position; }
        finally { cc.enabled = true; }
    }
    void StageTow(float t)
    {
        // Wake the parked Gifu before the base test places the Sorbet. The
        // default test walk can spawn the player against the bumper and push
        // the truck out of reach. Stand between the two hooks for the clicks.
        if (host && towStep == 0)
        {
            var truck = (Rigidbody)Call("VehicleSync", "Body", "GIFU");
            var front = truck.transform.Find("HookFront");
            StandAt(front.position + Vector3.up * 0.5f + truck.transform.right * 4f);
            Log("Tow approach " + Pos(front));
            towStep++;
        }
        if (t < 49) return;
        float clock = 24 + (t - 49) * 2;
        Call("Tow", "Test", "remorque", clock);
        if (!host || towStep >= 3 || clock < (towStep == 1 ? 29f : 33f)) return;
        var a = ((Rigidbody)Call("VehicleSync", "Body", Car)).transform.Find("HookRear");
        var b = ((Rigidbody)Call("VehicleSync", "Body", "GIFU")).transform.Find("HookFront");
        if (towStep == 1)
        {
            var side = Vector3.Cross(Vector3.up, b.position - a.position).normalized;
            StandAt((a.position + b.position) * 0.5f + side + Vector3.up * 0.5f);
        }
        Log("Tow spacing " + towStep++ + " " + Vector3.Distance(a.position, b.position).ToString("F2", culture));
    }
    void FindLoosePart()
    {
        // New profiles randomize the loose parts. Pick a real fixture with
        // an unoccupied mount and a screw instead of assuming a particular VIN.
        string best = null;
        foreach (var f in Resources.FindObjectsOfTypeAll<PlayMakerFSM>())
        {
            if (!f || f.FsmName != "Data" || !f.gameObject.activeInHierarchy) continue;
            var id = f.FsmVariables.FindFsmString("ID");
            var point = f.FsmVariables.FindFsmGameObject("InstallPoint");
            if (id == null || String.IsNullOrEmpty(id.Value) || !id.Value.StartsWith("VIN") ||
                point == null || !point.Value || !point.Value.activeInHierarchy ||
                point.Value.transform.root.name != "CORRIS") continue;
            foreach (var p in point.Value.GetComponents<PlayMakerFSM>())
            {
                var occupied = p.FsmVariables.FindFsmGameObject("ActivePart");
                if (p.FsmName != "Data" || occupied == null || occupied.Value != null ||
                    p.Fsm.GetState("Install 1") == null || p.Fsm.GetState("Install 2") == null) continue;
                bool bolts = false;
                foreach (var b in f.GetComponentsInChildren<PlayMakerFSM>(true))
                    if (b.FsmName == "Screw" && (bool)Call("Parts","IsBolt", b)) bolts = true;
                string key = (bolts ? "0" : "1") + id.Value;
                Log("Candidate " + id.Value + " " + point.Value.name + " bolts=" + bolts);
                if (best == null || string.CompareOrdinal(key, best) < 0) { best = key; mount = p; }
            }
        }
        if (best == null) throw new InvalidOperationException("No suitable Corris mount");
        part = best.Substring(1);
        Log("Fixture " + part);
    }
    PlayMakerArrayListProxy List(string reference)
    {
        var owner = GameObject.Find("/JOBS/AUCTION");
        foreach (var p in owner.GetComponents<PlayMakerArrayListProxy>())
            if (p.referenceName == reference && p._arrayList != null && p._arrayList.Count == 11) return p;
        throw new InvalidOperationException("Missing auction list " + reference);
    }
    void Auction(bool release)
    {
        var paid = List("Purchased")._arrayList;
        trailer = List("Items")._arrayList[9] as GameObject;
        if (!trailer || trailer.name != "CARTRAILER") throw new InvalidOperationException("Missing trailer");
        if (release && host)
        {
            if ((bool)paid[9] || trailer.transform.parent == null || trailer.transform.parent.name != "Disabled")
                throw new InvalidOperationException("Expected an unclaimed trailer");
            // Simulate the host's paid result. The guest must release its own
            // existing object via Winter Together without a local purchase.
            trailer.transform.parent = null;
            paid[9] = true;
        }
        Log("Trailer paid=" + paid[9] + " root=" + (trailer.transform.parent == null) +
            " active=" + trailer.activeInHierarchy + " registered=" + (Call("VehicleSync", "Body", "CARTRAILER") != null));
        var hydro = List("Items")._arrayList[10] as GameObject;
        var key = FsmVariables.GlobalVariables.FindFsmInt("PlayerKeyHydrocopter");
        if (release && host)
        {
            if (!hydro || hydro.name != "HYDROCOPTER" || hydro.transform.parent == null ||
                hydro.transform.parent.name != "Disabled" || (bool)paid[10]) throw new Exception("Unexpected hydrocopter");
            hydro.transform.parent = null;
            paid[10] = true;
            key.Value = 1;
        }
        Log("Hydro paid=" + paid[10] + " root=" + (hydro.transform.parent == null) + " active=" + hydro.activeInHierarchy +
            " registered=" + (Call("VehicleSync", "Body", "HYDROCOPTER") != null) + " key=" + key.Value);
    }
    void Flatbed(int index)
    {
        var tractor = (Rigidbody)Call("VehicleSync", "Body", "KEKMET");
        var bed = (Rigidbody)Call("VehicleSync", "Body", "FLATBED");
        bool coupled = false;
        foreach (var joint in bed.GetComponentsInChildren<Joint>())
            if (joint.connectedBody == tractor) coupled = true;
        Log("Hitch" + index + " " + coupled + " base=" + Call("Jobs", "TestHitched") +
            " tractor=" + Pos(tractor.transform) + " bed=" + Pos(bed.transform));
        var spanner = (string)Call("Props", "FindKey", "spanner set");
        var tool = (Rigidbody)Call("Props", "BodyOf", spanner);
        Log("Loose" + index + " " + Pos(tool.transform) + " item=" + spanner);
    }
    void Handoff(float t)
    {
        if (handoff == 0 && t >= 27) { handoff++; if (!host) Log("Guest approach " + Call("VehicleSync", "TestEnter", Car, false)); }
        if (handoff == 1 && t >= 30) { handoff++; if (!host) Log("Guest driving " + Call("VehicleSync", "TestEnter", Car, true)); }
        if ((handoff == 2 && t >= 33) || (handoff == 3 && t >= 38))
        {
            Log("Handoff" + handoff++ + " " + Pos(((Rigidbody)Call("VehicleSync", "Body", Car)).transform) +
                " " + Call("VehicleSync", "TestMotion", Car));
        }
        if (!host && t >= 34 && t < 37) Call("VehicleSync", "TestLaunch", Car, 1.8f);
        if (handoff == 4 && t >= 39) { handoff++; if (!host) Log("Guest exit " + Call("VehicleSync", "TestExit", Car)); }
    }
    void Tick()
    {
        float now = Time.realtimeSinceStartup;
        if (dir == null || now < next) return;
        next = now + 0.1f;
        try
        {
            if (start < 0)
            {
                if (!File.Exists(Path.Combine(dir, "gameplay.begin"))) return;
                if (!(bool)Call("CoopApi", "get_InGame") || !(bool)Call("CoopApi", "get_InSession") ||
                    host != (bool)Call("CoopApi", "get_IsHost")) throw new Exception("Unexpected session or role");
                start = now;
            }
            float t = now - start;
            if (t < 72) Call("Jobs", "OtherInGame", 20f);
            if (t >= 26 && t < 42) { Handoff(t); return; }
            if (t >= 42) t -= 16;
            if (host && t >= 16 && t < 19.2f) Call("VehicleSync", "TestLaunch", Car, 1.8f);
            if (t >= 45 && t < 72) StageTow(t);
            if (t >= 72 && t < 114 && File.Exists(Path.Combine(dir, "gameplay.flatbed")))
                Call("Jobs", "TestTrailer");
            if (step < at.Length && t >= at[step])
            {
                int index = step++;
                try { Stage(index); }
                catch (Exception e) { Log("ERROR stage " + index + " " + e.GetBaseException().Message); }
            }
        }
        catch (Exception e) { Log("ERROR " + e.GetBaseException().Message); End(); }
    }
    readonly float[] at = {0, 1, 3, 5, 7, 9, 10, 10.8f, 12, 13, 15, 20, 21, 23, 26, 28, 30, 32, 33, 34, 35, 36, 38, 39, 41, 44, 53, 62, 71, 72, 89, 101, 113, 115};
    void Stage(int i)
    {
        switch (i)
        {
            case 0: Log("Balance before " + Cash()); Auction(false); break;
            case 1: if (host) Log("Approach " + Call("VehicleSync", "TestEnter", Car, false)); break;
            case 2:
                var player = host ? ((CharacterController)Call("PlayerSync", "get_LocalController")).transform :
                    (Transform)Call("PlayerSync", "RootOf", 0);
                Log("Player " + Pos(player));
                break;
            case 3: if (host) Log("Enter " + Call("VehicleSync", "TestEnter", Car, true)); break;
            case 4: if (!host) Log("Sit " + Call("Seats", "TestSit", Car, 0)); break;
            case 5: case 10: case 11: case 14:
                Log("Seat" + i + " " + Call("Seats", "RemoteSeatIndex", 1));
                Log("Car" + i + " " + Pos(((Rigidbody)Call("VehicleSync", "Body", Car)).transform) +
                    " " + Call("VehicleSync", "TestMotion", Car));
                Log("Door" + i + " " + Call("CarDoors", "StateOf", Car, Door));
                break;
            case 6: if (host) Log("Open " + Call("CarDoors", "TestOpen", Car, true, Door)); break;
            case 7: if (host) Call("CarDoors", "TestState", Car, "Mouse off", Door); break;
            case 8: Log("Door8 " + Call("CarDoors", "StateOf", Car, Door)); break;
            case 9: if (!host) Log("Close " + Call("CarDoors", "TestOpen", Car, false, Door)); break;
            case 12: if (!host) Log("Leave " + Call("Seats", "TestLeave")); break;
            case 13: if (host) Log("Exit " + Call("VehicleSync", "TestExit", Car)); break;
            case 15: StoreVisit(); Log("Store visit"); FindLoosePart(); break;
            case 16: if (host && part != null) Log("Mount " + Call("Parts", "TestToggle", part)); break;
            case 17: if (!host) Log("Basket " + Call("Stock", "TestCarry", "Sausages", 2)); break;
            case 18: case 19: case 20: if (host && part != null) Log("Tighten " + Call("Parts", "TestBolt", part, true)); break;
            case 21: Log("Stock " + Call("Stock", "State", "Sausages")); break;
            case 22: if (!host) Log("Buy " + Call("Shop", "TestBuy", "Sausages", 2)); break;
            case 23:
                if (part == null) break;
                var fitted = mount.FsmVariables.FindFsmGameObject("ActivePart").Value;
                Log("Bolts " + part + " " + Call("Parts", "BoltState", part));
                foreach (var f in fitted.GetComponents<PlayMakerFSM>())
                    if (f.FsmName == "Data") Log("Fitted " + f.FsmVariables.FindFsmString("ID").Value);
                break;
            case 24: Auction(true); break;
            case 25:
                Log("Balance after " + Cash());
                Log("Bags " + Call("Props", "Ids", "shoppingbag"));
                Auction(false);
                break;
            case 26: case 27: case 28: Auction(false); break;
            case 29: case 30: case 31: case 32: Flatbed(i); break;
            case 33: Log("Done"); End(); break;
        }
    }
}
