using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>WorldGenerator: towns and nations added from a population alone, and removed with everything that refers to them.</summary>
    public class GeneratorTests
    {
        static WorldDefinition Sample(string name) => WorldJson.Load(Path.Combine(AppContext.BaseDirectory, "samples", name, "world.json"));
        static readonly string[] Samples = { "riverland", "border-war", "five-nations", "oil-shock-1973", "three-towns", "two-nations" };

        static int Pop(TownDefinition t) => t.Households.Sum(h => h.Population);
        static int Workforce(TownDefinition t) => t.Households.Sum(h => h.Workforce);
        static long Cash(TownDefinition t) => t.Households.Sum(h => h.Cash);
        static int Firms(TownDefinition t) => t.Firms.Sum(f => Math.Max(1, f.Count));

        static void Valid(WorldDefinition d) => Assert.Empty(WorldJson.Validate(d));

        [Fact]
        public void A_new_town_is_a_scaled_copy_with_the_same_ratios()
        {
            var d = Sample("riverland");
            var t = WorldGenerator.AddTown(d, "riverland", 9000, "Northbridge", "millbrook");
            Valid(d);
            var m = d.Towns.First(x => x.Id == "millbrook");
            Assert.Equal("northbridge", t.Id);
            Assert.Equal("riverland", t.Nation);
            Assert.Equal(9000, Pop(t));
            Assert.Equal(m.Wage, t.Wage);
            Assert.InRange((double)Workforce(t) / Pop(t), (double)Workforce(m) / Pop(m) - 0.01, (double)Workforce(m) / Pop(m) + 0.01);
            Assert.InRange((double)Cash(t) / Pop(t), (double)Cash(m) / Pop(m) * 0.98, (double)Cash(m) / Pop(m) * 1.02);
            Assert.InRange((double)Firms(t) / Pop(t), (double)Firms(m) / Pop(m) * 0.9, (double)Firms(m) / Pop(m) * 1.1);
            Assert.InRange(t.Treasury, m.Treasury * 17 / 10, m.Treasury * 19 / 10);
            Assert.All(t.Firms, f => Assert.StartsWith("northbridge-", f.Id));
            // roads to the nation's two largest towns and its own carriers
            Assert.Equal(2, d.Routes.Count(r => r.To == "northbridge"));
            Assert.Contains(d.Traders, x => x.Home == "northbridge" && x.Owner.StartsWith("northbridge:"));
        }

        [Fact]
        public void A_small_town_never_has_more_opening_jobs_than_workers()
        {
            var d = Sample("riverland");
            var t = WorldGenerator.AddTown(d, "riverland", 300);
            Valid(d);
            Assert.NotEmpty(t.Firms);
            Assert.True(t.Firms.Sum(f => (long)f.Count * Math.Max(f.Workers, f.MaxWorkers)) <= Workforce(t));
            Assert.Throws<WorldValidationException>(() => WorldGenerator.AddTown(d, "riverland", 10));
        }

        [Fact]
        public void A_new_nation_gets_towns_bank_roads_and_carriers()
        {
            var d = Sample("border-war");
            var n = WorldGenerator.AddNation(d, "Westreach", new[] { new WorldGenerator.TownSpec { Name = "Westport", Population = 6000 }, new WorldGenerator.TownSpec { Population = 2500 } });
            Valid(d);
            var towns = d.Towns.Where(t => t.Nation == n.Id).ToList();
            Assert.Equal(2, towns.Count);
            Assert.Equal(8500, towns.Sum(Pop));
            Assert.NotNull(n.Bank);
            Assert.StartsWith("westport:", n.Bank.Owner);
            Assert.Equal("westport", n.Army?.Home);
            // joined to each other and to the rest of the world
            Assert.Contains(d.Routes, r => (r.From == towns[1].Id && r.To == "westport") || (r.To == towns[1].Id && r.From == "westport"));
            Assert.Contains(d.Routes, r => r.To == "westport" && d.Towns.First(t => t.Id == r.From).Nation != n.Id);
            Assert.All(towns, t => Assert.Contains(d.Traders, x => x.Home == t.Id));
        }

        [Fact]
        public void Removing_a_town_clears_every_reference_to_it()
        {
            var d = Sample("riverland");
            d.Events.Add(new EventDefinition { Day = 10, Type = "closeRoute", From = "millbrook", To = "greenfield" });
            d.Events.Add(new EventDefinition { Day = 10, Type = "stimulus", Town = "millbrook", Amount = 100 });
            d.Events.Add(new EventDefinition { Day = 10, Type = "stimulus", Town = "ironhill", Amount = 100 });
            WorldGenerator.RemoveTown(d, "millbrook");
            Valid(d);
            Assert.DoesNotContain(d.Routes, r => r.From == "millbrook" || r.To == "millbrook");
            Assert.DoesNotContain(d.Traders, t => t.Home == "millbrook" || t.Owner.StartsWith("millbrook:"));
            Assert.Single(d.Events);
            Assert.DoesNotContain("millbrook", d.Nations[0].Bank.Owner);
        }

        [Fact]
        public void Removing_a_nation_takes_its_towns_army_and_wars()
        {
            var d = Sample("border-war");
            string gone = d.Nations[1].Id;
            d.Events.Add(new EventDefinition { Day = 30, Type = "war", From = d.Nations[0].Id, To = gone });
            d.Events.Add(new EventDefinition { Day = 30, Type = "mobilize", Nation = gone, Bp = 500 });
            var towns = d.Towns.Where(t => t.Nation == gone).Select(t => t.Id).ToList();
            WorldGenerator.RemoveNation(d, gone);
            Valid(d);
            Assert.DoesNotContain(d.Nations, n => n.Id == gone);
            Assert.DoesNotContain(d.Towns, t => towns.Contains(t.Id));
            Assert.DoesNotContain(d.Events, e => e.Nation == gone || e.From == gone || e.To == gone || towns.Contains(e.Town ?? ""));
            while (d.Nations.Count > 1) WorldGenerator.RemoveNation(d, d.Nations[1].Id);
            Valid(d);
            Assert.Throws<WorldValidationException>(() => WorldGenerator.RemoveNation(d, d.Nations[0].Id));
        }

        [Fact]
        public void Removing_the_last_town_of_a_nation_removes_the_nation()
        {
            var d = Sample("riverland");
            var n = WorldGenerator.AddNation(d, "Islet", new[] { new WorldGenerator.TownSpec { Population = 1000 } });
            WorldGenerator.RemoveTown(d, d.Towns.Last().Id);
            Valid(d);
            Assert.DoesNotContain(d.Nations, x => x.Id == n.Id);
        }

        [Fact]
        public void Every_sample_grows_and_shrinks_into_a_valid_world()
        {
            foreach (var s in Samples)
            {
                var d = Sample(s);
                foreach (var nation in d.Towns.Select(t => WorldGenerator.NationOf(d, t)).Distinct().ToList())
                    WorldGenerator.AddTown(d, nation, 4000);
                WorldGenerator.AddNation(d, "Newland", new[] { new WorldGenerator.TownSpec { Population = 5000 }, new WorldGenerator.TownSpec { Population = 1500 } });
                var errors = WorldJson.Validate(d);
                Assert.True(errors.Count == 0, s + ": " + string.Join("; ", errors));
                var w = World.FromDefinition(d);
                w.Run(5);
                Assert.Null(w.Ledger.Check());
                WorldGenerator.RemoveTown(d, d.Towns[0].Id);
                WorldGenerator.RemoveNation(d, d.Nations.Last().Id);
                errors = WorldJson.Validate(d);
                Assert.True(errors.Count == 0, s + " after removal: " + string.Join("; ", errors));
                World.FromDefinition(d).Run(5);
            }
        }

        [Fact]
        public void Generated_towns_stay_roughly_stable_for_a_year()
        {
            var d = Sample("riverland");
            WorldGenerator.AddTown(d, "riverland", 3000, "Fernley");
            WorldGenerator.AddNation(d, "Highmoor", new[] { new WorldGenerator.TownSpec { Name = "Highmoor", Population = 7000 }, new WorldGenerator.TownSpec { Name = "Coldwater", Population = 2500 } });
            Valid(d);
            var ids = new[] { "fernley", "highmoor", "coldwater" };
            // a single town can have one bad famine year in any one history, so this looks at the average of three
            var runs = new List<DaySnapshot>[3]; var kept = new Dictionary<string, double>[3];
            System.Threading.Tasks.Parallel.For(0, 3, i =>
            {
                var w = World.FromDefinition(d, (ulong)(i + 1));
                var start = ids.ToDictionary(id => id, id => w.TownById(id).Population);
                var months = runs[i] = new List<DaySnapshot>();
                w.Run(360, x => { if (x.Day % 30 == 0) months.Add(x.Snapshot()); });
                kept[i] = ids.ToDictionary(id => id, id => (double)w.TownById(id).Population / start[id]);
            });
            Assert.All(runs.SelectMany(m => m), m => { Assert.True(m.MoneyConserved); Assert.True(m.GoodsConserved); });
            foreach (var id in ids)
            {
                var t = runs.SelectMany(m => m).Select(m => m.Towns.First(x => x.Id == id)).ToList();
                Assert.InRange(kept.Average(k => k[id]), 0.85, 1.15);
                Assert.True(t.Average(x => x.UnemploymentBp) < 2500, id + " average unemployment " + t.Average(x => x.UnemploymentBp) + " bp");
                double unmet = t.Where(x => x.NeedUnits > 0).Average(x => (double)x.UnmetUnits / x.NeedUnits);
                Assert.True(unmet < 0.15, id + " average unmet need " + unmet.ToString("P1"));
                Assert.InRange(t.Average(x => (double)x.Cpi), 5000, 20000);
            }
        }
    }
}
