using System;
using System.Collections.Generic;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Approval, elections, strikes and governments that react (settings.politics).</summary>
    public class PoliticsTests
    {
        static void On(WorldDefinition d) => d.Settings.Politics = new PoliticsSettingsDefinition();
        static EventDefinition Ev(int day, string type, long amount = 0, int bp = 0) => new EventDefinition { Day = day, Type = type, Amount = amount, Bp = bp };

        [Fact]
        public void A_world_without_the_module_is_unchanged_by_it()
        {
            var without = TestWorlds.Build(); without.Run(120);
            var off = TestWorlds.Build(d => d.Settings.Politics = new PoliticsSettingsDefinition { Enabled = false }); off.Run(120);
            Assert.Equal(without.StateHash(), off.StateHash());
            Assert.All(without.Nations, n => Assert.Null(n.Government));
        }

        [Fact]
        public void Elections_come_round_on_time_and_every_vote_is_counted()
        {
            var w = TestWorlds.Build(d => { On(d); d.Settings.Politics.FirstElectionDay = 60; d.Settings.Politics.TermDays = 180; d.Settings.Politics.FallMonths = 0; });
            w.Run(450);
            foreach (var n in w.Nations)
            {
                var held = w.Elections.Where(e => e.Nation == n).ToList();
                Assert.Equal(new[] { 60, 240, 420 }, held.Select(e => e.Day));
                Assert.Same(held.Last().Winner, n.Government);
                Assert.All(held, e => { Assert.Equal(e.Votes.Max(), e.Votes[w.Parties.ToList().IndexOf(e.Winner)]); Assert.InRange(e.VotesCast, 1, w.Population); });
            }
            Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void Hard_times_cost_the_government_support()
        {
            double Run(bool bad) => Enumerable.Range(1, 6).Average(seed =>
            {
                var w = TestWorlds.Build(d => { On(d); d.Settings.Politics.Reacts = false; if (bad) d.Events.Add(new EventDefinition { Day = 30, Type = "yield", Recipe = "grow-grain", Bp = 1500, Days = 400 }); }, (ulong)seed);
                w.Run(330); return w.TallyOf()["approval"];
            });
            double good = Run(false), hungry = Run(true);
            Assert.True(hungry < good - 3, hungry + " against " + good);
        }

        [Fact]
        public void Governments_act_give_their_reasons_and_can_be_told_not_to()
        {
            // a failed harvest, so there is something to react to
            void Bad(WorldDefinition d) { On(d); d.Events.Add(new EventDefinition { Day = 30, Type = "yield", Recipe = "grow-grain", Bp = 1500, Days = 400 }); }
            var w = TestWorlds.Build(Bad); w.Run(720);
            var acts = w.News.Where(n => n.Kind == "policy").ToList();
            Assert.NotEmpty(acts); Assert.All(acts, a => Assert.False(string.IsNullOrEmpty(a.Cause)));

            var led = TestWorlds.Build(d => { Bad(d); foreach (var n in d.Nations ?? new List<NationDefinition>()) d.Events.Add(new EventDefinition { Day = 1, Type = "govern", Nation = n.Id, Amount = 0 }); if (d.Nation != null) d.Events.Add(new EventDefinition { Day = 1, Type = "govern", Nation = d.Nation.Id ?? "nation", Amount = 0 }); });
            led.Run(720);
            Assert.DoesNotContain(led.News, n => n.Kind == "policy");
        }

        [Fact]
        public void A_despised_government_meets_strikes_and_falls_early()
        {
            var w = TestWorlds.Build(d =>
            {
                On(d); var p = d.Settings.Politics; p.Reacts = false; p.FirstElectionDay = 5000; p.ContentApprovalBp = 500; p.StrikeChanceBp = 10000;
            });
            w.Run(540);
            Assert.Contains(w.News, n => n.Kind == "strike");
            Assert.Contains(w.Elections, e => e.Early);
            Assert.Null(w.Ledger.Check());
        }

        [Fact]
        public void The_number_of_threads_does_not_change_politics()
        {
            string Hash(int threads) { var w = TestWorlds.Build(d => { On(d); d.Settings.Housing = new HousingSettingsDefinition(); d.Settings.Politics.FirstElectionDay = 90; }); w.Parallelism = threads; w.Run(150); return w.StateHash(); }
            Assert.Equal(Hash(1), Hash(8));
        }

        [Fact]
        public void Mistakes_in_the_file_are_reported()
        {
            List<string> Errors(Action<WorldDefinition> change) { var d = TestWorlds.TestvaleDef(); On(d); change(d); return WorldJson.Validate(d); }
            Assert.Empty(Errors(d => { }));
            Assert.NotEmpty(Errors(d => d.Settings.Politics.Parties = new List<PartyDefinition> { new PartyDefinition { Id = "a", Jobs = 11 } }));
            Assert.NotEmpty(Errors(d => d.Settings.Politics.Parties = new List<PartyDefinition> { new PartyDefinition { Id = "a" }, new PartyDefinition { Id = "a" } }));
            Assert.NotEmpty(Errors(d => d.Settings.Politics.TurnoutBp = 20000));
            var plain = TestWorlds.Build();
            Assert.Throws<WorldValidationException>(() => plain.Enact(Ev(0, "election")));
        }
    }
}
