using System;
using System.Collections.Generic;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Families that own businesses together (settings.partners).</summary>
    public class PartnerTests
    {
        static World Riverland(Action<WorldDefinition> setup = null, ulong seed = 4)
        {
            var d = WorldJson.Load(TestWorlds.RiverlandPath); d.Settings.Partners = new PartnerSettingsDefinition(); setup?.Invoke(d);
            var errors = WorldJson.Validate(d); Assert.True(errors.Count == 0, string.Join("\n", errors));
            return World.FromDefinition(d, seed);
        }
        static IEnumerable<Firm> Firms(World w) => w.Towns.SelectMany(t => t.Firms);

        [Fact]
        public void A_world_without_the_module_is_unchanged_by_it()
        {
            var without = TestWorlds.Build(); without.Run(120);
            var off = TestWorlds.Build(d => d.Settings.Partners = new PartnerSettingsDefinition { Enabled = false }); off.Run(120);
            Assert.Equal(without.StateHash(), off.StateHash());
            Assert.All(Firms(without), f => Assert.Empty(f.Partners));
        }

        [Fact]
        public void Threads_do_not_matter_and_the_books_balance()
        {
            World Run(int threads) { var w = Riverland(); w.Parallelism = threads; w.Run(150); return w; }
            var one = Run(1); Assert.Equal(one.StateHash(), Run(8).StateHash()); Assert.Null(one.Ledger.Check());
        }

        [Fact]
        public void Families_start_businesses_together_and_shares_always_add_up()
        {
            var w = Riverland(d => d.Settings.Partners.OpeningSharedFrom = 100000); Assert.All(Firms(w), f => Assert.Empty(f.Partners));
            w.Run(360);
            var shared = Firms(w).Where(f => f.Partners.Count > 0).ToList(); Assert.NotEmpty(shared);
            Assert.All(shared, f =>
            {
                Assert.InRange(f.Partners.Sum(s => s.Bp), 1, 9999); Assert.InRange(f.Partners.Count, 1, 4);
                Assert.DoesNotContain(f.Partners, s => s.Family == f.Owner || s.Family.Size == 0);
                Assert.Equal(f.Partners.Count, f.Partners.Select(s => s.Family).Distinct().Count());
                Assert.Equal(10000, w.ShareBp(f.Owner, f) + f.Partners.Sum(s => w.ShareBp(s.Family, f)));
            });
            Assert.Contains(w.News, n => n.Kind == "founded" && n.Text.Contains("partner"));
        }

        [Fact]
        public void Shares_survive_years_of_deaths_and_inheritance()
        {
            var w = Riverland(d => d.Settings.LifeExpectancyYears = 45); w.Run(720);
            foreach (var f in Firms(w)) { if (f.Owner == null) Assert.Empty(f.Partners); Assert.DoesNotContain(f.Partners, s => s.Family.Size == 0 || s.Family == f.Owner); Assert.True(f.Partners.Sum(s => s.Bp) < 10000); }
            Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void Pooling_savings_lets_more_families_own_a_business()
        {
            double Owners(int partners) { var w = Riverland(d => d.Settings.Partners.MaxPartners = partners); w.Run(720); return w.TallyOf()["businessOwners"]; }
            Assert.True(Owners(5) > Owners(2));
        }

        [Fact]
        public void Bad_settings_are_explained()
        {
            var d = TestWorlds.TestvaleDef(); d.Settings.Partners = new PartnerSettingsDefinition { MaxPartners = 1 };
            Assert.Contains(WorldJson.Validate(d), e => e.Contains("settings.partners"));
        }
    }
}
