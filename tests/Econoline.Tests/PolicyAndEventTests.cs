using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Central bank, public borrowing, taxes and world events.</summary>
    public class PolicyAndEventTests
    {
        [Fact]
        public void The_central_bank_raises_its_rate_when_prices_run_ahead_and_holds_it_when_told_to()
        {
            // Testvale starts with savings above what families want to hold: they spend, and prices climb
            var auto = TestWorlds.Build(); auto.Run(150);
            Assert.True(auto.TownById("hub").InflationBp > 500, "expected the opening spending boom to raise prices");
            Assert.True(auto.Banks.First().PolicyRateBp > 400, $"rate {auto.Banks.First().PolicyRateBp}");

            var manual = TestWorlds.Build(d => d.Settings.AutomaticRate = false); manual.Run(150);
            Assert.Equal(400, manual.Banks.First().PolicyRateBp);
        }

        static World Slump(bool borrowing) => TestWorlds.Build(d =>
        {
            d.ScaleLabour(150, 200);
            foreach (var t in d.Towns) t.Treasury = 0;
            d.Nations[0].Treasury = 0; d.Nations[0].Reserve = 0;
            d.Settings.PublicBorrowing = borrowing;
        });

        [Fact]
        public void Towns_in_a_slump_borrow_to_keep_paying_and_can_be_made_not_to()
        {
            var w = Slump(true); w.Run(120);
            Assert.True(w.Nations[0].PublicDebt > 0);
            Assert.Equal(w.Nations[0].PublicDebt, w.Banks.First().BondsHeld);
            Assert.Contains(w.Ledger.Accounts, a => a.Kind == AccountKind.Treasury && a.Balance > 0);

            var tight = Slump(false); tight.Run(120);
            Assert.Equal(0, tight.Nations[0].PublicDebt);
        }

        [Fact]
        public void Random_events_happen_when_on_and_never_when_off()
        {
            World Make(bool on) => TestWorlds.Build(d =>
            {
                d.Settings.RandomEvents.Enabled = on;
                d.Settings.RandomEvents.DroughtPerYearBp = 10000; d.Settings.RandomEvents.FirePerYearBp = 10000;
            });
            var on = Make(true); on.Run(360);
            var off = Make(false); off.Run(360);
            Assert.Contains(on.News, n => n.Kind == "random");
            Assert.DoesNotContain(off.News, n => n.Kind == "random");
        }

        [Fact]
        public void A_scheduled_drought_cuts_the_harvest()
        {
            long Grain(World w) => w.GoodsLedger.ProducedTotal(w.GoodById("grain").Index);
            var calm = TestWorlds.Build(); calm.Run(60);
            var dry = TestWorlds.Build(d => d.Events.Add(new EventDefinition { Day = 1, Type = "yield", Recipe = "grow-grain", Bp = 3000, Days = 90 })); dry.Run(60);
            Assert.True(Grain(dry) * 10 < Grain(calm) * 6, $"grain {Grain(dry)} in the drought vs {Grain(calm)}");
        }

        [Fact]
        public void A_tax_rise_brings_in_more_revenue_at_first()
        {
            long Tax(World w) { long s = 0; w.Run(30, x => s += x.Towns.Sum(t => t.TaxToday)); return s; }
            long low = Tax(TestWorlds.Build());
            long high = Tax(TestWorlds.Build(d => d.Events.Add(new EventDefinition { Day = 1, Type = "tax", IncomeTaxBp = 3500 })));
            Assert.True(high > low);
        }
    }
}
