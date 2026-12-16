using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Econoline
{
    // Nature (weather, seasons, resources, technology), random world events and scheduled events.
    public sealed partial class World
    {
        sealed class YieldShock { public Recipe Recipe; public Town Town; public bool WeatherOnly; public int Bp; public int UntilDay; }
        readonly List<YieldShock> shocks = new List<YieldShock>();
        readonly List<EventDefinition> scheduled = new List<EventDefinition>();
        int commonWeather;

        /// <summary>Every scheduled and random event applied so far.</summary>
        public List<AppliedEvent> EventLog { get; } = new List<AppliedEvent>();

        static string Pct(long bp) => (bp / 100.0).ToString("0.##", CultureInfo.InvariantCulture) + "%";

        int ShockBp(Recipe r, Town t)
        {
            long bp = 10000;
            foreach (var s in shocks)
                if ((s.Recipe == null || s.Recipe == r) && (s.Town == null || s.Town == t) && (!s.WeatherOnly || r.YieldVarianceBp > 0)) bp = bp * s.Bp / 10000;
            return (int)bp;
        }

        void Weather()
        {
            int vol = S.WeatherVolatilityBp, keep = S.WeatherPersistenceBp;
            commonWeather = (int)Clamp((long)commonWeather * keep / 10000 + (long)vol * (rng.Bp() + rng.Bp() - 9999) / 10000, -10000, 10000);
            foreach (var t in towns)
            {
                t.localWeather = (int)Clamp((long)t.localWeather * keep / 10000 + (long)vol * (rng.Bp() + rng.Bp() - 9999) / 10000, -10000, 10000);
                t.WeatherBp = (int)Clamp((t.localWeather + commonWeather) * 707L / 1000, -10000, 10000); // half of what makes a season good or bad is shared by the whole region
                foreach (var r in recipes.Values)
                    if (r.Resource != null && r.Resource.Capacity > 0 && r.Resource.RegrowPerDayBp > 0)
                        t.resource[r.Id] = Math.Min(r.Resource.Capacity, t.resource[r.Id] + (r.Resource.Capacity - t.resource[r.Id]) * r.Resource.RegrowPerDayBp / 10000 + 1);
            }
            shocks.RemoveAll(s => s.UntilDay < Day);
        }

        void Technology()
        {
            if (S.ProductivityGrowthPerYearBp != 0) techPpm += techPpm * S.ProductivityGrowthPerYearBp / 3600000;
        }

        void Logged(string type, string label, string detail, Town town, string kind = "event", Nation nation = null)
        {
            if (quiet) return;
            if (deciding != null) kind = "policy";
            EventLog.Add(new AppliedEvent { Day = Day, Type = type, Label = label, Detail = detail, Planned = kind == "event" });
            News.Add(new NewsItem { Day = Day, Kind = kind, Town = town?.Id, Nation = (town?.Nation ?? nation)?.Id, Cause = deciding, Text = (string.IsNullOrEmpty(label) ? "" : label + ": ") + detail + "." });
        }

        // ---------------------------------------------------------------- random world events

        void RandomEvents()
        {
            var re = S.RandomEvents ?? new RandomEventsDefinition();
            foreach (var t in towns)
            {
                if (rng.ChancePpm((long)re.DroughtPerYearBp * 100 / 360))
                {
                    int days = rng.Range(45, 120), bp = rng.Range(5000, 8000);
                    shocks.Add(new YieldShock { Town = t, WeatherOnly = true, Bp = bp, UntilDay = Day + days });
                    Remember(days, "the drought in " + t.Name + " (day " + Day + ")", null, null, "supply", WeatherGoods());
                    Logged("drought", "Drought", "farm and fishing output in " + t.Name + " x" + Pct(bp) + " for " + days + " days", t, "random");
                }
                if (rng.ChancePpm((long)re.FirePerYearBp * 100 / 360) && t.firms.Count > 0)
                {
                    var f = t.firms[rng.Range(0, t.firms.Count - 1)];
                    int bp = rng.Range(3000, 8000);
                    for (int g = 0; g < goods.Count; g++) { ConsumeGoods(f.Stock, g, f.Stock[g] * bp / 10000); if (f.Equipment != null) ConsumeGoods(f.Equipment, g, f.Equipment[g] * bp / 10000); }
                    Logged("fire", "Fire", f.Name + " in " + t.Name + " lost " + Pct(bp) + " of its stock and equipment", t, "random");
                }
                if (rng.ChancePpm((long)re.EpidemicPerYearBp * 100 / 360) && Day > t.epidemicUntil)
                {
                    int days = rng.Range(30, 90);
                    t.epidemicUntil = Day + days; t.epidemicBp = rng.Range(1500, 6000);
                    Logged("epidemic", "Epidemic", "sickness in " + t.Name + " for " + days + " days", t, "random");
                }
                if (rng.ChancePpm((long)re.DiscoveryPerYearBp * 100 / 360) && t.firms.Count > 0)
                {
                    var f = t.firms[rng.Range(0, t.firms.Count - 1)];
                    if (f.Recipe != null)
                    {
                        var r = f.Recipe;
                        if (r.Resource != null && r.Resource.Capacity > 0) { t.resource[r.Id] = Math.Min(r.Resource.Capacity * 2, t.resource[r.Id] + r.Resource.Capacity / 2); Logged("discovery", "Discovery", "new " + r.Id + " deposits found near " + t.Name, t, "random"); }
                        else { r.ProductivityBp = r.ProductivityBp * 10500 / 10000; Logged("discovery", "Invention", "a better way to " + r.Id + " (+5% output everywhere)", t, "random"); }
                    }
                }
                if (rng.ChancePpm((long)re.FloodPerYearBp * 100 / 360))
                {
                    int days = rng.Range(10, 30);
                    var rs = routes.Where(r => r.A == t || r.B == t).ToList();
                    if (rs.Count > 0) { var r = rs[rng.Range(0, rs.Count - 1)]; r.ClosedUntilDay = Math.Max(r.ClosedUntilDay, Day + days); }
                    shocks.Add(new YieldShock { Town = t, WeatherOnly = true, Bp = 8000, UntilDay = Day + days });
                    Remember(days, "the flood in " + t.Name + " (day " + Day + ")", t, null, "trade");
                    Logged("flood", "Flood", t.Name + " flooded: roads cut and fields damaged for " + days + " days", t, "random");
                }
            }
        }

        // ---------------------------------------------------------------- scheduled events

        int nextScheduled;
        void ApplyScheduledEvents()
        {
            while (nextScheduled < scheduled.Count && scheduled[nextScheduled].Day <= Day)
            {
                var e = scheduled[nextScheduled++];
                if (e.Day == Day) ApplyEvent(e);
            }
        }

        IEnumerable<Town> TownsFor(EventDefinition e)
        {
            if (!string.IsNullOrEmpty(e.Town)) return new[] { Town(e.Town) };
            if (!string.IsNullOrEmpty(e.Nation)) return towns.Where(t => t.Nation?.Id == e.Nation);
            return towns;
        }

        string Where(EventDefinition e) => !string.IsNullOrEmpty(e.Town) ? " in " + Town(e.Town).Name : !string.IsNullOrEmpty(e.Nation) ? " in " + nations.Find(n => n.Id == e.Nation)?.Name : "";

        /// <summary>Applies a shock or policy change now. See docs/world-format.md for the event types.</summary>
        public void ApplyEvent(EventDefinition e)
        {
            var errs = WorldJson.ValidateEvent(e, Definition, "event");
            if (errs.Count > 0) throw new WorldValidationException(errs);
            string detail;
            Town town = string.IsNullOrEmpty(e.Town) ? null : Town(e.Town);
            Nation nation = string.IsNullOrEmpty(e.Nation) ? null : nations.Find(x => x.Id == e.Nation);
            int days = Math.Max(1, e.Days);
            switch (e.Type)
            {
                case "yield":
                    shocks.Add(new YieldShock { Recipe = string.IsNullOrEmpty(e.Recipe) ? null : recipes[e.Recipe], Town = town, Bp = e.Bp, UntilDay = Day + days - 1 });
                    detail = (e.Recipe ?? "all") + " output x" + Pct(e.Bp) + " for " + days + " days" + Where(e);
                    break;
                case "tax":
                    foreach (var t in TownsFor(e)) { if (e.IncomeTaxBp.HasValue) t.IncomeTaxBp = e.IncomeTaxBp.Value; if (e.SalesTaxBp.HasValue) t.SalesTaxBp = e.SalesTaxBp.Value; }
                    detail = string.Join(", ", new[] { e.IncomeTaxBp.HasValue ? "income tax " + Pct(e.IncomeTaxBp.Value) : null, e.SalesTaxBp.HasValue ? "sales tax " + Pct(e.SalesTaxBp.Value) : null }.Where(x => x != null)) + Where(e);
                    break;
                case "stimulus":
                    {
                        long total = 0;
                        foreach (var t in TownsFor(e)) foreach (var f in t.families) { long a = e.Amount * f.members.Count; if (a <= 0) continue; Ledger.Issue(f.Wallet, a, "stimulus day " + Day); f.incomeToday += a; total += a; }
                        detail = "issued " + Money(total) + " of new money (" + Money(e.Amount) + " per head)" + Where(e);
                    }
                    break;
                case "closeRoute":
                    foreach (var r in routes) if ((r.A.Id == e.From && r.B.Id == e.To) || (r.A.Id == e.To && r.B.Id == e.From)) r.ClosedUntilDay = Day + days - 1;
                    detail = e.From + " - " + e.To + " closed for " + days + " days";
                    break;
                case "embargo":
                    {
                        int n = 0;
                        foreach (var r in routes) if ((r.A.Nation?.Id == e.From && r.B.Nation?.Id == e.To) || (r.A.Nation?.Id == e.To && r.B.Nation?.Id == e.From)) { r.ClosedUntilDay = Day + days - 1; n++; }
                        detail = "trade between " + e.From + " and " + e.To + " stopped for " + days + " days (" + n + " routes)";
                    }
                    break;
                case "minWage": case "wage":
                    foreach (var t in TownsFor(e)) { t.MinWage = e.Amount; foreach (var f in t.firms) if (f.WageOffer < e.Amount) f.WageOffer = e.Amount; }
                    detail = "minimum wage " + Money(e.Amount) + "/h" + Where(e);
                    break;
                case "publicService":
                    foreach (var t in TownsFor(e)) t.PublicMinutesPerHead = (int)e.Amount;
                    detail = "public service " + e.Amount + " min/head" + Where(e);
                    break;
                case "benefit":
                    foreach (var t in TownsFor(e)) t.UnemploymentBenefit = e.Amount;
                    detail = "unemployment benefit " + Money(e.Amount) + "/day" + Where(e);
                    break;
                case "pension":
                    foreach (var t in TownsFor(e)) t.Pension = e.Amount;
                    detail = "pension " + Money(e.Amount) + "/day" + Where(e);
                    break;
                case "familySupport":
                    foreach (var t in TownsFor(e)) t.FamilySupport = e.Amount;
                    detail = "family support " + Money(e.Amount) + " a person a day" + Where(e);
                    break;
                case "exchangeRate": detail = ExchangeRateEvent(e, nation); break;
                case "election": foreach (var n in nations) if ((nation == null || n == nation) && n.towns.Count > 0) { Count(n); HoldElection(n, true); } detail = "an election is held" + Where(e); break;
                case "govern": nation.PlayerRun = e.Amount == 0; detail = nation.Name + (nation.PlayerRun ? " now changes policy only when ordered to" : "'s government decides for itself"); break;
                case "population":
                    foreach (var t in TownsFor(e))
                    {
                        if (e.Bp < 10000) { foreach (var f in t.families.ToArray()) foreach (var p in f.members.ToArray()) if (p.Alive && rng.Chance(10000 - e.Bp)) Die(p); }
                        else if (e.Bp > 10000 && t.strata.Count > 0)
                        {
                            int add = (int)((long)t.Population * (e.Bp - 10000) / 10000);
                            var h = t.strata[0];
                            GenerateStratum(t, new HouseholdDefinition { Id = h.Id, Population = add, Cash = 0, SkillBp = h.SkillBp, SkillSpreadBp = h.SkillSpreadBp, TasteBp = h.TasteBp, Needs = h.Needs, Wants = h.Wants });
                            foreach (var f in t.families) if (f.Known[0][0] == null) PrimeFamily(f);
                        }
                    }
                    detail = "population x" + Pct(e.Bp) + Where(e);
                    break;
                case "exportPrice":
                    {
                        var g = Good(e.Good);
                        if (nation.exportPrice == null) nation.exportPrice = new long[goods.Count];
                        nation.exportPrice[g.Index] = e.Amount;
                        detail = e.Amount > 0 ? nation.Name + " sells " + g.Id + " abroad at no less than " + Money(e.Amount) + " (the state keeps the difference)" : nation.Name + " export price for " + g.Id + " lifted";
                    }
                    break;
                case "tariff": detail = nation.Name + " tariff " + Pct(e.Bp) + (e.Bp == nation.TariffBp ? "" : ", from " + Pct(nation.TariffBp)); nation.TariffBp = e.Bp; break;
                case "borders": nation.OpenBorders = e.Amount != 0; detail = nation.Name + (nation.OpenBorders ? " opens" : " closes") + " its borders"; break;
                case "interestRate": if (nation.Bank != null) nation.Bank.PolicyRateBp = e.Bp; detail = nation.Name + " policy interest rate " + Pct(e.Bp); break;
                case "productivity":
                    if (!string.IsNullOrEmpty(e.Recipe)) recipes[e.Recipe].ProductivityBp = (int)((long)recipes[e.Recipe].ProductivityBp * e.Bp / 10000);
                    else techPpm = techPpm * e.Bp / 10000;
                    detail = (string.IsNullOrEmpty(e.Recipe) ? "all production" : e.Recipe) + " output x" + Pct(e.Bp) + " from now on";
                    break;
                case "priceFloor": case "priceCap": case "ration":
                    {
                        var g = Good(e.Good);
                        foreach (var t in TownsFor(e))
                        {
                            if (e.Type == "priceFloor") t.priceFloor[g.Index] = e.Amount;
                            else if (e.Type == "priceCap") t.priceCap[g.Index] = e.Amount;
                            else t.rationMilli[g.Index] = (int)e.Amount;
                            foreach (var f in t.firms) if (f.Price[g.Index] > 0) { if (t.priceFloor[g.Index] > 0) f.Price[g.Index] = Math.Max(f.Price[g.Index], t.priceFloor[g.Index]); if (t.priceCap[g.Index] > 0) f.Price[g.Index] = Math.Min(f.Price[g.Index], t.priceCap[g.Index]); }
                        }
                        detail = e.Type == "priceFloor" ? (e.Amount > 0 ? g.Id + " sold at no less than " + Money(e.Amount) : g.Id + " price floor lifted")
                            : e.Type == "priceCap" ? (e.Amount > 0 ? g.Id + " price capped at " + Money(e.Amount) : g.Id + " price cap lifted")
                            : (e.Amount > 0 ? g.Id + " rationed to " + (e.Amount / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " per person per day" : g.Id + " rationing ended");
                        detail += Where(e);
                    }
                    break;
                case "rentCap": foreach (var t in TownsFor(e)) t.rentCapBp = (int)Math.Max(-1, e.Amount); detail = (e.Amount >= 0 ? "rents of sitting tenants may rise by at most " + Pct(e.Amount) + " a year" : "rent cap lifted") + Where(e); break;
                case "collegeFee": foreach (var t in TownsFor(e)) t.collegeFeeBp = e.Bp; detail = (e.Bp == 0 ? "college is free" : "college costs " + Pct(e.Bp) + " of a year's pay") + Where(e); break;
                case "researchSupport": foreach (var t in TownsFor(e)) t.researchSupportBp = e.Bp; detail = "the state pays " + Pct(e.Bp) + " of what research costs" + Where(e); break;
                case "propertyTax": foreach (var t in TownsFor(e)) t.propertyTaxBp = e.Bp; detail = "property tax " + Pct(e.Bp) + " a year" + Where(e); break;
                case "buildHomes":
                    foreach (var t in TownsFor(e)) for (long k = 0; k < e.Amount; k++) AddHome(t, 8000).WorkLeft = workPerHome * 8 / 10;
                    detail = N0(e.Amount) + " homes to be built and let by the town" + (string.IsNullOrEmpty(e.Town) ? " in each town" : "") + Where(e);
                    break;
                case "randomEvents": RandomEventsOn = e.Amount != 0; detail = "random world events " + (RandomEventsOn ? "on" : "off"); break;
                case "discovery":
                    foreach (var t in TownsFor(e)) if (t.resource.ContainsKey(e.Recipe)) t.resource[e.Recipe] += e.Amount;
                    detail = e.Amount + " units of " + e.Recipe + " reserves found" + Where(e);
                    break;
                case "mobilize": case "demobilize": case "war": case "offensive": case "peace": case "blockade": case "warFinance": case "warBonds": case "default":
                    detail = WarEvent(e); break;
                default: throw new WorldValidationException(new[] { "Unknown event type '" + e.Type + "'." });
            }
            RememberEvent(e, town, nation);
            if (PoliticsOn) NotePolicy(e, town, nation);
            Logged(e.Type, e.Label, detail, town, nation: nation);
        }

        /// <summary>
        /// Orders a policy or shock while the world is running. It takes effect at the start of the next day, exactly as if it had been in
        /// the world file from the beginning, so a run played by hand can be repeated: add <see cref="Enacted"/> to the file's events.
        /// </summary>
        public EventDefinition Enact(EventDefinition e)
        {
            var errs = WorldJson.ValidateEvent(e, Definition, "event");
            if (errs.Count > 0) throw new WorldValidationException(errs);
            e.Day = Day + 1;
            int at = nextScheduled; while (at < scheduled.Count && scheduled[at].Day <= e.Day) at++;
            scheduled.Insert(at, e); Enacted.Add(e);
            return e;
        }

        /// <summary>Everything ordered during the run with <see cref="Enact"/>, with its day.</summary>
        public List<EventDefinition> Enacted { get; } = new List<EventDefinition>();

        void Spoil()
        {
            var spoiling = goods.Where(g => g.SpoilPerDayBp > 0).ToList();
            if (spoiling.Count == 0) return;
            // side by side in fixed blocks of stockpiles, each with its own random stream, so the result does not depend on the number of threads
            var piles = GoodsLedger.Piles; const int block = 2048;
            ulong today = rng.Next();
            var lost = new Lane[(piles.Count + block - 1) / block];
            SideBySide(lost.Length, b =>
            {
                var lane = lost[b] = new Lane(Rng.Stream(today, (ulong)b), goods.Count); var before = Lane.Current;
                Lane.Current = lane;
                try
                {
                    for (int i = b * block; i < Math.Min(piles.Count, (b + 1) * block); i++)
                        foreach (var g in spoiling)
                        {
                            var p = piles[i];
                            long u = p[g.Index]; if (u <= 0) continue;
                            long n = u * g.SpoilPerDayBp / 10000;
                            if (lane.Rng.Bp() < u * g.SpoilPerDayBp % 10000) n++;
                            if (n > 0) GoodsLedger.Consume(p, g.Index, Math.Min(u, n));
                        }
                }
                finally { Lane.Current = before; }
            });
            foreach (var lane in lost) { GoodsLedger.Merge(lane); foreach (var g in spoiling) spoiledToday[g.Index] += lane.Consumed[g.Index]; }
        }
    }
}
