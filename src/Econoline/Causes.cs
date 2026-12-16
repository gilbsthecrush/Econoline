using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Econoline
{
    // Why things happen. Each headline carries the reason the engine can actually see in its own books: what changed in a failing
    // firm's costs and sales, which goods pushed prices up, which trade shed the jobs, and the shock behind it if there was one.
    // Nothing here feeds back into the simulation: without it, not a single number would change.
    public sealed partial class World
    {
        /// <summary>A shock or policy that later headlines can point back to.</summary>
        sealed class Trace { public int Day, Until; public HashSet<int> Goods; public string Topic; public Nation Nation; public Town Town; public string Text; }
        readonly List<Trace> traces = new List<Trace>();

        void Remember(int days, string text, Town town, Nation nation, string topic, params Good[] about)
        {
            traces.RemoveAll(x => x.Until < Day - 360);
            traces.Add(new Trace { Day = Day, Until = Day + Math.Max(1, days), Town = town, Nation = nation, Topic = topic, Text = text, Goods = about.Length == 0 ? null : new HashSet<int>(about.Select(g => g.Index)) });
        }

        Good[] MadeBy(string recipe) => string.IsNullOrEmpty(recipe) ? new Good[0] : recipes[recipe].Outputs.Select(o => o.Key).ToArray();
        Good[] WeatherGoods() => recipes.Values.Where(r => r.YieldVarianceBp > 0).SelectMany(r => r.Outputs.Select(o => o.Key)).Distinct().ToArray();

        /// <summary>Notes what an event is likely to touch, so a price rise months later can be traced to it.</summary>
        void RememberEvent(EventDefinition e, Town town, Nation nation)
        {
            string On(string plain) => (deciding != null || string.IsNullOrEmpty(e.Label) ? plain : "“" + e.Label + "”") + " (day " + Day + ")";
            int days = Math.Max(1, e.Days); var to = nations.Find(n => n.Id == e.To);
            switch (e.Type)
            {
                case "yield": Remember(days, On((e.Bp < 10000 ? "the fall in " : "the rise in ") + (string.IsNullOrEmpty(e.Recipe) ? "all" : e.Recipe) + " output"), town, nation, "supply", MadeBy(e.Recipe)); break;
                case "productivity": Remember(720, On("the change in what a day's work yields"), town, nation, "supply", MadeBy(e.Recipe)); break;
                case "exportPrice": if (e.Amount > 0) Remember(720, On("the higher export price set by " + nation.Name), null, null, "supply", Good(e.Good)); break;
                case "embargo": case "blockade": Remember(days, On("the " + e.Type), null, to, "trade"); break;
                case "closeRoute": Remember(days, On("the closed road"), Town(e.From), null, "trade"); Remember(days, On("the closed road"), Town(e.To), null, "trade"); break;
                case "tariff": Remember(360, On("the new tariff"), null, nation, "trade"); break;
                case "war": Remember(720, On("the war"), null, nations.Find(n => n.Id == e.From), "war"); Remember(720, On("the war"), null, to, "war"); break;
                case "priceCap": case "priceFloor": case "ration": if (e.Amount > 0) Remember(720, On(e.Type == "priceCap" ? "the price cap" : e.Type == "ration" ? "rationing" : "the price floor"), town, nation, "supply", Good(e.Good)); break;
                case "stimulus": Remember(360, On("the new money paid out"), town, nation, "money"); break;
                case "minWage": case "wage": Remember(360, On("the new minimum wage"), town, nation, "pay"); break;
                case "tax": Remember(360, On("the tax change"), town, nation, "demand"); break;
                case "rentCap": case "propertyTax": case "buildHomes": Remember(360, On(e.Type == "rentCap" ? "the rent cap" : e.Type == "propertyTax" ? "the property tax" : "the town's building plan"), town, nation, "homes"); break;
                case "interestRate": Remember(360, On("the change in interest rates"), null, nation, "demand"); break;
                case "collegeFee": case "researchSupport": Remember(1440, On(e.Type == "collegeFee" ? "the change in college fees" : "support for research"), town, nation, "skills"); break;
                case "publicService": case "benefit": case "pension": case "familySupport": Remember(360, On("the change in public spending"), town, nation, "demand"); break;
            }
        }

        static bool Touches(Trace x, Town t) => (x.Town == null || x.Town == t) && (x.Nation == null || x.Nation == t.Nation);

        /// <summary>The latest shock still at work on a good in a town: on the good itself, on what it is made from, or on trade.</summary>
        string RootOf(Town t, int good)
        {
            var seen = new HashSet<int> { good }; var edge = new List<int> { good };
            for (int depth = 0; depth < 3 && edge.Count > 0; depth++)
            {
                Trace hit = null;
                foreach (var x in traces)
                {
                    if (x.Topic != "supply" || Day > x.Until + 120) continue;
                    // a shock to a named good reaches every town that trades in it, but counts as the reason only if that good really is dearer here
                    if (x.Goods != null ? !edge.Any(g => x.Goods.Contains(g) && t.paidPrice[g] * 10 > t.priceByMonth[YearAgoSlot][g] * 11) : !Touches(x, t)) continue;
                    if (hit == null || x.Day > hit.Day) hit = x;
                }
                if (hit != null) return hit.Text;
                var next = new List<int>();
                foreach (var r in recipes.Values) if (r.Outputs.Any(o => edge.Contains(o.Key.Index))) foreach (var i in r.Inputs) if (seen.Add(i.Key.Index)) next.Add(i.Key.Index);
                edge = next;
            }
            return Root(t, "trade", "war");
        }

        string Root(Town t, params string[] topics)
        {
            Trace hit = null;
            foreach (var x in traces) if (Array.IndexOf(topics, x.Topic) >= 0 && Day <= x.Until + 120 && Touches(x, t) && (hit == null || x.Day > hit.Day)) hit = x;
            return hit?.Text;
        }

        static string With(string what, string root) => root == null ? what : what + ", after " + root;
        string Then => Day < 330 ? "at the start" : "a year ago";
        int YearAgoSlot => (Day / 30 + 1) % 12;
        static string Change(long now, long was) => Math.Abs((now - was) * 100 / Math.Max(1, was)).ToString(CultureInfo.InvariantCulture) + "%";
        static string Near(long bp) => Pct(bp / 10 * 10);
        static string N0(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
        static string Low(Good g) => g.Name.ToLowerInvariant();

        /// <summary>What went wrong at a failing firm: compares what a unit sells for and costs today with a year ago, and how busy it was.</summary>
        string WhyFailing(Firm f)
        {
            var t = f.Town; int m = YearAgoSlot;
            if (f.Kind != FirmKind.Producer || f.Recipe == null)
                return f.revenueEma < f.wageBillEma ? "it sold too little to pay its staff" : "what it earned on each sale did not cover its costs";
            var r = f.Recipe; var g = r.MainOutput;
            if (f.workers.Count == 0) return t.UnemploymentBp < 500 ? "it found nobody to work for what it could pay" : "it had no money left to hire anyone";
            if (Building(f)) return "it ran out of money before its works were finished";
            long priceNow = f.Price[g.Index], priceThen = t.priceByMonth[m][g.Index]; if (priceThen <= 0) priceThen = g.BasePrice;
            long dear = 0, dearNow = 0, dearThen = 0; Good dearest = null;
            foreach (var i in r.Inputs)
            {
                long now = t.avgPrice[i.Key.Index], was = t.priceByMonth[m][i.Key.Index]; if (now <= 0 || was <= 0) continue;
                long more = (now - was) * i.Value / Math.Max(1, r.MainQty);
                if (more > dear) { dear = more; dearest = i.Key; dearNow = now; dearThen = was; }
            }
            long opw = Math.Max(1, OutputPerWorkerMilli(t, r, f)), wageThen = Math.Max(1, t.wageByMonth[m]);
            long pay = (DailyWage(f.WageOffer) - DailyWage(wageThen)) * 1000 / opw;
            long drop = priceThen - priceNow;
            long idle = f.UtilisationBp < 8500 ? DailyWage(f.WageOffer) * 1000 / opw * (10000 - f.UtilisationBp) / Math.Max(1000, f.UtilisationBp) : 0;
            long worst = Math.Max(Math.Max(dear, pay), Math.Max(drop, idle));
            if (worst * 30 < priceNow) return "its costs stayed above what its " + Low(g) + " sold for";
            if (worst == dear) return With(Low(dearest) + " cost " + Change(dearNow, dearThen) + " more than " + Then, RootOf(t, dearest.Index));
            if (worst == idle) return With("too few customers: it had work for " + f.UtilisationBp / 100 + "% of its staff's time", Root(t, "demand", "war", "trade"));
            if (worst == drop) return Low(g) + " sold for " + Change(priceNow, priceThen) + " less than " + Then;
            return With("pay was " + Change(f.WageOffer, wageThen) + " higher than " + Then, Root(t, "pay"));
        }

        // ---------------------------------------------------------------- monthly headlines: prices, jobs, hunger

        /// <summary>A month's memory of a town, for saying what changed since.</summary>
        void RememberMonth(Town t)
        {
            int m = (Day / 30) % 12;
            for (int g = 0; g < goods.Count; g++) t.priceByMonth[m][g] = t.paidPrice[g] > 0 ? t.paidPrice[g] : goods[g].BasePrice;
            t.wageByMonth[m] = t.Wage; t.unempByMonth[m] = t.UnemploymentBp;
            var jobs = new Dictionary<string, int>();
            foreach (var f in t.firms) { string k = f.Recipe?.MainOutput.Id ?? "shops"; jobs.TryGetValue(k, out int n); jobs[k] = n + f.workers.Count; }
            jobs["public service"] = t.Public.workers.Count;
            t.jobsByMonth[m] = jobs;
            t.needLastMonth = t.needMonth; t.unmetLastMonth = t.unmetMonth; t.needMonth = 0; t.unmetMonth = 0;
        }

        static int Bucket(long v, params int[] steps) { int b = 0; while (b < steps.Length && v >= steps[b]) b++; return b; }

        /// <summary>Once a month: is there news about prices, jobs or hunger, and what is behind it?</summary>
        void Headlines()
        {
            if (Day < 60) return;
            foreach (var n in nations) if (n.towns.Count > 0) Headlines(n, n.towns, n.mood);
            foreach (var t in towns) if (t.Nation == null) Headlines(null, new List<Town> { t }, t.mood);
            foreach (var t in towns)
            {
                long without = t.needLastMonth <= 0 ? 0 : t.unmetLastMonth * 10000 / t.needLastMonth;
                if (without >= 800 && !t.mood.Hungry) { t.mood.Hungry = true; Say(t.Nation, t, "famine", t.Name + " is going short: " + Near(without) + " of what people need went unbought last month.", WhyHunger(t)); }
                else if (without < 300 && t.mood.Hungry) { t.mood.Hungry = false; Say(t.Nation, t, "recovered", "People in " + t.Name + " can get what they need again.", null); }
            }
        }

        void Headlines(Nation n, List<Town> ts, Mood mood)
        {
            long pop = 0, infl = 0, wf = 0, un = 0, before = 0; int ago = (Day / 30 + 9) % 12; // three months back
            foreach (var t in ts) { pop += t.Population; infl += (long)t.InflationBp * t.Population; wf += t.Workforce; un += t.Unemployed; before += (long)t.unempByMonth[ago] * t.Workforce; }
            if (pop == 0 || wf == 0) return;
            infl /= pop; before /= wf; long unemp = un * 10000 / wf;
            string who = n?.Name ?? ts[0].Name; Town where = n == null ? ts[0] : null;

            int pb = Bucket(infl, 400, 800, 1500, 3000, 6000, 10000);
            if (Day >= 180 && pb > mood.PriceBucket) { mood.PriceBucket = pb; Say(n, where, "prices", "Prices in " + who + " are up " + Change(10000 + infl, 10000) + " on a year ago.", WhyPrices(ts, true)); }
            else if (mood.PriceBucket > 0 && infl < 250) { mood.PriceBucket = 0; Say(n, where, "recovered", "Price rises in " + who + " have eased to " + Near(infl) + " a year.", null); }
            if (Day >= 360 && infl < -300 && !mood.Falling) { mood.Falling = true; Say(n, where, "prices", "Prices in " + who + " are falling: down " + Change(10000 + infl, 10000) + " on a year ago.", WhyPrices(ts, false)); }
            else if (infl > -50) mood.Falling = false;

            if (Day >= 120 && Day - mood.JobsDay >= 90 && unemp >= before + 250 && unemp >= 700)
            {
                mood.JobsDay = Day; mood.Peak = Math.Max(mood.Peak, unemp);
                Say(n, where, "jobs", "Unemployment in " + who + " has risen to " + Near(unemp) + ", from " + Near(before) + " three months ago.", WhyJobs(ts, ago));
            }
            if (mood.Peak > 0 && unemp > mood.Peak) mood.Peak = unemp;
            if (mood.Peak > 0 && unemp < mood.Peak * 6 / 10) { Say(n, where, "recovered", "Work is back in " + who + ": unemployment is down to " + Near(unemp) + " from a high of " + Near(mood.Peak) + ".", null); mood.Peak = 0; }
        }

        void Say(Nation n, Town t, string kind, string text, string cause) => News.Add(new NewsItem { Day = Day, Kind = kind, Town = t?.Id, Nation = n?.Id ?? t?.Nation?.Id, Text = text, Cause = cause });

        string WhyPrices(List<Town> ts, bool up)
        {
            int m = YearAgoSlot, most = -1; long all = 0, best = 0, pay = 0, people = 0; Town at = null;
            for (int g = 0; g < goods.Count; g++)
            {
                long sum = 0, bigV = 0; Town big = null;
                foreach (var t in ts)
                {
                    if (t.basketMilli[g] <= 0 || t.priceByMonth[m][g] <= 0 || t.paidPrice[g] <= 0) continue;
                    long v = t.basketMilli[g] * (t.paidPrice[g] - t.priceByMonth[m][g]) / Math.Max(1, goods[g].BasePrice) * t.Population; if (!up) v = -v;
                    sum += v; if (v > bigV) { bigV = v; big = t; }
                }
                if (sum > 0) all += sum;
                if (sum > best && big != null) { best = sum; most = g; at = big; }
            }
            if (most < 0) return null;
            foreach (var t in ts) { pay += (t.Wage - t.wageByMonth[m]) * 10000 / Math.Max(1, t.wageByMonth[m]) * t.Population; people += t.Population; }
            pay /= Math.Max(1, people);
            string by = (up ? "up " : "down ") + Change(at.paidPrice[most], at.priceByMonth[m][most]) + (ts.Count > 1 ? " in " + at.Name : ""), root = up ? RootOf(at, most) : null;
            if (best * 10 >= all * 4) return With("mostly " + Low(goods[most]) + ", " + by, root);
            if (up && pay >= 500) return With("many goods at once, as pay is up " + Pct(pay / 100 * 100) + " too; " + Low(goods[most]) + " leads, " + by, Root(at, "money", "pay") ?? root);
            return With("many goods at once, led by " + Low(goods[most]) + ", " + by, root);
        }

        string WhyJobs(List<Town> ts, int ago)
        {
            var now = new Dictionary<string, int>(); var was = new Dictionary<string, int>();
            void Sum(Dictionary<string, int> into, Dictionary<string, int> from) { if (from != null) foreach (var kv in from) { into.TryGetValue(kv.Key, out int n); into[kv.Key] = n + kv.Value; } }
            foreach (var t in ts) { Sum(now, t.jobsByMonth[(Day / 30) % 12]); Sum(was, t.jobsByMonth[ago]); }
            if (was.Count == 0) return null;
            string worst = null; int lost = 0, net = 0;
            foreach (var k in was.Keys.Union(now.Keys).OrderBy(x => x, StringComparer.Ordinal)) { now.TryGetValue(k, out int a); was.TryGetValue(k, out int b); net += a - b; if (b - a > lost) { lost = b - a; worst = k; } }
            if (net >= 0 || worst == null) return "more people are looking for work, and firms have not hired enough to keep up";
            var main = ts.OrderByDescending(t => t.Population).First();
            bool made = goodById.TryGetValue(worst, out var good); string name = made ? Low(good) : worst;
            string what = N0(lost) + " jobs went in " + name + " in three months" + (lost < -net ? ", the most of " + N0(-net) + " lost" : "");
            // farm work that ends with the season is not a slump
            if (made && recipes.Values.Any(r => r.MainOutput == good && r.SeasonalityBp >= 2000 && Season(Day, r.PeakDay) < Season(Day - 90, r.PeakDay))) return what + ", as it does every year when the season ends";
            return With(what, (made ? RootOf(main, good.Index) : null) ?? Root(main, "demand", "war", "trade"));
        }

        string WhyHunger(Town t)
        {
            int worst = -1; long most = 0;
            foreach (var nd in t.needDefs ?? new List<NeedDefinition>()) { int g = Good(nd.Good).Index; long v = t.unmetEmaMilli[g] * goods[g].BasePrice; if (v > most) { most = v; worst = g; } }
            string poor = t.UnemploymentBp > 1000 ? "too many families have no wage coming in (" + Near(t.UnemploymentBp) + " unemployed)" : "the poorest families have run out of money";
            if (worst < 0) return poor;
            long stock = 0; foreach (var s in t.sellers[worst]) if (s.Open) stock += s.Stock[worst];
            if (stock * 1000 < t.unmetEmaMilli[worst]) return With("there is not enough " + Low(goods[worst]) + " to buy", RootOf(t, worst));
            long was = t.priceByMonth[YearAgoSlot][worst], now = t.paidPrice[worst];
            return now > was * 11 / 10 ? With(Low(goods[worst]) + " costs " + Change(now, was) + " more than " + Then + ", beyond what the poorest can pay", RootOf(t, worst)) : poor;
        }
    }

    /// <summary>What the newspapers last said about a place, so the same headline is not printed every month.</summary>
    internal sealed class Mood { public int Homes, Schools; public bool Homeless; public int PriceBucket, JobsDay = -999; public long Peak; public bool Falling, Hungry; }
}
