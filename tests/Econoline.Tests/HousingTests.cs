using System;
using System.IO;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Homes, rents, mortgages and household loans (settings.housing).</summary>
    public class HousingTests
    {
        static void On(WorldDefinition d) => d.Settings.Housing = new HousingSettingsDefinition();

        /// <summary>Every home has one occupant who agrees, every owner knows it, and bank loans add up.</summary>
        static void Consistent(World w)
        {
            Assert.Null(w.Ledger.Check()); Assert.Null(w.GoodsLedger.Check());
            foreach (var t in w.Towns)
            {
                foreach (var h in t.Homes)
                {
                    if (h.Occupant != null) Assert.Same(h, h.Occupant.Home);
                    if (h.Owner != null) Assert.Contains(h, h.Owner.HomesOwned);
                    if (h.Loan != null) Assert.Same(h, h.Loan.Home);
                }
                foreach (var f in t.Families)
                {
                    if (f.Home != null) Assert.Same(f, f.Home.Occupant);
                    Assert.All(f.HomesOwned, h => Assert.Same(f, h.Owner));
                }
            }
        }

        [Fact]
        public void A_world_without_the_module_is_unchanged_by_it()
        {
            var without = TestWorlds.Build(); without.Run(120);
            var off = TestWorlds.Build(d => d.Settings.Housing = new HousingSettingsDefinition { Enabled = false }); off.Run(120);
            Assert.Equal(without.StateHash(), off.StateHash());
            Assert.All(without.Towns, t => Assert.Empty(t.Homes));
            Assert.DoesNotContain(without.Measures, m => m.Module == "Housing");
        }

        [Fact]
        public void Homes_owners_tenants_and_loans_stay_consistent()
        {
            var w = TestWorlds.Build(On); w.KeepHistory = true;
            Consistent(w);
            Assert.All(w.Towns, t => Assert.InRange(t.OwnersBp, 4000, 8000));
            w.Run(720, x => { if (x.Day % 30 == 0) Consistent(x); });
            int families = w.Towns.Sum(t => t.Families.Count), homeless = w.Towns.Sum(t => t.Families.Count(f => f.Home == null));
            Assert.True(homeless * 20 < families, homeless + " of " + families + " families have no home");
            Assert.True(w.Towns.Sum(t => t.Homes.Count(h => h.Loan != null)) > 0);
            Assert.Contains(w.Measures, m => m.Name == "rent");
            Assert.True(w.TallyOf()["rent"] > 0);
            Assert.Equal(w.Measures.Count(m => m.Module != null), w.History[0].Modules[0].Length);
        }

        [Fact]
        public void The_number_of_threads_does_not_change_housing()
        {
            string Hash(int threads) { var w = TestWorlds.Build(On); w.Parallelism = threads; w.Run(100); return w.StateHash(); }
            Assert.Equal(Hash(1), Hash(8));
        }

        [Fact]
        public void A_world_without_banks_can_still_have_housing()
        {
            var d = WorldJson.Load(Path.Combine(ParallelTests.Root(), "tests", "Econoline.Tests", "worlds", "three-towns.json")); On(d);
            var w = World.FromDefinition(d); w.Run(200); Consistent(w);
            Assert.All(w.Towns, t => Assert.NotEmpty(t.Homes));
        }

        [Fact]
        public void A_rent_cap_holds_down_the_rents_of_sitting_tenants()
        {
            var w = TestWorlds.Build(d => { On(d); d.Events.Add(new EventDefinition { Day = 1, Type = "rentCap", Amount = 0 }); });
            w.Run(1);
            var before = w.Towns.SelectMany(t => t.Homes).Where(h => h.Occupant != null && !h.OwnerOccupied).ToDictionary(h => h, h => (h.Occupant, h.Rent));
            w.Run(400);
            var sat = before.Where(x => x.Key.Occupant == x.Value.Occupant && !x.Key.OwnerOccupied).ToList();
            Assert.NotEmpty(sat);
            Assert.All(sat, x => Assert.True(x.Key.Rent <= x.Value.Rent));
        }

        [Fact]
        public void A_property_tax_fills_the_town_purse()
        {
            long Purse(int bp) { var w = TestWorlds.Build(d => { On(d); d.Events.Add(new EventDefinition { Day = 1, Type = "propertyTax", Bp = bp }); }); w.Run(31); return w.Towns.Sum(t => t.Treasury.Balance); }
            Assert.True(Purse(300) > Purse(0));
        }

        [Fact]
        public void Homes_the_town_orders_get_built_and_let()
        {
            var w = TestWorlds.Build(d => { On(d); d.Events.Add(new EventDefinition { Day = 5, Type = "buildHomes", Amount = 5, Town = "hub" }); });
            w.Run(5); var ordered = w.TownById("hub").Homes.Where(h => h.Owner == null && !h.Finished).ToList();
            Assert.Equal(5, ordered.Count);
            w.Run(720);
            Assert.True(ordered.Count(h => h.Finished) >= 3, ordered.Count(h => h.Finished) + " finished");
        }

        [Fact]
        public void Housing_orders_need_the_module()
        {
            var w = TestWorlds.Build();
            foreach (string type in new[] { "rentCap", "propertyTax", "buildHomes" })
                Assert.Throws<WorldValidationException>(() => w.Enact(new EventDefinition { Type = type, Amount = 1, Bp = 1 }));
            Assert.NotEmpty(WorldJson.Validate(Changed(h => h.MaxLoanToValueBp = 12000)));
            Assert.NotEmpty(WorldJson.Validate(Changed(h => h.RentYieldBp = 0)));
        }
        static WorldDefinition Changed(Action<HousingSettingsDefinition> change) { var d = TestWorlds.TestvaleDef(); On(d); change(d.Settings.Housing); return d; }
    }
}
