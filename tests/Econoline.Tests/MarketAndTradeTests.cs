using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Prices answer scarcity, carriers move goods to where they are wanted, and haulage firms come and go.</summary>
    public class MarketAndTradeTests
    {
        static EventDefinition BakeryCrisis => new EventDefinition { Day = 5, Type = "yield", Recipe = "bake", Bp = 1500, Days = 90 };

        [Fact]
        public void A_shortage_pushes_the_price_up()
        {
            var calm = TestWorlds.Build(); calm.Run(60);
            var shock = TestWorlds.Build(d => d.Events.Add(BakeryCrisis)); shock.Run(60);
            long Bread(World w) => w.TownById("hub").Market.Price("food");
            Assert.True(Bread(shock) > Bread(calm) * 12 / 10, $"bread {Bread(shock)} in the shortage vs {Bread(calm)}");
        }

        [Fact]
        public void A_good_nobody_sells_is_bid_up_but_the_CPI_counts_only_prices_paid()
        {
            var w = TestWorlds.Build(d =>
            {
                d.Ban("bake"); d.NoOpeningStock("food"); d.Needs[0].Substitutes.Clear(); d.Settings.Subsistence = null; d.Traders.Clear();
                d.Settings.CarrierCapacity = 0;
            });
            var hub = w.TownById("hub");
            w.Run(15); long bid15 = hub.Market.Price("food"); long cpi15 = hub.Cpi;
            w.Run(45);
            Assert.True(hub.Market.Price("food") > bid15 * 13 / 10, "what people would pay for bread should climb");
            Assert.True(hub.Cpi * 10 < cpi15 * 13, "the CPI should not count a price nobody paid");
        }

        [Fact]
        public void Carriers_take_goods_from_where_they_are_made_to_where_they_are_wanted()
        {
            // only Brook has boats: fish reaches Hub on carts
            var w = TestWorlds.Build(); w.Run(120);
            Assert.Contains(w.TradeLog, e => e.Action == "buy" && e.Town == "brook" && e.Destination == "hub");
            Assert.Contains(w.TradeLog, e => e.Action != "buy" && e.Town == "hub");
        }

        [Fact]
        public void A_closed_road_carries_nothing()
        {
            var w = TestWorlds.Build(d => d.Events.Add(new EventDefinition { Day = 1, Type = "closeRoute", From = "hub", To = "brook", Days = 400 }));
            w.Run(200);
            Assert.DoesNotContain(w.TradeLog, e => e.Action == "buy" && e.Day > 1);
        }

        [Fact]
        public void Haulage_firms_start_when_freight_pays_and_can_be_switched_off()
        {
            // Hub has no woodlot and may not start one: its fuel has to come from Brook, and nobody carries yet
            static void NoFuelInHub(WorldDefinition d)
            {
                d.Traders.Clear();
                var hub = d.Towns.First(t => t.Id == "hub");
                hub.Firms.RemoveAll(f => f.Recipe == "cut-wood"); hub.CanBuild.Remove("cut-wood"); hub.Market.Stock.Remove("fuel");
            }
            // whether one of these 1,500 people has the money and the nerve is partly luck, so look at several histories
            int started = 0, traded = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var w = TestWorlds.Build(NoFuelInHub, seed); w.Run(360);
                if (w.CarriersOpened > 0) started++;
                if (w.TradeLog.Count > 0) traded++;
            }
            Assert.True(started >= 3 && traded >= 3, "with no carriers at all, someone should usually start one: " + started + " started and " + traded + " traded in 6 runs");

            var off = TestWorlds.Build(d => { NoFuelInHub(d); d.Settings.CarrierCapacity = 0; }); off.Run(360);
            Assert.Equal(0, off.CarriersOpened);
            Assert.Empty(off.TradeLog);
        }
    }
}
