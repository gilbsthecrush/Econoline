using System.Collections.Generic;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Riverland run once for three years; the tests check it against broad facts of real economies.</summary>
    public sealed class RiverlandRun
    {
        public readonly World World;
        public readonly int StartPopulation, StartFirms;
        public readonly List<DaySnapshot> Months = new List<DaySnapshot>();
        public const int Days = 1080;

        public RiverlandRun()
        {
            World = TestWorlds.Riverland();
            StartPopulation = World.Population; StartFirms = World.Towns.Sum(t => t.Firms.Count);
            World.Run(Days, w => { if (w.Day % 30 == 0) Months.Add(w.Snapshot()); });
        }

        public IEnumerable<TownSnapshot> TownMonths => Months.SelectMany(m => m.Towns);
    }

    public class MacroTests : IClassFixture<RiverlandRun>
    {
        readonly RiverlandRun run;
        public MacroTests(RiverlandRun run) { this.run = run; }

        [Fact]
        public void Money_and_goods_stay_conserved_for_three_years()
        {
            Assert.All(run.Months, m => { Assert.True(m.MoneyConserved); Assert.True(m.GoodsConserved); });
        }

        [Fact]
        public void Population_neither_collapses_nor_explodes()
        {
            int pop = run.World.Population;
            Assert.InRange(pop, run.StartPopulation * 85 / 100, run.StartPopulation * 110 / 100);
        }

        [Fact]
        public void Unemployment_moves_but_stays_in_a_lived_range()
        {
            var u = run.TownMonths.Select(t => t.UnemploymentBp).ToList();
            Assert.InRange(u.Average(), 200, 2000);
            Assert.True(u.Max() > u.Min() + 300, "unemployment should rise and fall");
            // no town sits in a depression (over half its workforce idle) for three months running
            foreach (var id in run.World.Towns.Select(t => t.Id))
            {
                int streak = 0, worst = 0;
                foreach (var m in run.Months) { streak = m.Towns.First(t => t.Id == id).UnemploymentBp > 5000 ? streak + 1 : 0; worst = System.Math.Max(worst, streak); }
                Assert.True(worst < 3, id + " spent " + worst + " months above 50% unemployment");
            }
        }

        [Fact]
        public void Hunger_is_the_exception_not_the_rule()
        {
            var shares = run.TownMonths.Where(t => t.NeedUnits > 0).Select(t => (double)t.UnmetUnits / t.NeedUnits).ToList();
            Assert.True(shares.Average() < 0.10, $"average unmet need {shares.Average():P1}");
            Assert.True(shares.Count(s => s > 0.25) * 10 < shares.Count, "more than one town-month in ten had a quarter of needs unmet");
        }

        [Fact]
        public void Prices_drift_without_running_away()
        {
            foreach (var t in run.TownMonths) Assert.InRange(t.Cpi, 5000, 20000);
            Assert.Contains(run.TownMonths, t => t.InflationBp != 0);
        }

        [Fact]
        public void Businesses_are_born_and_die_and_the_economy_keeps_its_firms()
        {
            var towns = run.World.Towns;
            Assert.True(towns.Sum(t => t.FirmsOpened) > 0);
            Assert.True(towns.Sum(t => t.FirmsClosed) > 0);
            int firms = towns.Sum(t => t.Firms.Count);
            Assert.InRange(firms, run.StartFirms * 40 / 100, run.StartFirms * 250 / 100);
        }

        [Fact]
        public void Wealth_is_unequal_but_not_absolute()
        {
            Assert.All(run.Months, m => Assert.InRange(m.GiniBp, 2500, 8500));
        }

        [Fact]
        public void Trade_goes_on_every_year()
        {
            for (int y = 0; y < RiverlandRun.Days / 360; y++)
                Assert.Contains(run.World.TradeLog, e => e.Day > y * 360 && e.Day <= (y + 1) * 360);
        }
    }
}
