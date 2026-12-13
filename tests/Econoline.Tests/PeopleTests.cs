using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>People and families: generated from strata, born, ageing and dying, feeding themselves when markets fail.</summary>
    public class PeopleTests
    {
        [Fact]
        public void Every_person_and_family_is_generated_from_the_strata()
        {
            var def = TestWorlds.TestvaleDef();
            var w = World.FromDefinition(def);
            Assert.Equal(def.Towns.Sum(t => t.Households.Sum(h => h.Population)), w.Population);
            foreach (var t in w.Towns)
            {
                var people = t.Families.SelectMany(f => f.Members).ToList();
                Assert.Contains(people, p => p.AgeYears < 15);
                Assert.Contains(people, p => p.AgeYears >= 65);
                Assert.Contains(t.Families, f => f.Members.Count >= 3);
                Assert.All(t.Families, f => Assert.False(string.IsNullOrEmpty(f.Class)));
            }
        }

        [Fact]
        public void People_are_born_and_die_unless_demography_is_switched_off()
        {
            var live = TestWorlds.Build(); live.Run(360);
            Assert.True(live.Towns.Sum(t => t.Births) > 0);
            Assert.True(live.Towns.Sum(t => t.Deaths) > 0);

            var frozen = TestWorlds.Build(d => d.Settings.PopulationDynamics = false);
            int start = frozen.Population; frozen.Run(360);
            Assert.Equal(start, frozen.Population);
            Assert.Equal(0, frozen.Towns.Sum(t => t.Births + t.Deaths));
        }

        static long BrookHunger(bool fishCounts) => TestWorlds.Build(d =>
        {
            d.Ban("bake"); d.NoOpeningStock("food"); d.Settings.Subsistence = null;
            if (!fishCounts) d.Needs[0].Substitutes.Clear();
        }).Also(w => w.Run(60)).TownById("brook").Hunger();

        [Fact]
        public void Hungry_families_turn_to_a_substitute_when_their_staple_is_gone()
        {
            long withFish = BrookHunger(true), without = BrookHunger(false);
            Assert.True(withFish * 2 < without, $"hunger with fish {withFish}, without {without}");
        }

        [Fact]
        public void Idle_adults_grow_some_food_at_home()
        {
            World Make(bool subsistence) => TestWorlds.Build(d =>
            {
                d.Ban("bake"); d.Ban("fish"); d.NoOpeningStock("food"); d.NoOpeningStock("fish");
                d.ScaleLabour(100, 150);
                if (!subsistence) d.Settings.Subsistence = null;
            });
            var home = Make(true); home.Run(60);
            var none = Make(false); none.Run(60);
            Assert.True(home.GoodsLedger.ProducedTotal(home.GoodById("food").Index) > 0, "home production should make food");
            Assert.Equal(0, none.GoodsLedger.ProducedTotal(none.GoodById("food").Index));
            Assert.True(home.Towns.Sum(t => t.Hunger()) < none.Towns.Sum(t => t.Hunger()));
        }

        [Fact]
        public void Without_food_people_starve_and_die()
        {
            var w = TestWorlds.Build(d =>
            {
                d.Ban("bake"); d.Ban("fish"); d.NoOpeningStock("food"); d.NoOpeningStock("fish");
                d.Settings.Subsistence = null;
            });
            long hungerDeaths = 0;
            w.Run(180, x => hungerDeaths += x.Snapshot().Towns.Sum(t => t.HungerDeathsToday));
            Assert.True(hungerDeaths > 0);
            Assert.True(w.Towns.All(t => t.Hunger() > 5000));
        }
    }
}
