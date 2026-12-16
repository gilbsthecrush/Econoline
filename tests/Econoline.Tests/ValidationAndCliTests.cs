using System;
using System.IO;
using System.Linq;
using Econoline;
using Xunit;

namespace Econoline.Tests
{
    public class ValidationTests
    {
        static string SampleJson => File.ReadAllText(TestWorlds.RiverlandPath);

        [Fact]
        public void Sample_world_is_valid()
        {
            Assert.Empty(WorldJson.Validate(WorldJson.Parse(SampleJson)));
        }

        [Fact]
        public void Syntax_errors_report_a_line_number()
        {
            var ex = Assert.Throws<WorldValidationException>(() => World.FromJson("{\n  \"name\": \"x\",\n  \"goods\": [ { \"id\": \"a\" \n"));
            Assert.Contains("line", ex.Errors[0]);
        }

        [Fact]
        public void Unknown_references_are_all_reported()
        {
            var def = WorldJson.Parse(SampleJson);
            def.Recipes[0].Outputs["unobtainium"] = 1;
            def.Towns[0].Firms[0].Recipe = "nope";
            def.Towns[0].Firms[1].Owner = "aliens";
            def.Routes[0].To = "atlantis";
            def.Traders[0].Owner = "fairfield";
            var errors = WorldJson.Validate(def);
            Assert.Contains(errors, e => e.Contains("unobtainium"));
            Assert.Contains(errors, e => e.Contains("unknown recipe 'nope'"));
            Assert.Contains(errors, e => e.Contains("'aliens'"));
            Assert.Contains(errors, e => e.Contains("atlantis"));
            Assert.Contains(errors, e => e.Contains("traders[0]"));
            Assert.Equal(5, errors.Count);
        }

        [Fact]
        public void Bad_numbers_are_rejected()
        {
            var def = WorldJson.Parse(SampleJson);
            def.Goods[0].BasePrice = 0;
            def.Towns[0].Households[0].Workforce = def.Towns[0].Households[0].Population + 1;
            def.Towns[0].Wage = -5;
            def.Towns[1].Market.Cash = -1;
            var ex = Assert.Throws<WorldValidationException>(() => World.FromDefinition(def));
            Assert.Contains(ex.Errors, e => e.Contains("basePrice"));
            Assert.Contains(ex.Errors, e => e.Contains("workforce"));
            Assert.Contains(ex.Errors, e => e.Contains("wage must be positive"));
            Assert.Contains(ex.Errors, e => e.Contains("market.cash"));
        }

        [Fact]
        public void Duplicate_ids_are_rejected()
        {
            var def = WorldJson.Parse(SampleJson);
            def.Goods.Add(new GoodDefinition { Id = "grain", BasePrice = 1 });
            def.Towns[1].Firms[0].Id = def.Towns[0].Firms[0].Id;
            var errors = WorldJson.Validate(def);
            Assert.Contains(errors, e => e.Contains("duplicate good id 'grain'"));
            Assert.Contains(errors, e => e.Contains("duplicate firm id"));
        }

        [Fact]
        public void Bad_events_are_rejected()
        {
            var def = WorldJson.Parse(SampleJson);
            def.Events.Add(new EventDefinition { Day = 5, Type = "earthquake" });
            def.Events.Add(new EventDefinition { Day = 5, Type = "yield", Recipe = "missing" });
            def.Events.Add(new EventDefinition { Day = 5, Type = "closeRoute", From = "fairfield", To = "nowhere" });
            var errors = WorldJson.Validate(def);
            Assert.Contains(errors, e => e.Contains("type must be one of"));
            Assert.Contains(errors, e => e.Contains("unknown recipe 'missing'"));
            Assert.Contains(errors, e => e.Contains("no route"));
        }

        [Fact]
        public void Round_trip_serialisation_keeps_the_world_identical()
        {
            var def = WorldJson.Parse(SampleJson);
            var again = WorldJson.Parse(WorldJson.Serialize(def));
            var a = World.FromDefinition(def); var b = World.FromDefinition(again);
            a.Run(30); b.Run(30);
            Assert.Equal(a.StateHash(), b.StateHash());
        }
    }

    public class CliTests
    {
        static string Sample => TestWorlds.RiverlandPath;
        static string TempDir() { var d = Path.Combine(Path.GetTempPath(), "econoline-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

        [Fact]
        public void Run_writes_csvs_and_report()
        {
            var dir = TempDir();
            var o = new StringWriter(); var e = new StringWriter();
            int code = Cli.Program.Run(new[] { "run", TestWorlds.RiverlandPath, "--days", "40", "--out", dir }, o, e);
            Assert.True(code == 0, e.ToString());
            foreach (var f in new[] { "prices.csv", "stock.csv", "employment.csv", "wages.csv", "households.csv", "treasury.csv", "firms.csv", "trades.csv", "traders.csv", "conservation.csv", "report.html" })
                Assert.True(File.Exists(Path.Combine(dir, f)), f + " missing");
            var prices = File.ReadAllLines(Path.Combine(dir, "prices.csv"));
            Assert.Equal("day,town,good,retail,wholesale,bid", prices[0]);
            Assert.Equal(1 + 40 * 4 * World.Load(TestWorlds.RiverlandPath).Goods.Count, prices.Length);
            Assert.All(File.ReadAllLines(Path.Combine(dir, "conservation.csv")).Skip(1), l => Assert.Contains(",true,true,", l));
            var html = File.ReadAllText(Path.Combine(dir, "report.html"));
            Assert.StartsWith("<!DOCTYPE html>", html);
            Assert.DoesNotContain("http://", html.Replace("http://www.w3.org/2000/svg", ""));
            Assert.DoesNotContain("https://", html);
            Assert.Contains("Millbrook", html);
            Assert.Contains("money conserved: yes", o.ToString());
        }

        [Fact]
        public void Validate_reports_problems_with_exit_code_2()
        {
            var dir = TempDir(); var bad = Path.Combine(dir, "bad.json");
            File.WriteAllText(bad, "{ \"goods\": [ { \"id\": \"a\", \"basePrice\": 0 } ], \"towns\": [] }");
            var e = new StringWriter();
            Assert.Equal(2, Cli.Program.Run(new[] { "validate", bad }, new StringWriter(), e));
            Assert.Contains("basePrice", e.ToString());
            Assert.Contains("at least one town", e.ToString());
            Assert.Equal(0, Cli.Program.Run(new[] { "validate", Sample }, new StringWriter(), new StringWriter()));
        }

        [Fact]
        public void New_writes_a_valid_sample_and_refuses_to_overwrite()
        {
            var dir = Path.Combine(TempDir(), "mine");
            Assert.Equal(0, Cli.Program.Run(new[] { "new", dir }, new StringWriter(), new StringWriter()));
            Assert.Empty(WorldJson.Validate(WorldJson.Load(Path.Combine(dir, "world.json"))));
            Assert.Equal(1, Cli.Program.Run(new[] { "new", dir }, new StringWriter(), new StringWriter()));
        }

        [Fact]
        public void Unknown_command_fails()
        {
            Assert.Equal(1, Cli.Program.Run(new[] { "fly" }, new StringWriter(), new StringWriter()));
        }
    }

    public class StudioTests
    {
        [Fact]
        public void Studio_serves_the_page_and_runs_worlds()
        {
            Cli.Studio studio = null;
            for (int attempt = 0; studio == null; attempt++)
            {
                var s = new Cli.Studio(TestWorlds.RiverlandPath, 5300 + new Random().Next(600));
                try { s.Start(); studio = s; }
                catch (System.Net.HttpListenerException) when (attempt < 10) { s.Dispose(); }
            }
            using (studio)
            using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(120) })
            {
                string page = http.GetStringAsync(studio.Url).GetAwaiter().GetResult();
                Assert.Contains("Econoline Studio", page);
                Assert.DoesNotContain("https://", page);
                string world = http.GetStringAsync(studio.Url + "api/world").GetAwaiter().GetResult();
                var body = "{\"world\":" + world + ",\"days\":20}";
                var res = http.PostAsync(studio.Url + "api/run", new System.Net.Http.StringContent(body, System.Text.Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
                string json = res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                Assert.True(res.IsSuccessStatusCode, json);
                Assert.Contains("Millbrook", json);
                var bad = http.PostAsync(studio.Url + "api/run", new System.Net.Http.StringContent("{\"world\":{\"towns\":[]},\"days\":5}", System.Text.Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
                Assert.Equal(400, (int)bad.StatusCode);
                var elsewhere = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, studio.Url + "api/live/start") { Content = new System.Net.Http.StringContent("{}") };
                elsewhere.Headers.Add("Origin", "http://example.com");
                Assert.Equal(403, (int)http.SendAsync(elsewhere).GetAwaiter().GetResult().StatusCode);
            }
        }
    }
}
