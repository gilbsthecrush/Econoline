using System;
using System.Linq;
using System.Threading.Tasks;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>What keeps an economy going over years: shortages that producers hear about, grain kept for the lean season, stock that outlives the firm, customers spread over sellers.</summary>
    public class LongRunTests
    {
        static long Average(Func<ulong, long> run)
        {
            var r = new long[4]; Parallel.For(0, r.Length, i => r[i] = run((ulong)(i + 1)));
            return r.Sum() / r.Length;
        }

        [Fact]
        public void Growers_store_the_harvest_for_the_lean_season()
        {
            // farms' grain at the end of the harvest (day 330 of year 2), with and without a season
            long Stock(int seasonality) => Average(seed =>
            {
                var w = TestWorlds.Build(d => { var r = d.Recipes.First(x => x.Id == "grow-grain"); r.SeasonalityBp = seasonality; r.PeakDay = 240; }, seed);
                w.Run(690); var g = w.GoodById("grain");
                return w.Towns.SelectMany(t => t.Firms).Where(f => f.Recipe?.Id == "grow-grain").Sum(f => f.Stock[g.Index]);
            });
            long seasonal = Stock(4000), level = Stock(0);
            Assert.True(seasonal > level * 3 / 2, $"seasonal farms hold {seasonal}, level ones {level}");
        }

        [Fact]
        public void A_closed_firm_s_stock_goes_to_the_businesses_that_can_use_it()
        {
            // the shops are broke and nobody buys services: the woodlots lose their buyers and close, and the bakeries take the fuel.
            // One closing proves little (a broke town has no bidder), so many seeds run at once: without the auction about 96% of closings lose everything, with it about 29%.
            int closings = 0, wasted = 0;
            System.Threading.Tasks.Parallel.For(1, 49, seed =>
            {
                var w = TestWorlds.Build(d =>
                {
                    d.Needs.RemoveAll(n => n.Good == "fuel");
                    foreach (var t in d.Towns) t.Market.Cash = 1;
                }, (ulong)seed);
                w.Parallelism = 1;
                int fuel = w.GoodById("fuel").Index;
                var lots = w.Towns.SelectMany(t => t.Firms).Where(f => f.Recipe?.Id == "cut-wood").ToList();
                for (int d = 0; d < 720; d++)
                {
                    var stocked = lots.Where(f => f.Open && f.Stock[fuel] > 50).ToList();
                    var had = stocked.ToDictionary(f => f, f => f.Stock[fuel]);
                    w.StepDay();
                    long left = stocked.Where(f => !f.Open).Sum(f => had[f]); if (left == 0) continue;
                    System.Threading.Interlocked.Increment(ref closings);
                    if (w.ConsumedToday(w.GoodById("fuel")) >= left) System.Threading.Interlocked.Increment(ref wasted); // thrown away, or burnt by the bakeries that day
                }
            });
            Assert.True(closings >= 10, $"only {closings} woodlots closed with stock in hand");
            Assert.True(wasted * 2 < closings, $"{wasted} of {closings} closings lost all their stock");
        }

        [Fact]
        public void One_person_cannot_start_what_takes_months_to_build()
        {
            // no woodlot anywhere, so there is no shut one to take over: it needs a crew, a loan and 200 days
            var w = TestWorlds.Build(d =>
            {
                d.ScaleLabour(150, 200); d.Recipes.First(r => r.Id == "cut-wood").BuildDays = 200;
                d.Ban("cut-wood"); foreach (var t in d.Towns) t.CanBuild?.Add("cut-wood");
                d.NoOpeningStock("fuel");
            });
            w.Run(200);
            Assert.True(w.Towns.Sum(t => t.SelfEmployedStarts) > 0);
            Assert.DoesNotContain(w.News, n => n.Text.Contains("(cut-wood, own account)"));
        }

        [Fact]
        public void Customers_who_care_about_more_than_price_spread_over_more_sellers()
        {
            // the biggest service firm's share of service workers, averaged over a year
            long Share(int preference) => Average(seed =>
            {
                var w = TestWorlds.Build(d => d.Settings.SellerPreferenceBp = preference, seed); long sum = 0; int n = 0;
                w.Run(720, x =>
                {
                    if (x.Day <= 360) return;
                    var s = x.Towns.SelectMany(t => t.Firms).Where(f => f.Recipe?.Id == "serve").Select(f => (long)f.Workers.Count).ToList();
                    if (s.Sum() > 0) { sum += 10000 * s.Max() / s.Sum(); n++; }
                });
                return sum / Math.Max(1, n);
            });
            long price = Share(0), taste = Share(5000);
            Assert.True(taste < price, $"largest firm: {taste} bp with preferences, {price} bp on price alone");
        }
    }
}
