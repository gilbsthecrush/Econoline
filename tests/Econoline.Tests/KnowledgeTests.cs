using System;
using System.Collections.Generic;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Schools, college, research and the spread of know-how (settings.knowledge).</summary>
    public class KnowledgeTests
    {
        static World Riverland(Action<WorldDefinition> setup = null, ulong seed = 5)
        {
            var d = WorldJson.Load(TestWorlds.RiverlandPath); d.Settings.Knowledge = new KnowledgeSettingsDefinition(); setup?.Invoke(d);
            var errors = WorldJson.Validate(d); Assert.True(errors.Count == 0, string.Join("\n", errors));
            return World.FromDefinition(d, seed);
        }
        static IEnumerable<Firm> Makers(World w) => w.Towns.SelectMany(t => t.Firms).Where(f => f.Recipe != null);

        [Fact]
        public void A_world_without_the_module_is_unchanged_by_it()
        {
            var without = TestWorlds.Build(); without.Run(120);
            var off = TestWorlds.Build(d => d.Settings.Knowledge = new KnowledgeSettingsDefinition { Enabled = false }); off.Run(120);
            Assert.Equal(without.StateHash(), off.StateHash());
            Assert.All(Makers(without), f => Assert.Equal(10000, f.KnowHowBp));
        }

        [Fact]
        public void Threads_do_not_matter_and_the_books_balance()
        {
            World Run(int threads) { var w = Riverland(); w.Parallelism = threads; w.Run(150); return w; }
            var one = Run(1); Assert.Equal(one.StateHash(), Run(8).StateHash()); Assert.Null(one.Ledger.Check());
        }

        [Fact]
        public void Free_college_fills_the_lecture_halls()
        {
            int Students(int fee) { var w = Riverland(d => d.Settings.Knowledge.CollegeFeeBp = fee); w.Run(540); return w.People.Count(p => p.Student); }
            int free = Students(0), dear = Students(12000);
            Assert.True(free > dear * 2 + 5, free + " against " + dear);
        }

        [Fact]
        public void Those_who_study_do_not_work_and_come_out_more_skilled()
        {
            var w = Riverland(d => { d.Settings.Knowledge.CollegeFeeBp = 0; d.Settings.Knowledge.CollegeYears = 1; });
            w.Run(200); var class1 = w.People.Where(p => p.Student).ToDictionary(p => p, p => p.SkillBp);
            Assert.NotEmpty(class1); Assert.All(class1.Keys, p => { Assert.Null(p.Employer); Assert.InRange(p.AgeYears, 18, 19); });
            w.Run(370);
            Assert.All(class1.Where(x => x.Key.Alive), x => { Assert.True(x.Key.Graduate); Assert.True(x.Key.SkillBp > x.Value); });
        }

        [Fact]
        public void Research_finds_better_ways_and_others_copy_them()
        {
            World Run(Action<KnowledgeSettingsDefinition> change) { var w = Riverland(d => change(d.Settings.Knowledge)); w.Run(1080); return w; }
            // everyone starts equal: without ideas nobody ever gets better
            Assert.All(Makers(Run(k => { k.OpeningSpreadBp = 0; k.IdeasPerYearBp = 0; })), f => Assert.Equal(10000, f.KnowHowBp));
            Assert.True(Run(k => k.OpeningSpreadBp = 0).TallyOf()["knowHow"] > 100.3);
            // unequal and without ideas: copying closes the gaps, and cannot take anyone past the best there was
            double Worst(int copying, out int best) { var w = Run(k => { k.OpeningSpreadBp = 2000; k.IdeasPerYearBp = 0; k.DiffusionPerYearBp = copying; }); var l = Makers(w).Where(f => f.Workers.Count > 0).Select(f => f.KnowHowBp).OrderBy(x => x).ToList(); best = l.Last(); return l[l.Count / 10]; }
            Assert.True(Worst(3000, out int b) > Worst(0, out _) + 200); Assert.InRange(b, 10000, 12000);
        }

        [Fact]
        public void Research_support_is_paid_for_and_raises_research()
        {
            World Run(int bp) { var w = Riverland(d => { if (bp > 0) d.Events.Add(new EventDefinition { Day = 1, Type = "researchSupport", Bp = bp }); }); w.Run(720); return w; }
            double Share(World w) { var f = Makers(w).Where(x => x.Workers.Count > 0).ToList(); return f.Sum(x => (double)x.ResearchBp * x.Workers.Count) / f.Sum(x => x.Workers.Count); }
            var with = Run(5000);
            Assert.True(Share(with) > Share(Run(0)) * 1.3);
            Assert.True(with.Ledger.FlowsToday.TryGetValue("research grant", out var paid) && paid > 0);
        }

        [Fact]
        public void Towns_with_fewer_public_staff_have_fuller_classes()
        {
            double Schools(int minutes) { var w = Riverland(d => { foreach (var t in d.Towns) t.PublicMinutesPerHead = minutes; }); w.Run(180); return w.TallyOf()["schools"]; }
            Assert.True(Schools(8) < Schools(30) - 10);
        }

        [Fact]
        public void Bad_settings_are_explained()
        {
            List<string> Errors(Action<WorldDefinition> setup) { var d = TestWorlds.TestvaleDef(); d.Settings.Knowledge = new KnowledgeSettingsDefinition(); setup(d); return WorldJson.Validate(d); }
            Assert.Contains(Errors(d => d.Settings.Knowledge.DiffusionPerYearBp = 20000), e => e.Contains("diffusionPerYearBp"));
            Assert.Contains(Errors(d => d.Settings.Knowledge.CollegeYears = 11), e => e.Contains("collegeYears"));
            Assert.Contains(Errors(d => { d.Settings.Knowledge = null; d.Events.Add(new EventDefinition { Day = 1, Type = "collegeFee" }); }), e => e.Contains("settings.knowledge"));
        }
    }
}
