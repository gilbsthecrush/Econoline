using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    public class NationsAndPopulationTests
    {
        static string TwoNations => Path.Combine(AppContext.BaseDirectory, "two-nations.json");
        static string ThreeTowns => Path.Combine(AppContext.BaseDirectory, "world.json");
        static string Scenario(string name) => Path.Combine(AppContext.BaseDirectory, "scenarios", name + ".json");
        static readonly string[] Highland = { "saltmere", "stonegate" };

        static int NationPop(World w, string id) => w.Towns.Where(t => t.Nation.Id == id).Sum(t => t.Population);

        [Fact]
        public void Two_nations_sample_is_valid_and_conserved()
        {
            Assert.Empty(WorldJson.Validate(WorldJson.Load(TwoNations)));
            var w = World.Load(TwoNations); w.KeepHistory = true;
            w.Run(150);
            Assert.Equal(2, w.Nations.Count);
            Assert.All(w.History, d => { Assert.True(d.MoneyConserved); Assert.True(d.GoodsConserved); });
            Assert.True(w.Nations.Sum(n => n.TariffsCollected) > 0, "cross-border trade should pay tariffs");
        }

        [Fact]
        public void Needs_are_layered_world_nation_town_stratum()
        {
            var w = World.Load(TwoNations);
            bool Needs(string town, string stratum, string good) => w.Towns.First(t => t.Id == town).Households.First(h => h.Id == stratum).Needs.Any(n => n.Key.Id == good);
            Assert.True(Needs("saltmere", "labourers", "fuel"));      // nation level
            Assert.False(Needs("fairfield", "labourers", "fuel"));    // world default
            Assert.True(Needs("crossway", "proprietors", "cloth"));   // stratum level
            Assert.False(Needs("crossway", "labourers", "cloth"));
        }

        [Fact]
        public void Legacy_single_nation_still_works()
        {
            var w = World.Load(ThreeTowns);
            Assert.Single(w.Nations);
            Assert.All(w.Towns, t => Assert.Same(w.Nations[0], t.Nation));
        }

        [Fact]
        public void Higher_tariffs_reduce_cross_border_trade()
        {
            int CrossBorder(int tariffBp)
            {
                var def = WorldJson.Load(TwoNations);
                foreach (var n in def.Nations) n.TariffBp = tariffBp;
                var w = World.FromDefinition(def); w.Run(200);
                var nation = w.Towns.ToDictionary(t => t.Id, t => t.Nation.Id);
                return w.TradeLog.Count(e => e.Action == "buy" && e.Destination != null && nation[e.Town] != nation[e.Destination]);
            }
            Assert.True(CrossBorder(20000) < CrossBorder(0));
        }

        [Fact]
        public void Famine_kills_and_closed_borders_stop_cross_border_migration()
        {
            var calm = World.Load(TwoNations); calm.Run(250);
            var def = WorldJson.Load(TwoNations);
            WorldJson.ApplyScenario(def, Scenario("famine"));
            def.Nations.First(n => n.Id == "valley").OpenBorders = false;
            var w = World.FromDefinition(def); w.KeepHistory = true;
            w.Run(250);
            Assert.True(NationPop(w, "highland") < NationPop(calm, "highland"));
            // with the border shut, Highland migration is only between its own two towns: ins equal outs every day
            foreach (var d in w.History)
            {
                var hs = d.Towns.Where(t => Highland.Contains(t.Id)).SelectMany(t => t.Households).ToList();
                Assert.Equal(hs.Sum(h => h.MigratedOut), hs.Sum(h => h.MigratedIn));
            }
        }

        [Fact]
        public void Migration_and_mobility_move_people_and_their_money_without_creating_any()
        {
            var w = World.Load(TwoNations); w.KeepHistory = true;
            int start = w.Towns.Sum(t => t.Population);
            w.Run(300);
            Assert.Null(w.Ledger.Check());
            Assert.Contains(w.History, d => d.Towns.Any(t => t.Households.Any(h => h.MigratedIn > 0)));
            Assert.Contains(w.History, d => d.Towns.Any(t => t.Households.Any(h => h.MovedUp > 0 || h.MovedDown > 0)));
            Assert.All(w.Towns.SelectMany(t => t.Households), h => Assert.True(h.Workforce <= h.Population));
            Assert.InRange(w.Towns.Sum(t => t.Population), start * 8 / 10, start * 12 / 10);
        }

        [Fact]
        public void Population_dynamics_can_be_switched_off()
        {
            var def = WorldJson.Load(TwoNations); def.Settings.PopulationDynamics = false;
            var w = World.FromDefinition(def);
            var before = w.Towns.SelectMany(t => t.Households).Select(h => h.Population).ToArray();
            w.Run(120);
            Assert.Equal(before, w.Towns.SelectMany(t => t.Households).Select(h => h.Population).ToArray());
        }

        [Fact]
        public void Population_runs_are_deterministic()
        {
            var a = World.Load(TwoNations); a.Run(200);
            var b = World.Load(TwoNations); b.Run(200);
            Assert.Equal(a.StateHash(), b.StateHash());
        }

        [Fact]
        public void Plague_event_removes_people_and_tariff_and_border_events_apply()
        {
            var w = World.Load(TwoNations);
            int ff = w.Towns.First(t => t.Id == "fairfield").Population;
            w.ApplyEvent(new EventDefinition { Type = "population", Town = "fairfield", Bp = 5000 });
            Assert.InRange(w.Towns.First(t => t.Id == "fairfield").Population, ff / 2 - 3, ff / 2 + 3);
            w.ApplyEvent(new EventDefinition { Type = "tariff", Nation = "highland", Bp = 2500 });
            w.ApplyEvent(new EventDefinition { Type = "borders", Nation = "highland", Amount = 0 });
            var hl = w.Nations.First(n => n.Id == "highland");
            Assert.Equal(2500, hl.TariffBp);
            Assert.False(hl.OpenBorders);
            w.Run(30);
            Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void Scenario_start_day_shifts_every_event_and_keeps_spacing()
        {
            var def = WorldJson.Load(TwoNations);
            WorldJson.ApplyScenario(def, Scenario("tariff-war"), 20);
            Assert.Equal(new[] { 20, 50, 200, 200 }, def.Events.Select(e => e.Day).ToArray());
        }

        [Fact]
        public void Nation_problems_are_reported()
        {
            var def = WorldJson.Load(TwoNations);
            def.Towns[0].Nation = "atlantis";
            def.Nations[1].TariffBp = 90000;
            def.Nations[1].Needs.Add(new NeedDefinition { Good = "unobtainium", PerHeadMilli = 10 });
            def.Events.Add(new EventDefinition { Day = 5, Type = "tariff", Nation = "nowhere", Bp = 100 });
            var errors = WorldJson.Validate(def);
            Assert.Contains(errors, x => x.Contains("atlantis"));
            Assert.Contains(errors, x => x.Contains("tariffBp"));
            Assert.Contains(errors, x => x.Contains("unobtainium"));
            Assert.Contains(errors, x => x.Contains("nowhere"));
        }

        [Fact]
        public void All_bundled_lessons_run_conserved()
        {
            foreach (var f in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "scenarios"), "*.json"))
            {
                var def = WorldJson.Load(TwoNations);
                WorldJson.ApplyScenario(def, f);
                Assert.Empty(WorldJson.Validate(def));
                var w = World.FromDefinition(def); w.Run(200);
                Assert.Null(w.Ledger.Check());
            }
        }

        [Fact]
        public void Studio_serves_the_page_and_runs_worlds()
        {
            Cli.Studio studio = null;
            for (int attempt = 0; studio == null; attempt++)
            {
                var s = new Cli.Studio(TwoNations, 5300 + new Random().Next(600));
                try { s.Start(); studio = s; }
                catch (System.Net.HttpListenerException) when (attempt < 10) { s.Dispose(); }
            }
            using (studio)
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) })
            {
                string page = http.GetStringAsync(studio.Url).Result;
                Assert.Contains("Econoline Studio", page);
                Assert.Contains("window.Econoline", page);
                Assert.DoesNotContain("https://", page);
                string world = http.GetStringAsync(studio.Url + "api/world").Result;
                var body = "{\"world\":" + world + ",\"days\":30}";
                var res = http.PostAsync(studio.Url + "api/run", new StringContent(body, Encoding.UTF8, "application/json")).Result;
                string json = res.Content.ReadAsStringAsync().Result;
                Assert.True(res.IsSuccessStatusCode, json);
                Assert.Contains("\"towns\"", json);
                Assert.Contains("Saltmere", json);
                string scen = http.GetStringAsync(studio.Url + "api/scenarios").Result;
                Assert.Contains("Tariff war", scen);
                var bad = http.PostAsync(studio.Url + "api/run", new StringContent("{\"world\":{\"towns\":[]},\"days\":5}", Encoding.UTF8, "application/json")).Result;
                Assert.Equal(400, (int)bad.StatusCode);
            }
        }
    }
}
