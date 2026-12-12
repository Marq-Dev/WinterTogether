namespace WinterTogether
{
    // Verified paths and variable types in the Windows level2 scene, Steam build 27330002.
    internal static class December
    {
        internal const string Auction = "JOBS/AUCTION";
        internal const int Lots = 11;
        private const string Desk = Auction + "/AuctionDB";
        private const string Axle = "CORRIS/PhysicalAssemblies/REAR/AxleDamagePivot/RearWheelsStatic/WHEELc_RL/wheel_spindle_rl/VINP_RearAxle";

        internal static void Register(Catalog c)
        {
            // The advertised phone number renames itself as the contract changes.
            // Bind the stable door the contract actually locks and unlocks.
            c.Local("INSPECTION/Garage/Door", "Door", Kind.Bool, "Locked");

            // Preserve personal orders and invoices. These are the installed results
            // of an axle change, including the new Fleetari final gear options.
            c.Local(Axle, "Data", Kind.Float, "FinalGear");
            c.Local(Axle, "Data", Kind.Bool, "LSD");

            // Avoid changing a running state machine's item cursor or payment loop.
            c.Local(Desk, "Auction", Kind.Int, "ValueCurrent", "ValueExpected", "TotalCost");
            c.Local(Desk, "Auction", Kind.Bool, "PlayerWins");
            for (int bidder = 1; bidder <= 16; bidder++)
            {
                string path = Desk + "/People/Bidder" + bidder;
                c.Local(path, "Bidding", Kind.Int, "Budget", "ItemWanted");
                c.Local(path, "Bidding", Kind.Float, "ChanceRisk");
            }
            c.List(Desk, "FinalPrices", Kind.Int, Lots);
            c.List(Desk, "PlayerWins", Kind.Bool, Lots);
            c.List(Auction, "Purchased", Kind.Bool, Lots);
            c.Global(Kind.Int, "PlayerKeyHydrocopter");
        }
    }
}
