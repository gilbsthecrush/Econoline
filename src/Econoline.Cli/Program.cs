using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Econoline;

namespace Econoline.Cli
{
    public static class Program
    {
        const string Usage = @"Econoline 0.5 - an agent-based economy simulator

Usage:
  econoline studio [world.json] [--port N]   open the Studio in your browser: sliders for every lever,
                                             scenarios you can add on any day, live charts
  econoline run <world.json> [--days N] [--seed S] [--runs N] [--out DIR] [--scenario FILE [--scenario-start DAY]]
                                             simulate and write CSVs + report.html; --runs repeats it with N seeds
                                             at once and charts the likely range
  econoline validate <world.json>            check a world file and list every problem
  econoline new <dir> [--sample NAME]        write a sample world with its scenarios: oil-shock-1973, five-nations,
                                             riverland, border-war (war, v0.5); two-nations, three-towns

Defaults: --days 365, --seed from the world file, --runs 1, --out ./out, --port 5170.
--scenario may be given several times; --scenario-start moves the scenario so its first event lands on DAY.";

        public static int Main(string[] args)
        {
            try { return Run(args, Console.Out, Console.Error); }
            catch (WorldValidationException e) { Console.Error.WriteLine(e.Message); return 2; }
            catch (ConservationException e) { Console.Error.WriteLine("Conservation violated: " + e.Message); return 3; }
        }

        /// <summary>Entry point used by tests; returns the process exit code.</summary>
        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            if (args.Length == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "help") { output.WriteLine(Usage); return args.Length == 0 ? 1 : 0; }
            switch (args[0])
            {
                case "run": return RunCommand(args, output, error);
                case "validate": return ValidateCommand(args, output, error);
                case "new": return NewCommand(args, output, error);
                case "studio": return Studio.Command(args, output, error);
                case "--version": output.WriteLine("econoline 0.5.0"); return 0;
                default: error.WriteLine("Unknown command '" + args[0] + "'.\n\n" + Usage); return 1;
            }
        }

        static string Opt(string[] args, string name, string fallback)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        static int RunCommand(string[] args, TextWriter o, TextWriter e)
        {
            if (args.Length < 2 || args[1].StartsWith("--")) { e.WriteLine("run: missing <world.json>.\n\n" + Usage); return 1; }
            if (!int.TryParse(Opt(args, "--days", "365"), out int days) || days <= 0) { e.WriteLine("--days must be a positive whole number."); return 1; }
            string seedText = Opt(args, "--seed", null); ulong? seed = null;
            if (seedText != null) { if (!ulong.TryParse(seedText, out var s)) { e.WriteLine("--seed must be a whole number."); return 1; } seed = s; }
            if (!int.TryParse(Opt(args, "--runs", "1"), out int runs) || runs < 1 || runs > 1000) { e.WriteLine("--runs must be a whole number from 1 to 1000."); return 1; }
            string outDir = Opt(args, "--out", "out");

            var sw = Stopwatch.StartNew();
            var def = WorldJson.Load(args[1]);
            string startText = Opt(args, "--scenario-start", null); int? start = null;
            if (startText != null) { if (!int.TryParse(startText, out var sd) || sd < 1) { e.WriteLine("--scenario-start must be a day number of 1 or more."); return 1; } start = sd; }
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--scenario") WorldJson.ApplyScenario(def, args[i + 1], start);
            foreach (var w in WorldJson.Warnings(def)) e.WriteLine("warning: " + w);
            World world; Ensemble many = null;
            if (runs > 1) { many = Ensemble.Run(def, days, runs, seed); world = many.First; }
            else { world = World.FromDefinition(def, seed); world.KeepHistory = true; world.Run(days); }
            Report.WriteAll(world, outDir, many);
            var last = world.History[world.History.Count - 1];
            double major = world.Definition.Currency.MinorPerMajor;
            o.WriteLine("Simulated " + days + " days of '" + world.Name + "'" + (many == null ? "" : " " + runs + " times") + " in " + sw.ElapsedMilliseconds + " ms.");
            if (many != null)
            {
                o.WriteLine("  final day across seeds " + many.FirstSeed + " to " + (many.FirstSeed + (ulong)runs - 1) + ": median (8 in 10 runs fall between)");
                foreach (var a in many.Areas)
                {
                    string R(string m, string unit) { var q = a.Ranges[m]; return q.Middle[days - 1].ToString("0.0") + unit + " (" + q.Low[days - 1].ToString("0.0") + "-" + q.High[days - 1].ToString("0.0") + ")"; }
                    o.WriteLine("    " + a.Name.PadRight(14) + " unemployment " + R("unemployment", "%") + "   prices " + R("cpi", "") + "   unmet needs " + R("unmet", "%") + "   firms " + R("firms", ""));
                }
                o.WriteLine("  the rest of this summary, the state hash and the detailed report are the run with seed " + many.FirstSeed + ":");
            }
            o.WriteLine("  money conserved: " + (world.History.All(d => d.MoneyConserved) ? "yes" : "NO") + "   goods conserved: " + (world.History.All(d => d.GoodsConserved) ? "yes" : "NO"));
            o.WriteLine("  total money: " + (last.TotalMoney / major).ToString("N2") + "   trader trips: " + world.TradeLog.Count(x => x.Action == "buy"));
            o.WriteLine("  population: " + last.Population.ToString("N0") + " in " + last.Families.ToString("N0") + " families   firms: " + last.Firms + "   wealth Gini: " + (last.GiniBp / 10000.0).ToString("0.00"));
            foreach (var t in last.Towns)
                o.WriteLine("  " + t.Name.PadRight(14) + " unemployment " + (t.UnemploymentBp / 100.0).ToString("0.0").PadLeft(5) + "%   inflation " + (t.InflationBp / 100.0).ToString("0.0").PadLeft(6) + "%   wage " + (t.Wage / major).ToString("0.00") + "/h   unmet needs " + (t.NeedUnits == 0 ? 0 : t.UnmetUnits * 100.0 / t.NeedUnits).ToString("0.0").PadLeft(5) + "%   people " + t.Population);
            o.WriteLine("  state hash: " + world.StateHash());
            o.WriteLine("Wrote CSVs and " + Path.Combine(outDir, "report.html"));
            return 0;
        }

        static int ValidateCommand(string[] args, TextWriter o, TextWriter e)
        {
            if (args.Length < 2) { e.WriteLine("validate: missing <world.json>."); return 1; }
            try
            {
                var def = WorldJson.Load(args[1]);
                var errors = WorldJson.Validate(def);
                if (errors.Count == 0)
                {
                    o.WriteLine("OK: '" + def.Name + "' - " + def.Towns.Count + " towns, " + def.Goods.Count + " goods, " + def.Recipes.Count + " recipes, "
                        + def.Towns.Sum(t => t.Firms.Count) + " firms, " + (def.Traders?.Count ?? 0) + " traders.");
                    return 0;
                }
                e.WriteLine(args[1] + ": " + errors.Count + " problem(s):");
                foreach (var x in errors) e.WriteLine("  - " + x);
                return 2;
            }
            catch (WorldValidationException ex)
            {
                e.WriteLine(args[1] + ":");
                foreach (var x in ex.Errors) e.WriteLine("  - " + x);
                return 2;
            }
        }

        static int NewCommand(string[] args, TextWriter o, TextWriter e)
        {
            if (args.Length < 2 || args[1].StartsWith("--")) { e.WriteLine("new: missing <dir>."); return 1; }
            string sample = Opt(args, "--sample", "oil-shock-1973");
            var files = Samples().Where(n => n.StartsWith("samples/" + sample + "/")).ToList();
            if (files.Count == 0) { e.WriteLine("Unknown sample '" + sample + "'. Try: " + string.Join(", ", Samples().Where(n => n.EndsWith("/world.json")).Select(n => n.Split('/')[1]))); return 1; }
            string path = Path.Combine(args[1], "world.json");
            if (File.Exists(path)) { e.WriteLine(path + " already exists; not overwriting."); return 1; }
            foreach (var f in files)
            {
                string target = Path.Combine(args[1], f.Substring(("samples/" + sample + "/").Length).Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target)));
                if (!File.Exists(target)) File.WriteAllText(target, Studio.Resource(f));
            }
            o.WriteLine("Wrote " + path + " and " + (files.Count - 1) + " scenario files.\nNext: econoline studio " + path + "\n  or: econoline run " + path + " --days 365 --out " + Path.Combine(args[1], "out"));
            return 0;
        }

        static IEnumerable<string> Samples() => Assembly.GetExecutingAssembly().GetManifestResourceNames().Select(n => n.Replace('\\', '/')).Where(n => n.StartsWith("samples/"));

        /// <summary>A bundled sample world (default: three-towns).</summary>
        public static string SampleWorld(string name = "three-towns") => Studio.Resource("samples/" + name + "/world.json");
    }
}
