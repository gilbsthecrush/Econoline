using System;
using System.Collections.Generic;

namespace Econoline
{
    public sealed partial class World
    {
        /// <summary>Unmet share of essential needs over the review period, in bp.</summary>
        static long UnmetBp(Household h) => h.periodNeed <= 0 ? 0 : h.periodUnmet * 10000 / h.periodNeed;

        void BirthsAndDeaths(Town t, int days)
        {
            var s = Settings;
            foreach (var h in t.households)
            {
                if (h.Population <= 0) continue;
                long u = UnmetBp(h);
                // births fall and deaths rise with hunger; fractions of a person carry over
                h.popCarryMilli += (long)h.Population * s.BirthRatePerYearBp * (10000 - u) / 10000 * days * 1000 / (365L * 10000);
                h.deathCarryMilli += (long)h.Population * (s.DeathRatePerYearBp + s.FamineDeathPerYearBp * u / 10000) * days * 1000 / (365L * 10000);
                long born = h.popCarryMilli / 1000, died = Math.Min(h.Population, h.deathCarryMilli / 1000);
                h.popCarryMilli -= born * 1000; h.deathCarryMilli -= died * 1000;
                if (born == 0 && died == 0) continue;
                h.Births += born; h.Deaths += died;
                h.SetPopulation((int)(h.Population + born - died));
            }
        }

        /// <summary>How well a stratum's income covers its needs (10000 = exactly), minus a penalty for hunger.</summary>
        long Prospects(Household h)
        {
            long provision = Math.Max(1, Provision(h));
            return h.incomeEma * 10000 / provision - 2 * UnmetBp(h);
        }

        bool MayMigrate(Route r)
        {
            if (r.ClosedUntilDay >= Day) return false;
            var a = r.A.Nation; var b = r.B.Nation;
            return a == b || ((a == null || a.OpenBorders) && (b == null || b.OpenBorders));
        }

        void Migration()
        {
            var s = Settings;
            foreach (var r in routes)
            {
                if (!MayMigrate(r)) continue;
                foreach (var ha in r.A.households)
                {
                    Household hb = null;
                    foreach (var x in r.B.households) if (x.Id == ha.Id) { hb = x; break; }
                    if (hb == null) continue;
                    long pa = Prospects(ha), pb = Prospects(hb);
                    // relative gap: how much better (in bp) the better town's prospects are; crossing a border needs twice the gap
                    long best = Math.Max(Math.Max(pa, pb), 1), gap = Math.Abs(pb - pa) * 10000 / best;
                    long threshold = r.A.Nation == r.B.Nation ? s.MigrationGapBp : 2L * s.MigrationGapBp;
                    if (gap <= threshold) continue;
                    var from = pb > pa ? ha : hb; var to = pb > pa ? hb : ha;
                    long movers = (long)from.Population * s.MigrationBp * Math.Min(10000, gap - threshold) / (10000L * 10000);
                    movers = Math.Min(movers, from.Population / 4);
                    if (movers <= 0) continue;
                    Move(from, to, (int)movers, "migration");
                    from.MigratedOut += movers; to.MigratedIn += movers;
                }
            }
        }

        void Mobility(Town t)
        {
            var s = Settings;
            // strata are listed poorest first; people rise when they are nearly as rich as the stratum above, and fall when it is poorer than theirs
            for (int i = 0; i + 1 < t.households.Count; i++)
            {
                var lo = t.households[i]; var hi = t.households[i + 1];
                if (lo.Population <= 1 || hi.Population <= 1) continue;
                if (lo.CashPerHead * 10000 >= hi.CashPerHead * s.MobilityThresholdBp)
                {
                    int n = Share(lo.Population, s.MobilityBp); if (n <= 0) continue;
                    Move(lo, hi, n, "mobility"); lo.MovedUp += n;
                }
                else if (hi.CashPerHead < lo.CashPerHead)
                {
                    int n = Share(hi.Population, s.MobilityBp); if (n <= 0) continue;
                    Move(hi, lo, n, "mobility"); hi.MovedDown += n;
                }
            }
        }

        /// <summary>people x bp, with the fraction rounded up or down at random (seeded), so small strata still move occasionally.</summary>
        int Share(int people, int bp)
        {
            long milli = (long)people * bp * 1000 / 10000;
            return (int)(milli / 1000 + (rng.Range(0, 999) < milli % 1000 ? 1 : 0));
        }

        /// <summary>Moves people between strata or towns; each takes their per-head share of the wallet with them.</summary>
        void Move(Household from, Household to, int people, string memo)
        {
            people = Math.Min(people, from.Population);
            if (people <= 0) return;
            long cash = from.Wallet.Balance * people / Math.Max(1, from.Population);
            Ledger.Transfer(from.Wallet, to.Wallet, cash, memo);
            from.SetPopulation(from.Population - people);
            to.SetPopulation(to.Population + people);
        }
    }
}
