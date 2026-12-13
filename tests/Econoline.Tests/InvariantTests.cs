using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>What must hold on every day of every run: money and goods are conserved, nothing goes negative, runs repeat exactly.</summary>
    public class InvariantTests
    {
        static World Stormy() => TestWorlds.Build(d =>
        {
            d.Settings.RandomEvents.Enabled = true;
            d.Settings.RandomEvents.DroughtPerYearBp = 10000; d.Settings.RandomEvents.FirePerYearBp = 10000;
            d.Settings.RandomEvents.EpidemicPerYearBp = 10000; d.Settings.RandomEvents.FloodPerYearBp = 10000;
        });

        [Fact]
        public void Money_is_only_made_and_destroyed_through_logged_channels()
        {
            var w = TestWorlds.Riverland();
            w.Run(120, x =>
            {
                Assert.Null(x.Ledger.Check());
                Assert.Equal(x.Ledger.TotalIssued, x.Ledger.TotalMoney()); // TotalIssued is net of money retired
            });
            Assert.True(w.Ledger.IssueLog.Any(l => l.Contains("seigniorage")), "the central bank's new money should be logged");
        }

        [Fact]
        public void Goods_are_conserved_through_shocks_and_nothing_goes_negative()
        {
            var w = Stormy();
            w.Run(360, x =>
            {
                Assert.Null(x.Ledger.Check());
                Assert.Null(x.GoodsLedger.Check());
                Assert.All(x.Ledger.Accounts, a => Assert.True(a.Balance >= 0, a.Id));
                foreach (var p in x.GoodsLedger.Piles) for (int g = 0; g < x.Goods.Count; g++) Assert.True(p[g] >= 0, p.Owner);
            });
            Assert.Contains(w.News, n => n.Kind == "random");
            foreach (var g in w.Goods) Assert.True(w.GoodsLedger.ProducedTotal(g.Index) > 0, g.Id + " was never made");
        }

        [Fact]
        public void Public_debt_is_on_the_banks_books()
        {
            var w = TestWorlds.Riverland();
            w.Run(240);
            Assert.Equal(w.Nations.Sum(n => n.PublicDebt), w.Banks.Sum(b => b.BondsHeld));
        }

        [Fact]
        public void Same_seed_repeats_exactly_and_a_new_seed_does_not()
        {
            var a = Stormy(); var b = Stormy(); var c = TestWorlds.Build(seed: 99);
            string start = a.StateHash();
            a.Run(120); b.Run(120); c.Run(120);
            Assert.Equal(a.StateHash(), b.StateHash());
            Assert.NotEqual(start, a.StateHash());
            Assert.NotEqual(TestWorlds.Build().Also(x => x.Run(120)).StateHash(), c.StateHash());
        }
    }

    static class Fluent
    {
        public static T Also<T>(this T x, System.Action<T> f) { f(x); return x; }
    }
}
