using System;
using System.IO;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    public class SimulationTests
    {
        static string SamplePath => Path.Combine(AppContext.BaseDirectory, "world.json");
        static World Sample(ulong? seed = null) => World.Load(SamplePath, seed);
        // money held by everyone who sells in a town: its firms and the traders standing there
        static long Sellers(World w, Town t) => t.Firms.Sum(f => f.Cash.Balance) + w.Traders.Where(x => x.Location == t && !x.OnRoad).Sum(x => x.Cash.Balance);

        [Fact]
        public void Money_is_conserved_every_day_for_a_year()
        {
            var w = Sample();
            long issued = w.Ledger.TotalIssued;
            for (int d = 0; d < 365; d++)
            {
                w.StepDay();
                Assert.Null(w.Ledger.Check());
                Assert.Equal(issued, w.Ledger.TotalMoney());
            }
        }

        [Fact]
        public void Goods_are_conserved_every_day_for_a_year()
        {
            var w = Sample();
            for (int d = 0; d < 365; d++)
            {
                w.StepDay();
                Assert.Null(w.GoodsLedger.Check());
            }
            // the economy actually produced and consumed things
            foreach (var g in w.Goods.Where(g => g.Id == "food" || g.Id == "grain"))
            {
                Assert.True(w.GoodsLedger.ProducedTotal(g.Index) > 0);
                Assert.True(w.GoodsLedger.ConsumedTotal(g.Index) > 0);
            }
        }

        [Fact]
        public void No_account_or_stockpile_ever_goes_negative()
        {
            var w = Sample();
            for (int d = 0; d < 365; d++)
            {
                w.StepDay();
                Assert.All(w.Ledger.Accounts, a => Assert.True(a.Balance >= 0, a.Id));
                foreach (var p in w.GoodsLedger.Piles)
                    for (int g = 0; g < w.Goods.Count; g++) Assert.True(p[g] >= 0, p.Owner);
            }
        }

        [Fact]
        public void Same_seed_gives_identical_state_hash()
        {
            var a = Sample(); var b = Sample();
            Assert.Equal(a.StateHash(), b.StateHash());
            a.Run(200); b.Run(200);
            Assert.Equal(a.StateHash(), b.StateHash());
        }

        [Fact]
        public void Different_seed_changes_the_outcome()
        {
            var a = Sample(1); var b = Sample(2);
            a.Run(60); b.Run(60);
            Assert.NotEqual(a.StateHash(), b.StateHash());
        }

        [Fact]
        public void State_hash_changes_as_days_pass()
        {
            var w = Sample();
            string h0 = w.StateHash();
            w.StepDay();
            Assert.NotEqual(h0, w.StateHash());
        }

        [Fact]
        public void Buy_moves_real_money_and_goods()
        {
            var w = Sample();
            w.Run(5);
            var player = w.OpenHolder("hero", 1_000_000);
            var town = w.Town("fairfield");
            long sellers = Sellers(w, town), treasury = town.Treasury.Balance, stock = town.Market.StockOf("food"), nation = w.Nations[0].Treasury.Balance;
            long total = w.Ledger.TotalMoney();

            var r = w.Buy("fairfield", "food", 10, player);

            Assert.Equal(10, r.Quantity);
            Assert.Equal(1_000_000 - r.Total, player.Account.Balance);
            Assert.Equal(sellers + r.Total - r.Tax, Sellers(w, town));
            Assert.Equal(r.Tax, (town.Treasury.Balance - treasury) + (w.Nations[0].Treasury.Balance - nation));
            Assert.Equal(stock - 10, town.Market.StockOf("food"));
            Assert.Equal(10, player.Goods[w.Good("food").Index]);
            Assert.Equal(total, w.Ledger.TotalMoney());
            Assert.Null(w.GoodsLedger.Check());
        }

        [Fact]
        public void Sell_is_paid_by_merchants_and_goods_enter_their_stock()
        {
            var w = Sample();
            var player = w.OpenHolder("hero", 1_000_000);
            var buy = w.Buy("fairfield", "grain", 50, player);
            var town = w.Town("crossway");
            long sellers = Sellers(w, town), stock = town.Market.StockOf("grain");

            var sell = w.Sell("crossway", "grain", buy.Quantity, player);

            Assert.Equal(buy.Quantity, sell.Quantity);
            Assert.Equal(sellers - sell.Total, Sellers(w, town));
            Assert.Equal(stock + sell.Quantity, town.Market.StockOf("grain"));
            Assert.Equal(0, player.Goods[w.Good("grain").Index]);
            Assert.True(sell.UnitPrice < town.Market.Price("grain", PriceKind.Retail));
            Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void A_player_cannot_spend_money_they_do_not_have()
        {
            var w = Sample();
            var poor = w.OpenHolder("poor", 100);
            var r = w.Buy("fairfield", "tools", 5, poor);
            Assert.False(r.Ok);
            Assert.Equal(100, poor.Account.Balance);
            Assert.Throws<ConservationException>(() => w.Pay(poor.Account, w.Town("fairfield").Treasury, 101, "too much"));
        }

        [Fact]
        public void Opening_a_holder_logs_the_money_issue()
        {
            var w = Sample();
            long before = w.Ledger.TotalIssued;
            w.OpenHolder("hero", 5000);
            Assert.Equal(before + 5000, w.Ledger.TotalIssued);
            Assert.Contains(w.Ledger.IssueLog, l => l.Contains("player:hero"));
        }

        [Fact]
        public void Sample_year_is_healthy()
        {
            var w = Sample();
            w.KeepHistory = true;
            w.Run(365);
            var last = w.History.Last();
            long need = w.History.Sum(d => d.Towns.Sum(t => t.NeedUnits)), unmet = w.History.Sum(d => d.Towns.Sum(t => t.UnmetUnits));
            Assert.True(unmet * 100 < need * 3, "more than 3% of essential needs unmet");
            Assert.True(w.TradeLog.Count(e => e.Action == "buy") > 100, "traders should be busy");
            foreach (var t in last.Towns)
            {
                Assert.True(t.HouseholdCash > 0, t.Id + " households are broke");
                double avgEmployment = w.History.Skip(30).Average(d => d.Towns.First(x => x.Id == t.Id).EmploymentBp);
                Assert.True(avgEmployment > 5000, t.Id + " average employment " + avgEmployment);
            }
            // prices moved
            var foodPrices = w.History.Select(d => d.Towns[0].Goods.First(g => g.Good == "food").Retail).ToList();
            Assert.True(foodPrices.Max() > foodPrices.Min());
        }

        [Fact]
        public void Drought_event_cuts_grain_output_and_raises_food_prices()
        {
            var calm = Sample(); calm.KeepHistory = true;
            var def = WorldJson.Load(SamplePath);
            def.Events.Add(new EventDefinition { Day = 100, Type = "yield", Recipe = "grow-grain", Bp = 3000, Days = 60 });
            var dry = World.FromDefinition(def); dry.KeepHistory = true;
            calm.Run(160); dry.Run(160);
            long Grain(World w) => w.History.Skip(100).Sum(d => d.Produced["grain"]);
            long Food(World w) => (long)w.History.Skip(130).Average(d => d.Towns[0].Goods.First(g => g.Good == "food").Retail);
            Assert.True(Grain(dry) < Grain(calm));
            Assert.True(Food(dry) > Food(calm));
            Assert.Single(dry.EventLog);
            Assert.Null(dry.Ledger.Check());
        }

        [Fact]
        public void Stimulus_issues_logged_money_and_stays_conserved()
        {
            var w = Sample();
            long before = w.Ledger.TotalIssued;
            int pop = w.Towns.Sum(t => t.Population);
            w.ApplyEvent(new EventDefinition { Type = "stimulus", Amount = 100 });
            Assert.Equal(before + 100L * pop, w.Ledger.TotalIssued);
            w.Run(30);
            Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void Closed_route_carries_no_trade()
        {
            var def = WorldJson.Load(SamplePath);
            foreach (var r in def.Routes) def.Events.Add(new EventDefinition { Day = 1, Type = "closeRoute", From = r.From, To = r.To, Days = 1000 });
            var w = World.FromDefinition(def);
            w.Run(60);
            Assert.DoesNotContain(w.TradeLog, e => e.Action == "buy");
        }
    }
}
