using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Econoline
{
    /// <summary>Thrown when a world file cannot be parsed or fails validation. <see cref="Errors"/> lists every problem.</summary>
    public sealed class WorldValidationException : Exception
    {
        public WorldValidationException(IReadOnlyList<string> errors)
            : base("World definition is invalid:\n  - " + string.Join("\n  - ", errors)) { Errors = errors; }
        public IReadOnlyList<string> Errors { get; }
    }

    /// <summary>Reads, writes and validates world JSON.</summary>
    public static class WorldJson
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
        };

        /// <summary>Parses JSON into a definition. Throws <see cref="WorldValidationException"/> on syntax errors (with line numbers).</summary>
        public static WorldDefinition Parse(string json)
        {
            try
            {
                var def = JsonSerializer.Deserialize<WorldDefinition>(json, Options);
                if (def == null) throw new WorldValidationException(new[] { "File is empty or null." });
                return def;
            }
            catch (JsonException e)
            {
                string where = e.LineNumber.HasValue ? " (line " + (e.LineNumber + 1) + ", column " + (e.BytePositionInLine + 1) + ")" : "";
                string path = string.IsNullOrEmpty(e.Path) ? "" : " at " + e.Path;
                throw new WorldValidationException(new[] { "JSON syntax/type error" + path + where + ": " + FirstLine(e.Message) });
            }
        }

        static string FirstLine(string s) { int i = s.IndexOf(" Path:", StringComparison.Ordinal); return i > 0 ? s.Substring(0, i) : s; }

        public static string Serialize(WorldDefinition def) => JsonSerializer.Serialize(def, Options);

        /// <summary>Returns every problem found in a definition; empty when valid.</summary>
        public static List<string> Validate(WorldDefinition d)
        {
            var e = new List<string>();
            if (d.Settings == null) d.Settings = new SettingsDefinition();
            if (d.Currency == null) d.Currency = new CurrencyDefinition();
            var s = d.Settings;
            if (s.WorkMinutesPerDay <= 0 || s.WorkMinutesPerDay > 1440) e.Add("settings.workMinutesPerDay must be 1..1440.");
            if (s.ReviewDays <= 0) e.Add("settings.reviewDays must be at least 1.");
            if (s.TargetCoverDays <= 0) e.Add("settings.targetCoverDays must be at least 1.");
            if (s.SalesTrendDays <= 0) e.Add("settings.salesTrendDays must be at least 1.");
            if (s.MinPriceBp <= 0 || s.MaxPriceBp < s.MinPriceBp) e.Add("settings.minPriceBp must be > 0 and <= maxPriceBp.");
            if (s.BidDiscountBp < 0 || s.BidDiscountBp >= 10000) e.Add("settings.bidDiscountBp must be 0..9999.");
            if (s.RetailMarkupBp < 0 || s.HandlingFeeBp < 0) e.Add("settings: markups and fees cannot be negative.");

            var goods = new HashSet<string>();
            if (d.Goods == null || d.Goods.Count == 0) e.Add("goods: at least one good is required.");
            else for (int i = 0; i < d.Goods.Count; i++)
                {
                    var g = d.Goods[i]; string p = "goods[" + i + "]";
                    if (string.IsNullOrWhiteSpace(g.Id)) e.Add(p + ".id is required.");
                    else if (!goods.Add(g.Id)) e.Add(p + ": duplicate good id '" + g.Id + "'.");
                    if (g.BasePrice <= 0) e.Add(p + " ('" + g.Id + "').basePrice must be positive.");
                }

            var recipes = new HashSet<string>();
            for (int i = 0; i < (d.Recipes?.Count ?? 0); i++)
            {
                var r = d.Recipes[i]; string p = "recipes[" + i + "] ('" + r.Id + "')";
                if (string.IsNullOrWhiteSpace(r.Id)) e.Add("recipes[" + i + "].id is required.");
                else if (!recipes.Add(r.Id)) e.Add(p + ": duplicate recipe id.");
                if (r.Minutes <= 0) e.Add(p + ".minutes must be positive.");
                if (r.Outputs == null || r.Outputs.Count == 0) e.Add(p + ".outputs needs at least one good.");
                foreach (var kv in r.Outputs ?? new Dictionary<string, int>()) { if (!goods.Contains(kv.Key)) e.Add(p + ".outputs: unknown good '" + kv.Key + "'."); if (kv.Value <= 0) e.Add(p + ".outputs." + kv.Key + " must be positive."); }
                foreach (var kv in r.Inputs ?? new Dictionary<string, int>()) { if (!goods.Contains(kv.Key)) e.Add(p + ".inputs: unknown good '" + kv.Key + "'."); if (kv.Value <= 0) e.Add(p + ".inputs." + kv.Key + " must be positive."); }
                if (r.SeasonalityBp < 0 || r.SeasonalityBp > 9000) e.Add(p + ".seasonalityBp must be 0..9000.");
                if (r.YieldVarianceBp < 0 || r.YieldVarianceBp > 9000) e.Add(p + ".yieldVarianceBp must be 0..9000.");
            }

            for (int i = 0; i < (d.Needs?.Count ?? 0); i++)
            {
                if (!goods.Contains(d.Needs[i].Good ?? "")) e.Add("needs[" + i + "]: unknown good '" + d.Needs[i].Good + "'.");
                if (d.Needs[i].PerHeadMilli < 0) e.Add("needs[" + i + "].perHeadMilli cannot be negative.");
            }
            for (int i = 0; i < (d.Wants?.Count ?? 0); i++)
            {
                if (!goods.Contains(d.Wants[i].Good ?? "")) e.Add("wants[" + i + "]: unknown good '" + d.Wants[i].Good + "'.");
                if (d.Wants[i].Weight <= 0) e.Add("wants[" + i + "].weight must be positive.");
            }
            if (d.Nation != null && (d.Nation.TaxShareBp < 0 || d.Nation.TaxShareBp > 10000 || d.Nation.Treasury < 0 || d.Nation.Reserve < 0)) e.Add("nation: taxShareBp must be 0..10000 and money fields non-negative.");

            var towns = new Dictionary<string, HashSet<string>>();
            var firmIds = new HashSet<string>();
            if (d.Towns == null || d.Towns.Count == 0) e.Add("towns: at least one town is required.");
            else for (int i = 0; i < d.Towns.Count; i++)
                {
                    var t = d.Towns[i]; string p = "towns[" + i + "]" + (t.Id != null ? " ('" + t.Id + "')" : "");
                    if (string.IsNullOrWhiteSpace(t.Id)) { e.Add(p + ".id is required."); continue; }
                    if (towns.ContainsKey(t.Id)) { e.Add(p + ": duplicate town id."); continue; }
                    var hh = new HashSet<string>(); towns[t.Id] = hh;
                    if (t.Wage <= 0) e.Add(p + ".wage must be positive.");
                    if (t.MinWage < 0 || t.Treasury < 0) e.Add(p + ": minWage and treasury cannot be negative.");
                    if (t.IncomeTaxBp < 0 || t.IncomeTaxBp > 9000 || t.SalesTaxBp < 0 || t.SalesTaxBp > 9000) e.Add(p + ": tax rates must be 0..9000 bp.");
                    if (t.PublicMinutesPerHead < 0) e.Add(p + ".publicMinutesPerHead cannot be negative.");
                    if (t.Households == null || t.Households.Count == 0) e.Add(p + ".households: at least one household cohort is required.");
                    for (int j = 0; j < (t.Households?.Count ?? 0); j++)
                    {
                        var h = t.Households[j]; string q = p + ".households[" + j + "]";
                        if (string.IsNullOrWhiteSpace(h.Id)) e.Add(q + ".id is required.");
                        else if (!hh.Add(h.Id) || h.Id == "town") e.Add(q + ": duplicate or reserved id '" + h.Id + "'.");
                        if (h.Population < 0 || h.Workforce < 0 || h.Cash < 0) e.Add(q + ": population, workforce and cash cannot be negative.");
                        if (h.Workforce > h.Population) e.Add(q + ": workforce (" + h.Workforce + ") cannot exceed population (" + h.Population + ").");
                        if (h.TasteBp < 0) e.Add(q + ".tasteBp cannot be negative.");
                    }
                    var m = t.Market ?? new MarketDefinition();
                    if (m.Cash < 0) e.Add(p + ".market.cash cannot be negative.");
                    if (!IsLocalOwner(m.Owner, hh)) e.Add(p + ".market.owner: '" + m.Owner + "' is not a household of this town or \"town\".");
                    foreach (var kv in m.Stock ?? new Dictionary<string, long>())
                    {
                        if (!goods.Contains(kv.Key)) e.Add(p + ".market.stock: unknown good '" + kv.Key + "'.");
                        if (kv.Value < 0) e.Add(p + ".market.stock." + kv.Key + " cannot be negative.");
                    }
                    for (int j = 0; j < (t.Firms?.Count ?? 0); j++)
                    {
                        var f = t.Firms[j]; string q = p + ".firms[" + j + "]" + (f.Id != null ? " ('" + f.Id + "')" : "");
                        if (string.IsNullOrWhiteSpace(f.Id)) e.Add(q + ".id is required.");
                        else if (!firmIds.Add(f.Id)) e.Add(q + ": duplicate firm id (firm ids are world-wide).");
                        if (!recipes.Contains(f.Recipe ?? "")) e.Add(q + ".recipe: unknown recipe '" + f.Recipe + "'.");
                        if (f.MaxWorkers <= 0) e.Add(q + ".maxWorkers must be positive.");
                        if (f.Cash < 0) e.Add(q + ".cash cannot be negative.");
                        if (!IsLocalOwner(f.Owner, hh)) e.Add(q + ".owner: '" + f.Owner + "' is not a household of this town or \"town\".");
                    }
                }

            for (int i = 0; i < (d.Routes?.Count ?? 0); i++)
            {
                var r = d.Routes[i]; string p = "routes[" + i + "]";
                if (!towns.ContainsKey(r.From ?? "")) e.Add(p + ".from: unknown town '" + r.From + "'.");
                if (!towns.ContainsKey(r.To ?? "")) e.Add(p + ".to: unknown town '" + r.To + "'.");
                if (r.From == r.To) e.Add(p + ": a route must join two different towns.");
                if (r.DistanceKm <= 0) e.Add(p + ".distanceKm must be positive.");
            }
            var traderIds = new HashSet<string>();
            for (int i = 0; i < (d.Traders?.Count ?? 0); i++)
            {
                var t = d.Traders[i]; string p = "traders[" + i + "]" + (t.Id != null ? " ('" + t.Id + "')" : "");
                if (string.IsNullOrWhiteSpace(t.Id)) e.Add(p + ".id is required.");
                else if (!traderIds.Add(t.Id)) e.Add(p + ": duplicate trader id.");
                if (!towns.ContainsKey(t.Home ?? "")) e.Add(p + ".home: unknown town '" + t.Home + "'.");
                if (t.Capacity <= 0 || t.SpeedKmPerDay <= 0) e.Add(p + ": capacity and speedKmPerDay must be positive.");
                if (t.Cash < 0) e.Add(p + ".cash cannot be negative.");
                var parts = (t.Owner ?? "").Split(':');
                if (parts.Length != 2 || !towns.TryGetValue(parts[0], out var hh) || !IsLocalOwner(parts[1], hh)) e.Add(p + ".owner must be \"townId:householdId\" or \"townId:town\" (got '" + t.Owner + "').");
            }
            for (int i = 0; d.Towns != null && d.Recipes != null && d.Routes != null && i < (d.Events?.Count ?? 0); i++)
            {
                if (d.Events[i].Day <= 0) e.Add("events[" + i + "].day must be 1 or later.");
                e.AddRange(ValidateEvent(d.Events[i], d, "events[" + i + "]"));
            }
            return e;
        }

        static readonly string[] EventTypes = { "yield", "tax", "stimulus", "closeRoute", "minWage", "wage", "publicService" };

        /// <summary>Checks one event against a world definition.</summary>
        public static List<string> ValidateEvent(EventDefinition ev, WorldDefinition d, string p)
        {
            var e = new List<string>();
            if (ev == null) { e.Add(p + " is null."); return e; }
            p += " (" + ev.Type + ")";
            bool TownOk(bool required) { if (string.IsNullOrEmpty(ev.Town)) { if (required) e.Add(p + ".town is required."); return !required; } if (d.Towns.Find(t => t.Id == ev.Town) == null) { e.Add(p + ".town: unknown town '" + ev.Town + "'."); return false; } return true; }
            if (Array.IndexOf(EventTypes, ev.Type) < 0) { e.Add(p + ".type must be one of: " + string.Join(", ", EventTypes) + "."); return e; }
            switch (ev.Type)
            {
                case "yield":
                    TownOk(false);
                    if (d.Recipes.Find(r => r.Id == ev.Recipe) == null) e.Add(p + ".recipe: unknown recipe '" + ev.Recipe + "'.");
                    if (ev.Bp < 0) e.Add(p + ".bp cannot be negative.");
                    break;
                case "tax":
                    TownOk(true);
                    if ((ev.IncomeTaxBp ?? 0) < 0 || (ev.IncomeTaxBp ?? 0) > 9000 || (ev.SalesTaxBp ?? 0) < 0 || (ev.SalesTaxBp ?? 0) > 9000) e.Add(p + ": tax rates must be 0..9000 bp.");
                    if (!ev.IncomeTaxBp.HasValue && !ev.SalesTaxBp.HasValue) e.Add(p + ": give incomeTaxBp and/or salesTaxBp.");
                    break;
                case "stimulus": TownOk(false); if (ev.Amount <= 0) e.Add(p + ".amount (money per head) must be positive."); break;
                case "closeRoute":
                    if (d.Routes.Find(r => (r.From == ev.From && r.To == ev.To) || (r.From == ev.To && r.To == ev.From)) == null) e.Add(p + ": no route between '" + ev.From + "' and '" + ev.To + "'.");
                    break;
                case "minWage": case "wage": TownOk(true); if (ev.Amount <= 0) e.Add(p + ".amount (wage per hour) must be positive."); break;
                case "publicService": TownOk(true); if (ev.Amount < 0) e.Add(p + ".amount (minutes per head) cannot be negative."); break;
            }
            return e;
        }

        static bool IsLocalOwner(string owner, HashSet<string> households) => owner == "town" || (owner != null && households.Contains(owner));

        /// <summary>Loads a scenario file and appends its events to the world definition (and its name to the world name).</summary>
        public static void ApplyScenario(WorldDefinition world, string scenarioPath)
        {
            if (!File.Exists(scenarioPath)) throw new WorldValidationException(new[] { "Scenario file not found: " + scenarioPath });
            ScenarioDefinition sc;
            try { sc = JsonSerializer.Deserialize<ScenarioDefinition>(File.ReadAllText(scenarioPath), Options); }
            catch (JsonException e) { throw new WorldValidationException(new[] { "Scenario JSON error (line " + (e.LineNumber + 1) + "): " + FirstLine(e.Message) }); }
            if (sc == null) throw new WorldValidationException(new[] { "Scenario file is empty." });
            if (world.Events == null) world.Events = new List<EventDefinition>();
            world.Events.AddRange(sc.Events ?? new List<EventDefinition>());
            if (!string.IsNullOrEmpty(sc.Name)) world.Name = world.Name + " - " + sc.Name;
        }

        public static WorldDefinition Load(string path)
        {
            if (!File.Exists(path)) throw new WorldValidationException(new[] { "File not found: " + path });
            return Parse(File.ReadAllText(path));
        }
    }
}
