using System.Collections.Generic;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>The war module: the draft, soldiers' pay, campaigns, occupation, war finance and peace, all within conserved money and goods.</summary>
    public class WarTests
    {
        /// <summary>Testvale split in two: Hub stays in Vale, Brook becomes the nation of Dale.</summary>
        static World TwoNations(System.Action<WorldDefinition> more = null, ulong? seed = null) => TestWorlds.Build(d =>
        {
            d.Nations.Add(new NationDefinition { Id = "dale", Name = "Dale", Treasury = 6000000, TaxShareBp = 2000, Reserve = 2000000, Bank = new BankDefinition { Name = "Dale Bank", Cash = 25000000, PolicyRateBp = 400 } });
            d.Towns.First(t => t.Id == "brook").Nation = "dale";
            more?.Invoke(d);
        }, seed);

        static void Conserved(World x)
        {
            Assert.Null(x.Ledger.Check());
            Assert.Null(x.GoodsLedger.Check());
        }

        [Fact]
        public void The_draft_takes_people_out_of_the_workforce_and_pays_their_families()
        {
            var w = TwoNations();
            var hub = w.TownById("hub");
            w.Run(10);
            int before = hub.Workforce;
            w.Mobilise("vale", 2000);
            w.Run(90, Conserved);
            var army = w.Nations.First(n => n.Id == "vale").Army;
            Assert.NotNull(army);
            Assert.True(army.Size > 0 && army.Size >= army.TargetSize * 8 / 10, "army " + army.Size + " of " + army.TargetSize);
            Assert.All(army.Soldiers, p => Assert.Null(p.Employer));
            Assert.True(hub.Workforce < before, "the workforce should shrink: " + before + " -> " + hub.Workforce);
            Assert.True(army.PaidTotal > 0 && army.SuppliesBought > 0, "soldiers are paid and the army buys its supplies");
            Assert.True(w.Ledger.FlowsToday.ContainsKey("soldier pay"));
        }

        [Fact]
        public void An_overwhelming_army_takes_an_undefended_town_and_the_books_still_balance()
        {
            var w = TwoNations(d => d.Settings.War.WarDraftBp = 0); // the defender does not call anyone up
            w.Mobilise("dale", 3000);
            w.Run(60, Conserved);
            w.DeclareWar("dale", "vale", "hub", "conquer");
            var hub = w.TownById("hub");
            for (int i = 0; i < 300 && hub.Nation.Id != "dale"; i++) { w.StepDay(); Conserved(w); }
            Assert.Equal("dale", hub.Nation.Id);
            Assert.Contains(w.News, n => n.Kind == "captured");
            Assert.Contains(w.News, n => n.Text.Contains("lays siege to Hub"));
            Assert.Contains(w.Routes, r => !r.Front); // the front moved: Hub and Brook are both Dale's now
        }

        [Fact]
        public void A_defended_town_costs_the_attacker_dearly()
        {
            var w = TwoNations();
            w.Mobilise("dale", 1500); w.Mobilise("vale", 1500);
            w.Run(90, Conserved);
            w.DeclareWar("dale", "vale", "hub", "siege");
            w.Run(200, Conserved);
            var dale = w.Nations.First(n => n.Id == "dale").Army; var vale = w.Nations.First(n => n.Id == "vale").Army;
            Assert.True(dale.Killed + dale.Wounded > 0 && vale.Killed + vale.Wounded > 0, "both sides take casualties");
            Assert.True(dale.Killed + dale.Wounded > vale.Killed + vale.Wounded, "attacking a defended town costs more than defending it");
        }

        [Fact]
        public void Printing_money_for_war_is_a_logged_issue()
        {
            var w = TwoNations(d => d.Nations.First(n => n.Id == "dale").Treasury = 0);
            w.ApplyEvent(new EventDefinition { Type = "warFinance", Nation = "dale", Goal = "print" });
            w.Mobilise("dale", 2000);
            w.DeclareWar("dale", "vale");
            w.Run(60, Conserved);
            var dale = w.Nations.First(n => n.Id == "dale");
            Assert.True(dale.MoneyPrinted > 0);
            Assert.Contains(w.Ledger.IssueLog, l => l.StartsWith("war finance: new money"));
        }

        [Fact]
        public void War_bonds_turn_savings_into_a_claim_on_the_nation()
        {
            var w = TwoNations();
            w.Mobilise("vale", 1500);
            w.ApplyEvent(new EventDefinition { Type = "warBonds", Nation = "vale", Amount = 5000000, Days = 120 });
            w.DeclareWar("dale", "vale");
            w.Run(120, Conserved);
            var vale = w.Nations.First(n => n.Id == "vale");
            long held = w.Towns.SelectMany(t => t.Families).Sum(f => f.Bonds);
            Assert.True(vale.BondsOutstanding > 0);
            Assert.Equal(vale.BondsOutstanding, held);
        }

        [Fact]
        public void Peace_reopens_the_border_and_sends_the_soldiers_home()
        {
            var w = TwoNations();
            w.Mobilise("dale", 2000);
            w.DeclareWar("dale", "vale");
            w.Run(30, Conserved);
            Assert.All(w.Routes, r => Assert.True(r.Front));
            w.MakePeace("dale", "vale", reparations: 1000000, days: 100);
            Assert.All(w.Routes, r => Assert.False(r.Front));
            w.Run(150, Conserved);
            var dale = w.Nations.First(n => n.Id == "dale");
            Assert.True(dale.Army.Size <= dale.Army.TargetSize + 2, "demobilised: " + dale.Army.Size + " left, peacetime target " + dale.Army.TargetSize);
            Assert.True(dale.ReparationsPaid > 0);
        }

        [Fact]
        public void The_war_module_can_be_switched_off_and_is_inert_until_used()
        {
            var off = TwoNations(d => d.Settings.War.Enabled = false);
            Assert.Throws<WorldValidationException>(() => off.Mobilise("vale", 1000));
            var quiet = TwoNations();
            quiet.Run(30);
            Assert.Empty(quiet.Armies);
            Assert.Empty(quiet.Wars);
        }

        [Fact]
        public void War_runs_repeat_exactly()
        {
            string Run()
            {
                var w = TwoNations(seed: 7);
                w.Mobilise("dale", 2500); w.Run(40);
                w.DeclareWar("dale", "vale", "hub", "raid"); w.Run(120);
                return w.StateHash();
            }
            Assert.Equal(Run(), Run());
        }

        [Fact]
        public void War_events_are_validated()
        {
            var d = TestWorlds.TestvaleDef();
            var errs = WorldJson.ValidateEvent(new EventDefinition { Type = "war", From = "vale", To = "vale", Goal = "plunder" }, d, "e");
            Assert.Contains(errs, e => e.Contains("different nations"));
            Assert.Contains(errs, e => e.Contains("raid, siege or conquer"));
            Assert.Contains(WorldJson.ValidateEvent(new EventDefinition { Type = "warFinance", Nation = "vale", Goal = "loot" }, d, "e"), e => e.Contains("tax, bonds or print"));
        }
    }
}
