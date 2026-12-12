using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HutongGames.PlayMaker;
using MSCLoader;
using UnityEngine;

// Test-only MSCLoader mod. It has no reference to Winter Together, its catalog
// or the network. The guest only reads native PlayMaker data.
public sealed class Milestones : Mod
{
    public override string ID { get { return "Milestones"; } }
    public override string Name { get { return "Winter Together milestones test"; } }
    public override string Author { get { return "Winter Together"; } }
    public override string Version { get { return "1.0"; } }
    public override Game SupportedGames { get { return Game.MyWinterCar; } }

    private sealed class Field
    {
        public string Name;
        public Func<object> Read;
        public Action<object> Write;
        public Func<object, object> Change;
        public object Start;
    }

    private readonly List<Field> fields = new List<Field>();
    private string logs, previous, baseline, taxiState, stallState;
    private bool host, running, finished, sawBoth, confirmedIdle;
    private PlayMakerFSM taxi, stall;
    private float deadline, sampleAt;

    public override void ModSetup()
    {
        SetupFunction(Setup.OnLoad, Begin);
        SetupFunction(Setup.Update, Check);
        SetupFunction(Setup.OnModDisabled, Restore);
        SetupFunction(Setup.OnMenuLoad, Restore);
    }

    private void Log(string text)
    {
        File.AppendAllText(Path.Combine(logs, "Milestones.log"),
            DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + text + Environment.NewLine);
    }

    private static string PathOf(Component component)
    {
        string path = component.name;
        for (Transform t = component.transform.parent; t != null; t = t.parent)
            path = t.name + "/" + path;
        return path;
    }

    private void Begin()
    {
        string id = Environment.GetEnvironmentVariable("WT_GAMEPLAY_PROFILE");
        if (string.IsNullOrEmpty(id) || !System.Text.RegularExpressions.Regex.IsMatch(id, "^WT[0-9a-f]{10}(host|client)$") ||
            Environment.GetEnvironmentVariable("MWCOOP_PROFIL") != id ||
            Environment.GetEnvironmentVariable("MWCOOP_ARRIEREPLAN") != "1") return;
        string profile = Path.Combine(Path.Combine(Path.Combine(Environment.CurrentDirectory,
            "MWCoop"), "profils"), id);
        if (profile != Environment.GetEnvironmentVariable("MWCOOP_DATA") ||
            !Application.persistentDataPath.Replace('/', '\\').StartsWith(profile + "\\LocalLow\\")) return;
        logs = Path.Combine(profile, "logs");
        host = id.EndsWith("host", StringComparison.Ordinal);
    }

    private void Register()
    {
        var all = Resources.FindObjectsOfTypeAll<PlayMakerFSM>();
        Func<string, string, PlayMakerFSM> find = (path, name) =>
        {
            PlayMakerFSM result = null;
            foreach (var m in all)
                if (m != null && m.FsmName == name && PathOf(m) == path)
                {
                    if (result != null) throw new Exception("Ambiguous " + path);
                    result = m;
                }
            if (result == null) throw new Exception("Missing " + path);
            return result;
        };
        taxi = find("JOBS/TAXIJOB", "Logic");
        stall = find("FleaMarket/SaleTable", "Logic");
        // Only game events can change these three slots during the test.
        Int("CabStage", taxi.FsmVariables.FindFsmInt("JobStage"), false);
        Int("Appointment", taxi.FsmVariables.FindFsmInt("MeetDay"), false);
        Int("RentalDays", stall.FsmVariables.FindFsmInt("RentDays"), false);
        var jokke = find("JOBS/JOKKEJOB", "Save").FsmVariables;
        Int("JokkeStory", jokke.FindFsmInt("StageStory"), true);
        Bool("Kilju", jokke.FindFsmBool("AngryKilju"));
        const string factory = "JOBS/FACTORY/OpeningTimes/LOD1/";
        Int("Tour", find(factory + "Boss/BOSS/BossPIVOT/Functions", "TeachPlayer").FsmVariables.FindFsmInt("Stage"), true);
        Bool("Applied", find(factory + "Secretary/Secretary", "Logic").FsmVariables.FindFsmBool("AppliedAlready"));
        var wood = find("JOBS/HouseWood1/WoodJob1Point", "Logic").FsmVariables.FindFsmFloat("Penalty");
        fields.Add(new Field { Name = "Wood", Read = () => wood.Value, Write = v => wood.Value = (float)v,
            Change = v => (float)v - 0.5f });
        var lists = Resources.FindObjectsOfTypeAll<PlayMakerArrayListProxy>();
        Slot(lists, "JOBS/ADs", "", "Box", 3, 28);
        Slot(lists, "JOBS/ADs", "", "Box", 24, 28);
        Slot(lists, "Systems/HockeyGames", "Points", "Points", 0, 12);
        Slot(lists, "Systems/HockeyGames", "Wins", "Wins", 0, 12);
        Slot(lists, "Systems/HockeyGames", "GoalsMade", "Goals", 0, 12);
        Slot(lists, "Systems/HockeyGames", "Losses", "Losses", 11, 12);
        Log("States taxi=" + taxi.ActiveStateName + " stall=" + stall.ActiveStateName);
    }

    private void Int(string name, FsmInt n, bool simulate)
    {
        var f = new Field { Name = name, Read = () => n.Value, Write = v => n.Value = (int)v };
        if (simulate) f.Change = v => (int)v + 1;
        fields.Add(f);
    }

    private void Bool(string name, FsmBool b)
    {
        fields.Add(new Field { Name = name, Read = () => b.Value, Write = v => b.Value = (bool)v, Change = v => !(bool)v });
    }

    private void Slot(PlayMakerArrayListProxy[] lists, string path, string id, string name, int index, int count)
    {
        PlayMakerArrayListProxy list = null;
        foreach (var candidate in lists)
            if (candidate != null && (candidate.referenceName ?? "") == id && PathOf(candidate) == path)
            {
                if (list != null) throw new Exception("Ambiguous list " + name);
                list = candidate;
            }
        if (list == null || list._arrayList == null || list._arrayList.Count != count)
            throw new Exception("Missing or changed list " + name);
        fields.Add(new Field { Name = name + index, Read = () => list._arrayList[index],
            Write = v => list._arrayList[index] = v,
            Change = v => id == "" ? (object)!(bool)v : (int)v + (id == "Points" ? 2 : 1) });
    }

    private string Sample()
    {
        var text = new StringBuilder();
        foreach (var field in fields)
            text.Append(field.Name).Append('=').Append(Convert.ToString(field.Read(), CultureInfo.InvariantCulture)).Append(',');
        return text.ToString();
    }

    private void Apply()
    {
        taxiState = taxi.ActiveStateName;
        stallState = stall.ActiveStateName;
        if (taxiState != "Off" || (int)fields[0].Read() != 0 || stallState != "State 1" || (int)fields[2].Read() > 0)
            throw new Exception("Expected idle jobs on a new world, found " + taxiState + "/" + stallState);
        baseline = Sample();
        foreach (var f in fields) f.Start = f.Read();
        running = true;
        deadline = Time.realtimeSinceStartup + 4;
        taxi.SendEvent("JOB");
        stall.SendEvent("RENT");
        foreach (var f in fields) if (f.Change != null) f.Write(f.Change(f.Start));
        foreach (var f in fields)
            if (f.Change != null && (!object.Equals(f.Change(f.Start), f.Read()) || object.Equals(f.Start, f.Read())))
                throw new Exception("Unexpected host value " + f.Name);
        Log("Events taxi=" + taxi.ActiveStateName + " stall=" + stall.ActiveStateName + " " + Sample());
    }

    private void Restore()
    {
        if (!running) return;
        running = false;
        foreach (var f in fields) f.Write(f.Start);
        // This PlayMaker version's ChangeState sends an event. Re-enter the
        // previous idle states directly so no cancellation or payment is sent.
        var restore = typeof(Fsm).GetMethod("SwitchState",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        restore.Invoke(taxi.Fsm, new object[] { taxi.Fsm.GetState(taxiState) });
        restore.Invoke(stall.Fsm, new object[] { stall.Fsm.GetState(stallState) });
        if (Sample() != baseline || taxi.ActiveStateName != taxiState || stall.ActiveStateName != stallState)
            throw new Exception("Host state restoration failed");
        Log("Restored " + Sample());
        finished = true;
    }

    private void Check()
    {
        if (logs == null || finished) return;
        try
        {
            if (fields.Count == 0)
            {
                if (!File.Exists(Path.Combine(logs, "milestones.ready"))) return;
                Register();
            }
            string now = Sample();
            if (now != previous)
            {
                Log("Observed " + now);
                previous = now;
                sampleAt = Time.realtimeSinceStartup + 1;
            }
            if (sampleAt > 0 && Time.realtimeSinceStartup >= sampleAt)
            {
                Log("Stable " + now + " taxi=" + taxi.ActiveStateName + " stall=" + stall.ActiveStateName);
                sampleAt = 0;
            }
            if (!host)
            {
                if (taxi.ActiveStateName == "Delay 2" && stall.ActiveStateName == "Wait trigger")
                    sawBoth = true;
                if (sawBoth && !confirmedIdle && taxi.ActiveStateName == "Off" && stall.ActiveStateName == "State 1" &&
                    (int)fields[0].Read() == 0 && (int)fields[2].Read() < 1)
                {
                    confirmedIdle = true;
                    Log("Both idle " + now);
                }
                return;
            }
            if (!running && File.Exists(Path.Combine(logs, "milestones.begin"))) Apply();
            else if (running && (Time.realtimeSinceStartup > deadline || File.Exists(Path.Combine(logs, "milestones.end")))) Restore();
        }
        catch (Exception e)
        {
            finished = true;
            Log("FAILED " + e);
            Restore();
        }
    }
}
