using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Transport fuel, roads and sea lanes, construction lag, opening prices and the bundled v0.4 samples.</summary>
    public class OilAndTransportTests
    {
        [Fact]
        public void Carriers_cannot_move_without_transport_fuel()
        {
            // carriers burn fuel by the km: with none for sale anywhere, nothing leaves town
            World Dry(bool withFuel) => TestWorlds.Build(d =>
            {
                d.Settings.TransportFuel = "fuel";
                if (!withFuel) { d.Ban("cut-wood"); d.NoOpeningStock("fuel"); }
            });
            var dry = Dry(false); dry.Run(60);
            Assert.DoesNotContain(dry.TradeLog, e => e.Action == "buy");
            var wet = Dry(true); wet.Run(60);
            Assert.Contains(wet.TradeLog, e => e.Action == "buy");
            Assert.Null(wet.GoodsLedger.Check());
        }

        [Fact]
        public void Lorries_keep_to_roads_and_ships_to_sea_lanes()
        {
            // the only link is a sea lane: the carters stay home and only the ship trades
            var w = TestWorlds.Build(d =>
            {
                d.Routes[0].Sea = true;
                d.Traders.Add(new TraderDefinition { Id = "hub-ship", Name = "Hub Shipping", Home = "hub", Cash = 3000000, Capacity = 5000, SpeedKmPerDay = 200, Sea = true, FuelUseBp = 1500, Owner = "hub:rich" });
            });
            w.Run(120);
            Assert.All(w.TradeLog.Where(e => e.Action == "buy"), e => Assert.StartsWith("hub-ship", e.Trader));
            Assert.Contains(w.TradeLog, e => e.Action == "buy");
        }

        [Fact]
        public void A_new_woodlot_produces_nothing_until_it_is_built()
        {
            // no woodlot and no fuel: founders start one, but it takes 200 days to bring in
            int started = 0, opened = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var w = TestWorlds.Build(d =>
                {
                    d.Recipes.First(r => r.Id == "cut-wood").BuildDays = 200;
                    d.Settings.Traits.EntrepreneurshipBp.Mean = 600; // few families in a world this small can fund a project that long, so let more of them try
                    d.Ban("cut-wood"); foreach (var t in d.Towns) t.CanBuild?.Add("cut-wood");
                    d.NoOpeningStock("fuel");
                }, seed);
                int fuel = w.GoodById("fuel").Index, founded = 0, firstFuel = 0;
                for (int d = 0; d < 900 && firstFuel == 0; d++)
                {
                    w.StepDay();
                    if (founded == 0) foreach (var f in w.Towns.SelectMany(t => t.Firms)) if (f.Recipe?.Id == "cut-wood" && f.FoundedDay > 0) { founded = f.FoundedDay; break; }
                    if (w.GoodsLedger.ProducedTotal(fuel) > 0) firstFuel = w.Day;
                }
                if (founded > 0) started++;
                if (firstFuel > 0) { opened++; Assert.True(firstFuel >= founded + 200, $"fuel on day {firstFuel}, but the first woodlot was only started on day {founded}"); }
            }
            Assert.True(started >= 3, "a woodlot should usually be started where fuel is missing: " + started + " of 6");
            Assert.True(opened * 2 >= started, "most woodlots that are started should produce once built: " + opened + " of " + started);
        }

        [Fact]
        public void A_town_can_open_at_its_own_prices()
        {
            var w = TestWorlds.Build(d => d.Towns[0].Market.Prices = new System.Collections.Generic.Dictionary<string, long> { ["fuel"] = 250 });
            Assert.Equal(250, w.Towns[0].Market.Price(w.GoodById("fuel"), PriceKind.Retail));
            Assert.Equal(160, w.Towns[1].Market.Price(w.GoodById("fuel"), PriceKind.Retail));
        }

        [Fact]
        public void Oil_shock_sample_conserves_money_while_the_exporter_takes_its_levy()
        {
            var def = WorldJson.Parse(Cli.Program.SampleWorld("oil-shock-1973"));
            Assert.Empty(WorldJson.Validate(def));
            var w = World.FromDefinition(def);
            w.Run(20);
            w.ApplyEvent(new EventDefinition { Type = "exportPrice", Nation = "sunreach", Good = "oil", Amount = 160 });
            w.Run(60, x => { Assert.Null(x.Ledger.Check()); Assert.Equal(x.Ledger.TotalIssued, x.Ledger.TotalMoney()); });
            Assert.True(w.Nations.First(n => n.Id == "sunreach").ExportLevies > 0, "oil shipped abroad should pay the export levy");
            Assert.Null(w.GoodsLedger.Check());
        }

        [Fact]
        public void Five_nations_sample_is_valid()
        {
            Assert.Empty(WorldJson.Validate(WorldJson.Parse(Cli.Program.SampleWorld("five-nations"))));
        }
    }
}
