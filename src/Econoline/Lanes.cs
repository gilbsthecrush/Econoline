using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Econoline
{
    /// <summary>
    /// The private notebook of one town while towns are worked on side by side. It holds the town's own random stream and its tallies;
    /// money bound for an account that towns share (a nation's treasury, a bank) waits here until every town is done. The notebooks are
    /// then added up in town order, so the result does not depend on how many threads there were or which finished first.
    /// </summary>
    internal sealed class Lane
    {
        [ThreadStatic] internal static Lane Current;

        internal Rng Rng;
        internal readonly long[] Produced, Consumed;
        internal readonly Dictionary<string, long> Flows = new Dictionary<string, long>();
        internal readonly List<Account> Payees = new List<Account>();
        internal readonly List<long> Dues = new List<long>();
        /// <summary>Payments into another currency: they are exchanged when every town is done.</summary>
        internal readonly List<(int currency, Account to, long amount)> Abroad = new List<(int, Account, long)>();

        internal Lane(Rng rng, int goods) { Rng = rng; Produced = new long[goods]; Consumed = new long[goods]; }

        internal void Credit(Account to, long amount)
        {
            for (int i = 0; i < Payees.Count; i++) if (Payees[i] == to) { Dues[i] += amount; return; }
            Payees.Add(to); Dues.Add(amount);
        }

        internal void Reset()
        {
            Array.Clear(Produced, 0, Produced.Length); Array.Clear(Consumed, 0, Consumed.Length);
            Flows.Clear(); Payees.Clear(); Dues.Clear(); Abroad.Clear();
        }

        internal static void Forbid(string what)
        {
            if (Current != null) throw new InvalidOperationException(what + " touches books that all towns share, so it cannot happen while towns run side by side.");
        }
    }

    // Running towns side by side. Work that stays inside one town goes through EachTown; everything that crosses town lines
    // (loans, closures, births, deaths, marriages, trade, migration, government, war) runs one at a time, in a fixed order.
    public sealed partial class World
    {
        int parallelism = Environment.ProcessorCount;
        /// <summary>Most threads a day may use (default: one per processor core). The result is the same whatever the number; 1 keeps everything on the calling thread.</summary>
        public int Parallelism { get => parallelism; set => parallelism = Math.Max(1, value); }

        /// <summary>The random stream in use: the town's own while towns run side by side, else the world's.</summary>
        Rng rng => Lane.Current?.Rng ?? worldRng;
        Lane[] lanes;

        /// <summary>Does one piece of work for every town, side by side, then adds up what they did to the shared books in town order.</summary>
        void EachTown(Action<Town> work)
        {
            if (lanes == null || lanes.Length != towns.Count) lanes = towns.Select(t => new Lane(t.rng, goods.Count)).ToArray();
            // biggest town first, so no thread is left waiting for a big town that started last
            var order = new int[towns.Count]; var size = new int[towns.Count];
            for (int i = 0; i < order.Length; i++) { order[i] = i; size[i] = -towns[i].families.Count; }
            Array.Sort(size, order);
            SideBySide(order.Length, k =>
            {
                int i = order[k]; var before = Lane.Current;
                Lane.Current = lanes[i];
                try { work(towns[i]); } finally { Lane.Current = before; }
            });
            foreach (var lane in lanes)
            {
                Ledger.Merge(lane); GoodsLedger.Merge(lane);
                for (int g = 0; g < goods.Count; g++) { producedToday[g] += lane.Produced[g]; consumedToday[g] += lane.Consumed[g]; }
                lane.Reset();
            }
        }

        /// <summary>Runs job 0..n-1 on up to <see cref="Parallelism"/> threads. The jobs must not touch each other's data.</summary>
        void SideBySide(int n, Action<int> job)
        {
            int threads = Math.Min(parallelism, n);
            if (threads <= 1) { for (int i = 0; i < n; i++) job(i); return; }
            int next = -1;
            try
            {
                Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, _ =>
                {
                    for (int i; (i = Interlocked.Increment(ref next)) < n;) job(i);
                });
            }
            catch (AggregateException e) { ExceptionDispatchInfo.Capture(e.InnerExceptions[0]).Throw(); }
        }
    }
}
