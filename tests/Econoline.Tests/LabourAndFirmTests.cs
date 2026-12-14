using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Jobs, pay and businesses: wages follow labour scarcity, firms adjust slowly, people start firms and work for themselves.</summary>
    public class LabourAndFirmTests
    {
        [Fact]
        public void Pay_is_higher_where_hands_are_scarce()
        {
            // unemployment in a 1,500-person town jumps about from day to day: compare the averages over the run
            long tightU = 0, slackU = 0;
            var tight = TestWorlds.Build(d => d.ScaleLabour(100, 75)); tight.Run(180, x => { if (x.Day >= 30) tightU += x.TownById("hub").UnemploymentBp; });
            var slack = TestWorlds.Build(d => d.ScaleLabour(150, 150)); slack.Run(180, x => { if (x.Day >= 30) slackU += x.TownById("hub").UnemploymentBp; });
            Assert.True(tight.TownById("hub").Wage > slack.TownById("hub").Wage,
                $"tight {tight.TownById("hub").Wage} vs slack {slack.TownById("hub").Wage}");
            Assert.True(slackU > tightU, $"average unemployment: slack {slackU / 150} vs tight {tightU / 150}");
        }

        [Fact]
        public void Long_unemployed_people_start_working_for_themselves()
        {
            var on = TestWorlds.Build(d => d.ScaleLabour(150, 200)); on.Run(240);
            Assert.True(on.Towns.Sum(t => t.SelfEmployedStarts) > 0);
            Assert.Contains(on.News, n => n.Text.Contains("own account"));

            var off = TestWorlds.Build(d => { d.ScaleLabour(150, 200); d.Settings.SelfEmploymentPerMonthBp = 0; }); off.Run(240);
            Assert.Equal(0, off.Towns.Sum(t => t.SelfEmployedStarts));
        }

        [Fact]
        public void A_healthy_firm_that_loses_its_customers_sheds_staff_gradually()
        {
            // nobody wants services any more: the service firms have cash, so they let people go over weeks, not at once
            var w = TestWorlds.Build(d => d.Wants.Clear());
            int Staff() => w.TownById("hub").Firms.Where(f => f.Recipe?.Id == "serve").Sum(f => f.Workers.Count);
            int start = Staff();
            w.Run(10);
            Assert.True(Staff() * 10 >= start * 6, $"{Staff()} of {start} still employed after 10 days");
            w.Run(170);
            Assert.True(Staff() * 2 < start, $"{Staff()} of {start} still employed after 180 days");
        }

        [Fact]
        public void Founders_start_the_business_a_town_visibly_lacks()
        {
            // no bakery anywhere and nothing else to eat: someone opens one
            var w = TestWorlds.Build(d =>
            {
                foreach (var t in d.Towns) t.Firms.RemoveAll(f => f.Recipe == "bake");
                d.NoOpeningStock("food"); d.Needs[0].Substitutes.Clear(); d.Settings.Subsistence = null;
            });
            w.Run(180);
            Assert.Contains(w.Towns.SelectMany(t => t.Firms), f => f.Recipe?.Id == "bake" && f.FoundedDay > 0);
        }

        [Fact]
        public void Without_firm_dynamics_no_firm_opens_or_closes()
        {
            var w = TestWorlds.Build(d => d.Settings.FirmDynamics = false);
            w.Run(240);
            Assert.Equal(0, w.Towns.Sum(t => t.FirmsOpened));
            Assert.Equal(0, w.CarriersOpened);
        }
    }
}
