using System;
using System.Linq;
using System.Reflection;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>The optional parts switched on together, and the small behaviours that keep them in step.</summary>
    public class TogetherTests
    {
        static WorldDefinition Everything()
        {
            var d = TestWorlds.TestvaleDef(); var s = d.Settings;
            s.Housing = new HousingSettingsDefinition(); s.Politics = new PoliticsSettingsDefinition(); s.Currencies = new CurrencySettingsDefinition();
            s.Knowledge = new KnowledgeSettingsDefinition(); s.Partners = new PartnerSettingsDefinition(); s.RandomEvents.Enabled = true;
            return d;
        }

        [Fact]
        public void Every_part_together_balances_its_books_and_repeats_exactly()
        {
            string Run(int threads)
            {
                var w = World.FromDefinition(Everything(), 9); w.Parallelism = threads;
                w.Run(540, x => { Assert.Null(x.Ledger.Check()); Assert.Null(x.GoodsLedger.Check()); });
                return w.StateHash();
            }
            Assert.Equal(Run(1), Run(4));
        }

        [Fact]
        public void Ranges_cover_the_parts_that_are_switched_on_and_only_those()
        {
            var on = Ensemble.Run(Everything(), 40, 3); var off = Ensemble.Run(TestWorlds.Plain(TestWorlds.TestvaleDef()), 40, 3);
            foreach (var m in new[] { "rent", "approval", "knowHow", "businessOwners" })
            {
                Assert.Equal(40, on.Areas[0].Ranges[m].Middle.Length);
                Assert.DoesNotContain(m, off.Areas[0].Ranges.Keys);
            }
        }

        [Fact]
        public void A_government_lifts_its_own_price_cap_when_the_shelves_empty()
        {
            var d = TestWorlds.TestvaleDef(); d.Settings.Politics = new PoliticsSettingsDefinition();
            var w = World.FromDefinition(d, 2); w.Run(60);
            var food = w.GoodById("food"); var nation = w.Nations[0];
            w.ApplyEvent(new EventDefinition { Type = "priceCap", Nation = nation.Id, Good = "food", Amount = food.BasePrice / 4 }); // far below what it costs to make
            typeof(Nation).GetField("capped", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(nation, food.Index); // the government's own cap, not one a scenario imposes
            for (int i = 0; i < 360 && !w.News.Any(n => n.Cause != null && n.Cause.Contains("cannot be had")); i++) w.StepDay();
            Assert.Contains(w.News, n => n.Cause != null && n.Cause.Contains("cannot be had"));
        }

        [Fact]
        public void Someone_who_takes_on_staff_pays_them_a_real_wage()
        {
            var w = TestWorlds.Riverland(4); int solo = 0;
            w.Run(540, x =>
            {
                if (x.Day % 30 != 0) return;
                foreach (var t in x.Towns) foreach (var f in t.Firms)
                {
                    if (f.OwnAccount) { solo++; Assert.True(f.Workers.Count <= 1, f.Name + " is one person's work"); }
                    else if (f.Workers.Count > 1) Assert.True(f.WageOffer > t.Wage / 3, f.Name + " pays " + f.WageOffer + " in a town that pays " + t.Wage);
                }
            });
            Assert.True(solo > 0, "some people should work for themselves");
        }

        [Fact]
        public void Governments_keep_the_services_they_promise_for_years()
        {
            // tax cuts used to go on until the towns were empty and the schools had no teachers
            var d = TestWorlds.PlainRiverland(); d.Settings.Politics = new PoliticsSettingsDefinition(); d.Settings.RandomEvents.Enabled = false;
            var w = World.FromDefinition(d, 1); w.Run(30);
            int start = w.Towns.Sum(t => t.Public.Workers.Count); w.Run(1410);
            int now = w.Towns.Sum(t => t.Public.Workers.Count);
            Assert.True(now * 2 > start, "public staff went from " + start + " to " + now);
        }

        [Fact]
        public void Good_and_bad_seasons_come_and_go_within_bounds()
        {
            var w = TestWorlds.Build(); double squares = 0; int n = 0, far = 0;
            w.Run(1440, x => { foreach (var t in x.Towns) { squares += (double)t.WeatherBp * t.WeatherBp; n++; far = Math.Max(far, Math.Abs(t.WeatherBp)); } });
            double spread = Math.Sqrt(squares / n);
            Assert.InRange(spread, 1000, 7000); // the weather has to matter: at 100 a crop would never vary by even 1%
            Assert.True(far <= 10000);
        }
    }
}
