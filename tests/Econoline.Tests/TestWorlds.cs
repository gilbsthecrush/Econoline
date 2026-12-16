using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Econoline;

namespace Econoline.Tests
{
    /// <summary>
    /// Worlds for tests. Testvale is a small two-town RLife world (1,500 people, random events off) that a test
    /// reshapes to set up any situation; Riverland is the bundled 12,500-person sample.
    /// </summary>
    static class TestWorlds
    {
        public static string RiverlandPath => Path.Combine(AppContext.BaseDirectory, "riverland.json");
        public static string TestvalePath => Path.Combine(AppContext.BaseDirectory, "worlds", "testvale.json");

        public static WorldDefinition TestvaleDef() => WorldJson.Load(TestvalePath);

        /// <summary>Testvale, after the setup changes its definition.</summary>
        public static World Build(Action<WorldDefinition> setup = null, ulong? seed = null)
        {
            var d = TestvaleDef(); setup?.Invoke(d);
            var errors = WorldJson.Validate(d);
            if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));
            return World.FromDefinition(d, seed);
        }

        /// <summary>Riverland with every optional part off, so a test can switch on only what it is about.</summary>
        public static WorldDefinition PlainRiverland() => Plain(WorldJson.Load(RiverlandPath));
        public static World Riverland(ulong? seed = null) => World.FromDefinition(PlainRiverland(), seed);

        /// <summary>Takes every optional part out of a world.</summary>
        public static WorldDefinition Plain(WorldDefinition d)
        {
            var s = d.Settings; s.Housing = null; s.Politics = null; s.Currencies = null; s.Knowledge = null; s.Partners = null; return d;
        }

        public static Town TownById(this World w, string id) => w.Towns.First(t => t.Id == id);
        public static Good GoodById(this World w, string id) => w.Goods.First(g => g.Id == id);

        /// <summary>Every firm making this recipe goes, and nobody may start one.</summary>
        public static void Ban(this WorldDefinition d, string recipe)
        {
            foreach (var t in d.Towns) { t.Firms.RemoveAll(f => f.Recipe == recipe); t.CanBuild?.Remove(recipe); }
        }

        /// <summary>Clears a good from every market's opening stock.</summary>
        public static void NoOpeningStock(this WorldDefinition d, string good)
        {
            foreach (var t in d.Towns) t.Market.Stock.Remove(good);
        }

        /// <summary>Multiplies every stratum's people and job seekers (more hands than jobs when above 1).</summary>
        public static void ScaleLabour(this WorldDefinition d, int popTimes100, int workforceTimes100)
        {
            foreach (var t in d.Towns) foreach (var h in t.Households)
            {
                h.Population = h.Population * popTimes100 / 100;
                h.Workforce = Math.Min(h.Population, h.Workforce * workforceTimes100 / 100);
            }
        }

        /// <summary>Average hunger (0 to 10,000) of the people in a town.</summary>
        public static long Hunger(this Town t)
        {
            long s = 0, n = 0; foreach (var f in t.Families) foreach (var p in f.Members) { s += p.HungerBp; n++; }
            return n == 0 ? 0 : s / n;
        }

        /// <summary>Runs day by day, calling each after every step.</summary>
        public static void Run(this World w, int days, Action<World> each)
        {
            for (int i = 0; i < days; i++) { w.StepDay(); each(w); }
        }
    }
}
