using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Econoline
{
    /// <summary>
    /// The same world lived many times, each with its own seed, to see which outcomes are likely and which were luck.
    /// For every measure of the whole world and of each nation it keeps the middle value (median) and the range that 8 in 10 runs fall in.
    /// </summary>
    public sealed class Ensemble
    {
        /// <summary>One measure over time: the 10th percentile, the median and the 90th percentile of the runs, per day, and every run's value on the final day.</summary>
        public sealed class Range
        {
            public double[] Low, Middle, High;
            /// <summary>Final-day values in seed order.</summary>
            public double[] Final;
        }

        /// <summary>A nation, or the whole world (Id is null).</summary>
        public sealed class Area
        {
            public string Id, Name;
            /// <summary>Ranges by measure name: <see cref="Report.Measures"/>, then those of the parts that are switched on (<see cref="World.Measures"/>).</summary>
            public Dictionary<string, Range> Ranges = new Dictionary<string, Range>();
        }

        /// <summary>The run with the first seed, with its full history, for the detailed report.</summary>
        public World First { get; private set; }
        public int Runs { get; private set; }
        public ulong FirstSeed { get; private set; }
        public int Days { get; private set; }
        /// <summary>The whole world first, then each nation.</summary>
        public List<Area> Areas { get; } = new List<Area>();

        /// <summary>Runs <paramref name="def"/> for <paramref name="days"/> days with seeds S, S+1, ... (S = <paramref name="seed"/> or the world's own), as many at once as there are cores. The result does not depend on the number of cores.</summary>
        public static Ensemble Run(WorldDefinition def, int days, int runs, ulong? seed = null)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            if (days < 1) throw new ArgumentException("days must be 1 or more.");
            if (runs < 2) throw new ArgumentException("runs must be 2 or more.");
            var e = new Ensemble { Runs = runs, FirstSeed = seed ?? def.Seed, Days = days };
            string json = WorldJson.Serialize(def); // every run gets its own copy
            int cores = Environment.ProcessorCount, atOnce = Math.Min(runs, cores);
            int fixedOnes = Report.Measures.Length;
            var got = new double[runs][][][]; // run, area, measure, day
            var failed = new Exception[runs];
            Parallel.For(0, runs, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, (r, loop) =>
            {
                try
                {
                    var w = World.FromDefinition(WorldJson.Parse(json), unchecked(e.FirstSeed + (ulong)r));
                    w.Parallelism = Math.Max(1, cores / atOnce); w.KeepHistory = r == 0;
                    var ids = new List<string> { null }; ids.AddRange(w.Nations.Select(n => n.Id));
                    int extra = Extras(w).Count, measures = fixedOnes + extra;
                    var mine = ids.Select(_ => Enumerable.Range(0, measures).Select(__ => new double[days]).ToArray()).ToArray();
                    var prices = w.Goods.ToDictionary(g => g.Id, g => g.BasePrice);
                    for (int d = 0; d < days; d++)
                    {
                        w.StepDay();
                        var s = r == 0 ? w.History[w.History.Count - 1] : w.Snapshot(w.LastConservationError);
                        for (int a = 0; a < ids.Count; a++) { var v = Report.Measure(s, ids[a], prices, w.Definition.Currency.MinorPerMajor); for (int m = 0; m < fixedOnes; m++) mine[a][m][d] = v[m]; for (int m = 0; m < extra; m++) mine[a][fixedOnes + m][d] = s.Modules[a][m]; }
                    }
                    foreach (var area in mine) for (int m = 0; m < fixedOnes; m++) Report.Finish(m, area[m]);
                    got[r] = mine; if (r == 0) e.First = w;
                }
                catch (Exception x) { failed[r] = x; loop.Stop(); }
            });
            var bad = failed.FirstOrDefault(x => x != null); if (bad != null) ExceptionDispatchInfo.Capture(bad).Throw();

            e.Areas.Add(new Area { Name = "Whole world" });
            foreach (var n in e.First.Nations) e.Areas.Add(new Area { Id = n.Id, Name = n.Name });
            var sorted = new double[runs]; var names = Report.Measures.Concat(Extras(e.First).Select(x => x.Name)).ToArray();
            for (int a = 0; a < e.Areas.Count; a++)
                for (int m = 0; m < names.Length; m++)
                {
                    var q = new Range { Low = new double[days], Middle = new double[days], High = new double[days], Final = got.Select(x => x[a][m][days - 1]).ToArray() };
                    for (int d = 0; d < days; d++)
                    {
                        for (int r = 0; r < runs; r++) sorted[r] = got[r][a][m][d];
                        Array.Sort(sorted);
                        q.Low[d] = Quantile(sorted, 0.1); q.Middle[d] = Quantile(sorted, 0.5); q.High[d] = Quantile(sorted, 0.9);
                    }
                    e.Areas[a].Ranges[names[m]] = q;
                }
            return e;
        }

        /// <summary>Measures of the parts of the simulation that are on, in the order of <see cref="DaySnapshot.Modules"/>.</summary>
        internal static List<MeasureInfo> Extras(World w) => w.Measures.Where(m => m.Module != null).ToList();

        /// <summary>The value a share <paramref name="q"/> of the sorted numbers lie below, with straight lines between neighbours.</summary>
        public static double Quantile(double[] sorted, double q)
        {
            if (sorted == null || sorted.Length == 0) throw new ArgumentException("No values.");
            double at = q * (sorted.Length - 1); int i = (int)at;
            return i + 1 >= sorted.Length ? sorted[sorted.Length - 1] : sorted[i] + (sorted[i + 1] - sorted[i]) * (at - i);
        }
    }
}
