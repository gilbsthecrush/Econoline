using System;
using System.IO;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>v0.3 mechanics: firm lifecycle, capital, banks and credit, spoilage, substitution, news.</summary>
    public class EconomyTests
    {
        static string TwoNations => Path.Combine(AppContext.BaseDirectory, "two-nations.json");
        static string Scenario(string name) => Path.Combine(AppContext.BaseDirectory, "scenarios", name + ".json");

        static World Run(int days, params string[] scenarios)
        {
            var def = WorldJson.Load(TwoNations);
            foreach (var s in scenarios) WorldJson.ApplyScenario(def, Scenario(s));
            var w = World.FromDefinition(def); w.KeepHistory = true; w.Run(days);
            return w;
        }

        [Fact]
        public void Firms_open_close_and_grow_while_money_and_goods_stay_conserved()
        {
            var w = Run(365);
            Assert.All(w.History, d => { Assert.True(d.MoneyConserved); Assert.True(d.GoodsConserved); });
            Assert.True(w.Towns.Sum(t => t.FirmsOpened) > 0, "entrepreneurs should open firms");
            Assert.True(w.Towns.Sum(t => t.FirmsClosed) > 0, "some firms should close");
            Assert.Equal(w.Towns.Sum(t => t.FirmsClosed), w.ClosedFirms.Count);
            Assert.Contains(w.News, n => n.Kind == "founded");
            Assert.Contains(w.News, n => n.Kind == "expanded");
        }

        [Fact]
        public void Firms_hold_and_wear_out_equipment()
        {
            var w = Run(120);
            Assert.Equal("tools", w.CapitalGood?.Id);
            var tools = w.CapitalGood.Index;
            Assert.Contains(w.Towns.SelectMany(t => t.Firms), f => f.EquipmentUnits(tools) > 0 && f.ProductivityBp > 10000);

            // with no tools to buy, equipment only wears out
            var def = WorldJson.Load(TwoNations);
            def.Settings.DepreciationPerYearBp = 10000;
            foreach (var t in def.Towns) t.Market.Stock.Remove("tools");
            def.Recipes.RemoveAll(r => r.Id == "forge-tools");
            foreach (var t in def.Towns) { t.Firms.RemoveAll(f => f.Recipe == "forge-tools"); t.CanBuild?.Remove("forge-tools"); }
            def.Traders.Clear();
            var bare = World.FromDefinition(def);
            long Held() => bare.Towns.SelectMany(t => t.Firms).Sum(f => f.EquipmentUnits(tools));
            long start = Held(); bare.Run(90);
            Assert.True(Held() < start, "equipment should depreciate");
        }

        [Fact]
        public void Cheap_money_swells_lending_and_dear_money_shrinks_it()
        {
            var calm = Run(240);
            var easy = Run(450, "easy-money");
            long Peak(World w, int from, int to) => w.History.Where(d => d.Day >= from && d.Day <= to).Max(d => d.Banks.First(b => b.Nation == "valley").Loans);
            Assert.True(Peak(easy, 60, 239) > Peak(calm, 60, 239), "a rate cut should raise lending");
            long during = (long)easy.History.Where(d => d.Day >= 200 && d.Day <= 239).Average(d => d.Banks.First(b => b.Nation == "valley").Loans);
            long after = (long)easy.History.Where(d => d.Day >= 330 && d.Day <= 450).Average(d => d.Banks.First(b => b.Nation == "valley").Loans);
            Assert.True(after < during, "a rate hike should shrink lending");
            Assert.Equal(1500, easy.Nations.First(n => n.Id == "valley").Bank.PolicyRateBp);
        }

        [Fact]
        public void Banks_take_deposits_and_never_hold_negative_cash()
        {
            var w = Run(365);
            Assert.Equal(2, w.Banks.Count);
            Assert.Contains(w.History, d => d.Banks.Any(b => b.Deposits > 0));
            Assert.All(w.History, d => Assert.All(d.Banks, b => Assert.True(b.Cash >= 0)));
        }

        [Fact]
        public void Perishables_spoil_and_conservation_still_holds()
        {
            var w = Run(60);
            Assert.Contains(w.History, d => d.Spoiled["fish"] > 0);
            Assert.All(w.History, d => Assert.Equal(0, d.Spoiled["tools"]));
            Assert.All(w.History, d => Assert.True(d.GoodsConserved));
        }

        [Fact]
        public void Households_switch_to_a_substitute_when_the_need_good_is_scarce()
        {
            int FishBought(bool withSub)
            {
                var def = WorldJson.Load(TwoNations);
                def.Settings.FirmDynamics = false;
                if (!withSub) foreach (var n in def.Nations.SelectMany(x => x.Needs ?? new System.Collections.Generic.List<NeedDefinition>()).Concat(def.Needs)) n.Substitutes = null;
                WorldJson.ApplyScenario(def, Scenario("famine"));
                // no cooked or smoked food anywhere: fish is the only way to eat
                def.Recipes.ForEach(r => { if (r.Outputs.ContainsKey("food")) r.Outputs["food"] = 1; });
                var w = World.FromDefinition(def); w.KeepHistory = true; w.Run(60);
                return (int)w.History.Sum(d => d.Towns.Sum(t => t.Goods[w.Goods.First(g => g.Id == "fish").Index].Sold));
            }
            Assert.True(FishBought(true) > FishBought(false));
        }

        [Fact]
        public void Productivity_event_raises_technology_and_is_reported_as_news()
        {
            var w = Run(200, "industrial-revolution");
            Assert.True(w.TechnologyBp >= 12500, "the steam engine multiplies all output by 1.25");
            Assert.Contains(w.News, n => n.Kind == "event" && n.Text.Contains("Steam engine"));
        }

        [Fact]
        public void Report_includes_news_banks_firms_and_inequality()
        {
            var w = Run(90);
            var data = Report.Data(w);
            var s = (System.Collections.Generic.Dictionary<string, object>)data["summary"];
            double gini = (double)s["gini"];
            Assert.InRange(gini, 0, 1);
            Assert.True(((Array)data["news"]).Length > 0);
            var dir = Path.Combine(Path.GetTempPath(), "econoline-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Report.WriteAll(w, dir);
                foreach (var f in new[] { "banks.csv", "news.csv", "firms.csv" }) Assert.True(File.Exists(Path.Combine(dir, f)), f);
                Assert.Contains("equipment", File.ReadLines(Path.Combine(dir, "firms.csv")).First());
                Assert.Contains("savings and loans", File.ReadAllText(Path.Combine(dir, "report.html")));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [Fact]
        public void New_fields_are_validated()
        {
            var def = WorldJson.Load(TwoNations);
            def.Settings.CapitalGood = "unobtainium";
            def.Towns[0].CanBuild.Add("no-such-recipe");
            def.Goods[0].SpoilPerDayBp = 20000;
            def.Needs[0].Substitutes.Add(new SubstituteDefinition { Good = "nothing" });
            (def.Events ??= new System.Collections.Generic.List<EventDefinition>()).Add(new EventDefinition { Day = 5, Type = "interestRate", Nation = "atlantis", Bp = 100 });
            var errors = WorldJson.Validate(def);
            Assert.Contains(errors, e => e.Contains("capitalGood"));
            Assert.Contains(errors, e => e.Contains("canBuild"));
            Assert.Contains(errors, e => e.Contains("spoilPerDayBp"));
            Assert.Contains(errors, e => e.Contains("substitutes"));
            Assert.Contains(errors, e => e.Contains("atlantis"));
        }

        [Fact]
        public void Same_seed_gives_the_same_run_with_all_v03_features()
        {
            var a = Run(200, "easy-money"); var b = Run(200, "easy-money");
            Assert.Equal(a.StateHash(), b.StateHash());
        }
    }
}
