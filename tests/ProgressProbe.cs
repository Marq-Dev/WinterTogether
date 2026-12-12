using System;
using System.Collections.Generic;
using System.IO;
using HutongGames.PlayMaker;
using MSCLoader;
using UnityEngine;

// Compiled only by tests/Session.ps1 -Probe for its disposable game copies.
// The basic test observes the game's own variables, independently of the plugin.
public sealed class ProgressProbe : Mod
{
    public override string ID { get { return "WinterTogetherProbe"; } }
    public override string Name { get { return "Winter Together test"; } }
    public override string Author { get { return "Winter Together"; } }
    public override string Version { get { return "1.0"; } }
    public override Game SupportedGames { get { return Game.MyWinterCar; } }

    private string logs;
    private PlayMakerFSM bidder, speech;
    private FsmInt budget;
    private FsmBool mother;
    private bool host, changed, finished;
    private bool motherBefore, motherPrevious;
    private int previous, before;
    private float next, restoreBy;
    private GameObject auction;
    private readonly List<PlayMakerFSM> paused = new List<PlayMakerFSM>();
    private readonly List<GameObject> children = new List<GameObject>();
    private bool allowAuction, triedAuction;
    private float closeBy;
    private FieldProbe fields;

    public override void ModSetup()
    {
        SetupFunction(Setup.OnLoad, Begin);
        SetupFunction(Setup.Update, Observe);
        SetupFunction(Setup.OnMenuLoad, End);
        SetupFunction(Setup.OnModDisabled, End);
    }

    private void Report(string line)
    {
        File.AppendAllText(Path.Combine(logs, "ProgressProbe.log"),
            DateTime.UtcNow.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine);
    }

    private void Begin()
    {
        string id = Environment.GetEnvironmentVariable("WT_TEST_PROFILE");
        if (String.IsNullOrEmpty(id) || !id.StartsWith("WT") ||
            Environment.GetEnvironmentVariable("MWCOOP_PROFIL") != id ||
            Environment.GetEnvironmentVariable("MWCOOP_ARRIEREPLAN") != "1") return;
        string profile = Path.Combine(Path.Combine(Path.Combine(Environment.CurrentDirectory,
            "MWCoop"), "profils"), id);
        if (profile != Environment.GetEnvironmentVariable("MWCOOP_DATA") ||
            !Application.persistentDataPath.Replace('/', '\\').StartsWith(profile + "\\LocalLow\\")) return;
        logs = Path.Combine(profile, "logs");
        host = id.EndsWith("host", StringComparison.Ordinal);
        finished = false;
        allowAuction = Environment.GetEnvironmentVariable("WT_TEST_AUCTION") == id;
        triedAuction = false;
        next = 0;
        foreach (var machine in Resources.FindObjectsOfTypeAll<PlayMakerFSM>())
        {
            if (machine == null || (machine.name != "Bidder1" && machine.name != "Speak")) continue;
            string path = machine.name;
            for (Transform t = machine.transform.parent; t != null; t = t.parent)
                path = t.name + "/" + path;
            if (path == "JOBS/UNCLE/Uncle/UncleWalker/Char/Speak" && machine.FsmName == "Speak")
            {
                if (speech != null) { Report("Ambiguous speaker"); speech = null; return; }
                speech = machine;
            }
            if (path != "JOBS/AUCTION/AuctionDB/People/Bidder1" || machine.FsmName != "Bidding") continue;
            if (bidder != null) { Report("Ambiguous bidder"); bidder = null; return; }
            bidder = machine;
        }
        if (bidder == null || speech == null) { Report("Missing bidder or speaker"); return; }
        budget = bidder.FsmVariables.FindFsmInt("Budget");
        mother = speech.FsmVariables.FindFsmBool("Mother");
        if (budget == null || mother == null || bidder.gameObject.activeInHierarchy || speech.gameObject.activeInHierarchy)
        {
            Report("Bidder or speaker unavailable or active");
            budget = null;
            return;
        }
        previous = budget.Value;
        motherPrevious = mother.Value;
        Report("Initial " + previous + " " + motherPrevious);
        if (Environment.GetEnvironmentVariable("WT_TEST_PEERS") == id)
            fields = new FieldProbe(logs, host);
    }

    private void Observe()
    {
        float now = Time.realtimeSinceStartup;
        if (budget == null || now < next) return;
        next = now + 0.1f;
        if (allowAuction && !triedAuction && File.Exists(Path.Combine(logs, "probe.auction")))
            OpenLists(now);
        if (auction != null && (now >= closeBy || File.Exists(Path.Combine(logs, "probe.close"))))
            CloseLists();
        if (fields != null) fields.Tick();
        if (finished) return;
        if (bidder == null || speech == null || bidder.gameObject.activeInHierarchy || speech.gameObject.activeInHierarchy) { End(); return; }
        if (previous != budget.Value || motherPrevious != mother.Value)
        {
            previous = budget.Value;
            motherPrevious = mother.Value;
            Report("Observed " + previous + " " + motherPrevious);
        }
        if (!host) return;
        if (!changed && File.Exists(Path.Combine(logs, "probe.begin")))
        {
            before = budget.Value;
            motherBefore = mother.Value;
            if (before < 0 || before >= Int32.MaxValue) { End(); return; }
            changed = true;
            restoreBy = now + 9;
            budget.Value = before + 1;
            mother.Value = !motherBefore;
            Report("Changed " + before + " " + motherBefore + " " + budget.Value + " " + mother.Value);
        }
        if (changed && (now >= restoreBy || File.Exists(Path.Combine(logs, "probe.restore"))))
            Restore();
    }

    // Let Unity initialize the native list proxies. Keep the entire payment
    // hierarchy, NPCs and bidding logic disabled throughout the diagnostic.
    private void OpenLists(float now)
    {
        triedAuction = true;
        Transform desk = bidder.transform.parent.parent;
        if (desk.name != "AuctionDB" || desk.gameObject.activeSelf ||
            !desk.parent.gameObject.activeInHierarchy || changed) return;
        auction = desk.gameObject;
        closeBy = now + 30;
        foreach (Transform child in desk)
        {
            if (!child.gameObject.activeSelf) continue;
            children.Add(child.gameObject);
            child.gameObject.SetActive(false);
        }
        foreach (PlayMakerFSM machine in auction.GetComponents<PlayMakerFSM>())
        {
            if (!machine.enabled) continue;
            paused.Add(machine);
            machine.enabled = false;
        }
        auction.SetActive(true);
        foreach (var proxy in auction.GetComponents<PlayMakerArrayListProxy>())
            if (proxy.referenceName == "FinalPrices" || proxy.referenceName == "PlayerWins")
                Report("Opened " + proxy.referenceName + " " + (proxy._arrayList == null ? -1 : proxy._arrayList.Count));
    }

    private void CloseLists()
    {
        if (auction == null) return;
        auction.SetActive(false);
        foreach (var child in children) if (child != null) child.SetActive(true);
        foreach (var machine in paused) if (machine != null) machine.enabled = true;
        children.Clear();
        paused.Clear();
        auction = null;
        Report("Closed AuctionDB");
    }

    private void Restore()
    {
        if (host && changed && budget != null)
        {
            budget.Value = before;
            mother.Value = motherBefore;
            Report("Restored " + budget.Value + " " + mother.Value);
        }
        changed = false;
        finished = true;
    }

    private void End()
    {
        if (fields != null) fields.Dispose();
        fields = null;
        Restore();
        CloseLists();
        budget = null;
        bidder = null;
        speech = null;
        mother = null;
    }
}
