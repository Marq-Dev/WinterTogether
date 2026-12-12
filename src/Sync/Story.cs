namespace WinterTogether
{
    // My Winter Car 27330002. Mirror progression data without entering states or
    // replaying the interactions, payments and calls handled by the base mod.
    internal static class Story
    {
        internal static void Register(Catalog c)
        {
            // These four values are written by Inspect when the Corris is saved.
            // The stamp gates Uncle's first call independently of the player flag.
            const string inspection = "INSPECTION/Functions/InspectionStandard";
            c.Local(inspection, "Inspect", Kind.Bool, "_CarInspected", "_LeimaPaperissa", "_MuseumRegistered");
            c.Local(inspection, "Inspect", Kind.Int, "_NextInspectionDay");
            c.Local("Database/PlayerDatabase", "Simulation", Kind.Bool, "CarInspected");

            c.Local("JOBS/UNCLE", "Data", Kind.Int, "Stage");
            c.Local("JOBS/UNCLE", "Data", Kind.Float, "Time", "Patience");
            c.Local("JOBS/UNCLE/Uncle/UncleWalker/Char/Speak", "Speak", Kind.Bool, "Mother");
            c.Local("PERAJARVI/CHURCH", "Bells", Kind.Bool, "Funeral");

            // StageStory is advanced from Jokke's walking NPC. Stage is a
            // separate branch and can legitimately jump well outside 0..3.
            c.Local("JOBS/JOKKEJOB", "Save", Kind.Int, "Stage", "StageStory");
            c.Local("JOBS/JOKKEJOB", "Save", Kind.Float, "Timer");
            c.Local("JOBS/JOKKEJOB", "Save", Kind.Bool, "AngryKilju");
            c.Local("JOBS/JOKKEHOME", "MSC", Kind.Bool, "Jokke");
            const string house = "JOBS/JOKKEHOME/HouseDrunkNew";
            c.Local(house, "OpeningHours", Kind.Bool, "ActivateJokkeKilju", "ActivateParty");
            c.Local(house, "SaveData", Kind.Bool, "KurpaWin");
            // SaveData only samples these on save. Use the live values.
            c.Local(house + "/KiljuBuyer/CanTrigger", "Logic", Kind.Bool, "Angry");
            c.Local(house + "/KiljuBuyer/CanTrigger", "Logic", Kind.Float, "ValueSubtract");

            c.Local("JOBS/TAXIJOB", "Logic", Kind.Int, "JobStage", "MeetDay");
            c.Local("JOBS/TAXIJOB", "Logic", Kind.Float, "Timer");

            // Progress through the interview and the factory tour is shared.
            // Attendance, paychecks and production counters are per worker.
            const string floor = "JOBS/FACTORY/OpeningTimes/LOD1";
            const string boss = floor + "/Boss/BOSS/BossPIVOT/Functions";
            c.Local("JOBS/FACTORY", "PlayerData", Kind.Int, "EmploymentStage");
            c.Local("JOBS/FACTORY", "PlayerData", Kind.Float, "Wait");
            c.Local(floor + "/Secretary/Secretary", "Logic", Kind.Bool, "AppliedAlready");
            c.Local(boss, "Practicalities", Kind.Int, "BossStage", "Stage");
            c.Local(boss, "TeachPlayer", Kind.Int, "Stage");
            c.Local(boss, "Other", Kind.Bool, "Contract");

            // Several mailboxes have identical scene paths. The game's saved
            // ledger on ADs gives each a fixed index, including unused slots.
            c.Local("JOBS/ADs", "Data", Kind.Int, "JobStage", "Delivered", "Sheets");
            c.List("JOBS/ADs", "", Kind.Bool, 28);
            for (int i = 1; i <= 4; i++)
            {
                string wood = "JOBS/HouseWood" + i + "/WoodJob" + i + "Point";
                c.Local(wood, "Logic", Kind.Bool, "Order");
                c.Local(wood, "Logic", Kind.Float, "Surplus", "Penalty");
            }
            for (int i = 1; i <= 5; i++)
            {
                string well = "JOBS/HouseShit" + i + "/WasteWell_2000litre/Shit/Level/ShitLevelTrigger";
                c.Local(well, "Level", Kind.Bool, "Called");
            }

            // The public stage schedule is distinct from each driver's
            // registration, times, penalties, current run and results.
            c.Global(Kind.Bool, "RallyDay");
            c.Local("RACES/RALLY", "Reset", Kind.Bool, "SS1", "SS2", "SS3");
            c.Local("RACES/RALLY", "Reset", Kind.Int, "CurrentStage", "TimeStart", "TimeStop");

            // The season FSM lives on Runkosarja. Its persistent team stats are
            // on the parent, outside that FSM's own proxy list. The host owns
            // the standings; simulated athletes' individual stats stay local.
            foreach (string stat in new[] { "Points", "Wins", "Ties", "Losses", "GoalsMade" })
                c.List("Systems/HockeyGames", stat, Kind.Int, 12);

            // The stall is shared but each seller keeps their own revenue.
            c.Local("FleaMarket/SaleTable", "Logic", Kind.Int, "RentDays");
            c.Local("MAP/Buildings/DINGONBIISI", "Clock", Kind.Bool, "FarmDoorLeft", "FarmDoorRight");
        }
    }
}
