using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    /// <summary>Towns worked on side by side, and many seeds at once.</summary>
    public class ParallelTests
    {
        [Theory]
        [InlineData("riverland", null)]
        [InlineData("oil-shock-1973", "1-embargo-1973.json")]
        [InlineData("border-war", "7-war-of-attrition.json")]
        public void The_number_of_threads_does_not_change_the_result(string sample, string scenario)
        {
            string Hash(int threads)
            {
                string dir = Path.Combine(Root(), "samples", sample);
                var d = WorldJson.Load(Path.Combine(dir, "world.json"));
                if (scenario != null) WorldJson.ApplyScenario(d, Path.Combine(dir, "scenarios", scenario), 10);
                var w = World.FromDefinition(d, 5); w.Parallelism = threads;
                w.Run(60); // past two month ends, when books are tidied
                return w.StateHash();
            }
            string one = Hash(1);
            Assert.Equal(one, Hash(3));
            Assert.Equal(one, Hash(16));
        }

        [Fact]
        public void Books_stay_balanced_when_empty_accounts_are_cleared_away()
        {
            var w = TestWorlds.Build();
            int most = 0;
            w.Run(720, x => { Assert.Null(x.Ledger.Check()); Assert.Null(x.GoodsLedger.Check()); most = Math.Max(most, x.Ledger.Accounts.Count); });
            Assert.Equal(w.Ledger.TotalIssued, w.Ledger.TotalMoney());
            // every family and open firm still has its account on the books
            var books = w.Ledger.Accounts.ToHashSet();
            foreach (var t in w.Towns) { Assert.All(t.Families, f => Assert.Contains(f.Wallet, books)); Assert.All(t.Firms, f => Assert.Contains(f.Cash, books)); }
        }

        [Fact]
        public void Many_seeds_give_ordered_ranges_and_the_first_run_matches_a_run_on_its_own()
        {
            var def = TestWorlds.Build().Definition;
            var e = Ensemble.Run(def, 60, 7, 3);
            var alone = World.FromDefinition(def, 3); alone.Run(60);
            Assert.Equal(alone.StateHash(), e.First.StateHash());
            Assert.Equal(60, e.First.History.Count);
            Assert.Equal(1 + alone.Nations.Count, e.Areas.Count);
            foreach (var r in e.Areas.SelectMany(a => Report.Measures.Select(m => a.Ranges[m])))
            {
                Assert.Equal(60, r.Middle.Length); Assert.Equal(7, r.Final.Length);
                for (int i = 0; i < 60; i++) { Assert.True(r.Low[i] <= r.Middle[i]); Assert.True(r.Middle[i] <= r.High[i]); }
                Assert.Equal(r.Final.OrderBy(x => x).ElementAt(3), r.Middle[59]);
            }
            Assert.True(e.Areas[0].Ranges["unemployment"].Final.Distinct().Count() > 1, "different seeds should differ");
            // the same again, whichever run finishes first
            var again = Ensemble.Run(def, 60, 7, 3);
            Assert.Equal(e.Areas[0].Ranges["cpi"].High, again.Areas[0].Ranges["cpi"].High);
        }

        [Fact]
        public void Quantiles_interpolate()
        {
            var v = new double[] { 0, 10, 20, 30, 40 };
            Assert.Equal(20, Ensemble.Quantile(v, 0.5)); Assert.Equal(4, Ensemble.Quantile(v, 0.1)); Assert.Equal(40, Ensemble.Quantile(v, 1));
            Assert.Throws<ArgumentException>(() => Ensemble.Run(TestWorlds.Build().Definition, 10, 1));
        }

        [Fact]
        public void The_run_command_repeats_with_many_seeds_and_writes_the_ranges()
        {
            string dir = Path.Combine(Path.GetTempPath(), "econoline-runs-" + Guid.NewGuid().ToString("N"));
            try
            {
                var o = new StringWriter(); var err = new StringWriter();
                string world = Path.Combine(Root(), "tests", "Econoline.Tests", "worlds", "three-towns.json");
                Assert.Equal(0, Cli.Program.Run(new[] { "run", world, "--days", "30", "--runs", "3", "--out", dir }, o, err));
                Assert.Contains("3 times", o.ToString());
                Assert.True(File.ReadLines(Path.Combine(dir, "ranges.csv")).Count() > 30);
                string html = File.ReadAllText(Path.Combine(dir, "report.html")); int a = html.IndexOf("application/json\">") + 18;
                using var json = JsonDocument.Parse(html.Substring(a, html.IndexOf("</script>", a) - a));
                Assert.Equal(3, json.RootElement.GetProperty("ranges").GetProperty("runs").GetInt32());
                Assert.Equal(1, Cli.Program.Run(new[] { "run", world, "--runs", "0" }, o, err));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        internal static string Root()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Econoline.sln"))) d = d.Parent;
            return d?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        }
    }
}
