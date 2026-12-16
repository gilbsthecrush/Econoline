using System;
using System.Linq;
using System.Text.Json;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Playing a world live: orders, causes in the news, goals and following people.</summary>
    public class LiveTests
    {
        static EventDefinition Tax(int bp) => new EventDefinition { Type = "tax", IncomeTaxBp = bp };

        [Fact]
        public void A_run_with_live_orders_can_be_repeated_exactly_from_its_file()
        {
            var live = TestWorlds.Build(); live.Run(40);
            live.Enact(Tax(3000)); live.Enact(Tax(2500)); live.Run(20);
            Assert.All(live.Towns, t => Assert.Equal(2500, t.IncomeTaxBp)); // orders of one day are carried out in the order given
            live.Enact(new EventDefinition { Type = "stimulus", Amount = 5000 }); live.Run(30);

            var again = TestWorlds.Build(d => d.Events.AddRange(live.Enacted)); again.Run(90);
            Assert.Equal(again.StateHash(), live.StateHash());
            Assert.Equal(new[] { 41, 41, 61 }, live.Enacted.Select(e => e.Day));
            Assert.Throws<WorldValidationException>(() => live.Enact(new EventDefinition { Type = "minWage", Amount = 0 }));
        }

        [Fact]
        public void A_jump_of_many_days_gives_every_day_its_own_figures()
        {
            string Rows(params int[] jumps)
            {
                var live = new Cli.LiveSession(TestWorlds.TestvaleDef(), 5); var all = new System.Collections.Generic.List<string>();
                foreach (int days in jumps)
                {
                    using var j = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(live.Handle("step", new Cli.LiveSession.Request { Days = days })));
                    foreach (var r in j.RootElement.GetProperty("rows").EnumerateArray()) all.Add(r.GetRawText());
                }
                return string.Join("\n", all);
            }
            Assert.Equal(Rows(1, 1, 1, 1, 1, 1), Rows(6));
        }

        [Fact]
        public void Goals_and_followed_people_change_nothing_in_the_world()
        {
            var plain = TestWorlds.Build(); plain.Run(200);
            var watched = TestWorlds.Build(d => d.Goals = new System.Collections.Generic.List<GoalDefinition> { new GoalDefinition { Measure = "unemployment", Max = 100, Until = 150 } });
            foreach (var t in watched.Towns) watched.Follow(t.Families[0].Members[0]);
            watched.Run(200);
            Assert.Equal(plain.StateHash(), watched.StateHash());
        }

        [Fact]
        public void Goals_are_won_and_lost()
        {
            var w = TestWorlds.Build();
            var easy = w.AddGoal(new GoalDefinition { Label = "Stay alive", Measure = "population", Min = 1, Until = 60 });
            var impossible = w.AddGoal(new GoalDefinition { Measure = "population", Min = 1000000, Until = 60, Days = 10 });
            var reach = w.AddGoal(new GoalDefinition { Kind = "reach", Measure = "cpi", Min = 1, Until = 60, Days = 5, Town = "hub" });
            var never = w.AddGoal(new GoalDefinition { Kind = "reach", Measure = "unemployment", Min = 101, Until = 30 });
            w.Run(61);
            Assert.Equal(new[] { GoalStatus.Met, GoalStatus.Failed, GoalStatus.Met, GoalStatus.Failed }, w.Goals.Select(g => g.Status));
            Assert.Equal(new[] { 60, 11, 5, 30 }, w.Goals.Select(g => g.DecidedDay));
            Assert.Equal(4, w.News.Count(n => n.Kind == "goal"));
            Assert.Throws<WorldValidationException>(() => w.AddGoal(new GoalDefinition { Measure = "happiness", Min = 1 }));
        }

        [Fact]
        public void News_says_why_prices_rose()
        {
            var w = TestWorlds.Build(d => d.Events.Add(new EventDefinition { Day = 60, Type = "yield", Recipe = "grow-grain", Bp = 2000, Days = 200, Label = "Blight" }));
            w.Run(300);
            Assert.Contains(w.News, n => (n.Kind == "prices" || n.Kind == "famine") && n.Cause != null && n.Cause.Contains("Blight"));
        }

        [Fact]
        public void Closures_give_the_reason_they_failed()
        {
            var w = TestWorlds.Riverland(); w.Run(250);
            var shut = w.News.Where(n => n.Kind == "closed" || n.Kind == "bankrupt").ToList();
            Assert.NotEmpty(shut); Assert.All(shut, n => Assert.False(string.IsNullOrEmpty(n.Cause)));
        }

        [Fact]
        public void A_followed_persons_story_matches_their_life()
        {
            var w = TestWorlds.Build(); w.Run(5);
            // twenty people, because any one of them may well keep the same job for years
            var picked = w.People.Where(x => x.Employer != null && x.AgeYears < 40 && x.Employer.Kind == FirmKind.Producer).Take(20).ToList();
            var lives = picked.Select(p => (person: p, life: w.Follow(p), at: p.Employer)).ToList();
            Assert.Same(lives[0].life, w.Follow(picked[0]));
            int changed = 0;
            for (int i = 0; i < 360; i++)
            {
                w.StepDay();
                foreach (var x in lives.Where(x => x.person.Employer != x.at || !x.person.Alive).ToList())
                {
                    Assert.NotEmpty(x.life.Story); Assert.Equal(w.Day, x.life.Story.Last().Day);
                    changed++; lives.Remove(x);
                }
            }
            Assert.True(changed > 0, "in a year some of twenty people should change jobs");
        }

        [Fact]
        public void The_live_session_plays_orders_and_keeps_to_its_own_page()
        {
            var s = new Cli.LiveSession(TestWorlds.TestvaleDef(), 1);
            string Json(object o) => JsonSerializer.Serialize(o, WorldJson.Options);
            Assert.Contains("\"routes\"", Json(s.Handle("start", null)));
            s.Handle("order", new Cli.LiveSession.Request { Event = Tax(1234) });
            using (var doc = JsonDocument.Parse(Json(s.Handle("step", new Cli.LiveSession.Request { Days = 30 }))))
            {
                Assert.Equal(30, doc.RootElement.GetProperty("rows").GetArrayLength());
                Assert.All(doc.RootElement.GetProperty("towns").EnumerateArray(), t => Assert.Equal(1234, t.GetProperty("incomeTaxBp").GetInt32()));
                var same = TestWorlds.Build(d => d.Events.Add(new EventDefinition { Day = 1, Type = "tax", IncomeTaxBp = 1234 }), 1); same.Run(30);
                Assert.Equal(same.StateHash(), doc.RootElement.GetProperty("hash").GetString());
            }
            using (var doc = JsonDocument.Parse(Json(s.Handle("find", new Cli.LiveSession.Request { Kind = "any" }))))
            {
                int id = doc.RootElement.GetProperty("people")[0].GetProperty("id").GetInt32();
                Assert.Contains("\"story\"", Json(s.Handle("follow", new Cli.LiveSession.Request { Person = id })));
            }
        }
    }
}
