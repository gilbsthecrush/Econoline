using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Econoline;

namespace Econoline.Cli
{
    public static class Program
    {
        const string Usage = @"Econoline 0.1 - a conserved-money economy simulator

Usage:
  econoline run <world.json> [--days N] [--seed S] [--out DIR] [--scenario FILE]
                                         simulate and write CSVs + report.html
  econoline validate <world.json>                                check a world file and list every problem
  econoline new <dir>                                            write the sample world to start from

Defaults: --days 365, --seed from the world file, --out ./out";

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
                case "--version": output.WriteLine("econoline 0.1.0"); return 0;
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
            string outDir = Opt(args, "--out", "out");

            var sw = Stopwatch.StartNew();
            var def = WorldJson.Load(args[1]);
            string scenario = Opt(args, "--scenario", null);
            if (scenario != null) WorldJson.ApplyScenario(def, scenario);
            var world = World.FromDefinition(def, seed);
            world.KeepHistory = true;
            world.Run(days);
            Report.WriteAll(world, outDir);
            var last = world.History[world.History.Count - 1];
            double major = world.Definition.Currency.MinorPerMajor;
            o.WriteLine("Simulated " + days + " days of '" + world.Name + "' in " + sw.ElapsedMilliseconds + " ms.");
            o.WriteLine("  money conserved: " + (world.History.All(d => d.MoneyConserved) ? "yes" : "NO") + "   goods conserved: " + (world.History.All(d => d.GoodsConserved) ? "yes" : "NO"));
            o.WriteLine("  total money: " + (last.TotalMoney / major).ToString("N2") + "   trader trips: " + world.TradeLog.Count(x => x.Action == "buy"));
            foreach (var t in last.Towns)
                o.WriteLine("  " + t.Name.PadRight(14) + " employment " + (t.EmploymentBp / 100.0).ToString("0.0").PadLeft(5) + "%   wage " + (t.Wage / major).ToString("0.00") + "/h   cash/head " + (t.HouseholdCash / Math.Max(1, t.Population) / major).ToString("0.00") + "   unmet needs " + (t.NeedUnits == 0 ? 0 : t.UnmetUnits * 100.0 / t.NeedUnits).ToString("0.0") + "%");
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
            if (args.Length < 2) { e.WriteLine("new: missing <dir>."); return 1; }
            string path = Path.Combine(args[1], "world.json");
            if (File.Exists(path)) { e.WriteLine(path + " already exists; not overwriting."); return 1; }
            Directory.CreateDirectory(args[1]);
            File.WriteAllText(path, SampleWorld());
            o.WriteLine("Wrote " + path + "\nNext: econoline run " + path + " --days 365 --out " + Path.Combine(args[1], "out"));
            return 0;
        }

        /// <summary>The bundled three-towns sample world.</summary>
        public static string SampleWorld()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Econoline.Cli.sample-world.json"))
            using (var r = new StreamReader(s)) return r.ReadToEnd();
        }
    }
}
