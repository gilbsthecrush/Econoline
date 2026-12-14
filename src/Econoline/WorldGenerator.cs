using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Econoline
{
    /// <summary>
    /// Grows or shrinks a world definition: adds a town or a whole nation from nothing but a population, and removes
    /// either together with everything that refers to it. A new town is a scaled copy of an existing town (by default
    /// the one closest in size in the same nation): its strata, firms, market stock, treasury, traders and per-head
    /// ratios (workforce share, firms per head, cash per head) are the template's; its wage and policies are copied as
    /// they are. Every result passes <see cref="WorldJson.Validate"/>.
    /// </summary>
    public static class WorldGenerator
    {
        /// <summary>Smallest town the generator makes: below this a scaled firm list no longer fits the workforce.</summary>
        public const int MinPopulation = 100;

        /// <summary>One town of a new nation.</summary>
        public sealed class TownSpec
        {
            public string Name { get; set; }
            public int Population { get; set; }
        }

        /// <summary>Id of the nation a town belongs to ("nation" for the legacy single nation).</summary>
        public static string NationOf(WorldDefinition d, TownDefinition t)
            => !string.IsNullOrEmpty(t.Nation) ? t.Nation : (d.Nation != null ? (string.IsNullOrEmpty(d.Nation.Id) ? "nation" : d.Nation.Id) : null);

        static string IdOf(NationDefinition n) => string.IsNullOrEmpty(n.Id) ? "nation" : n.Id;

        static List<NationDefinition> AllNations(WorldDefinition d)
        {
            var l = new List<NationDefinition>(d.Nations ?? new List<NationDefinition>());
            if (d.Nation != null) l.Add(d.Nation);
            return l;
        }

        static NationDefinition FindNation(WorldDefinition d, string id) => AllNations(d).Find(n => IdOf(n) == id);

        static int Pop(TownDefinition t) => (t.Households ?? new List<HouseholdDefinition>()).Sum(h => h.Population);

        static T Clone<T>(T o) => o == null ? default(T) : JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(o, WorldJson.Options), WorldJson.Options);

        static long Scale(long v, double k) => (long)Math.Round(v * k);

        /// <summary>Lower-case id made from a name, unique among <paramref name="taken"/>.</summary>
        public static string Slug(string name, ICollection<string> taken)
        {
            var sb = new StringBuilder();
            foreach (char c in (name ?? "").ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) && c < 128) sb.Append(c);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            string s = sb.ToString().Trim('-');
            if (s.Length == 0) s = "place";
            string id = s; int i = 2;
            while (taken.Contains(id)) id = s + "-" + i++;
            return id;
        }

        static void Fail(string msg) => throw new WorldValidationException(new[] { msg });

        // ------------------------------------------------------------------ adding a town

        /// <summary>
        /// Adds a town of <paramref name="population"/> people to <paramref name="nationId"/>, scaled from
        /// <paramref name="templateTownId"/> (default: the nation's town closest in population, or the world's when the
        /// nation has none yet). Connects it by road to the nation's two largest towns. Returns the new town.
        /// </summary>
        public static TownDefinition AddTown(WorldDefinition d, string nationId, int population, string name = null, string templateTownId = null)
        {
            if (population < MinPopulation) Fail("A new town needs at least " + MinPopulation + " people.");
            if (d.Towns == null || d.Towns.Count == 0) Fail("The world has no town to copy from.");
            if (string.IsNullOrEmpty(nationId)) nationId = NationOf(d, d.Towns[0]);
            if (nationId != null && FindNation(d, nationId) == null) Fail("Unknown nation '" + nationId + "'.");

            var own = d.Towns.Where(t => NationOf(d, t) == nationId).ToList();
            var template = !string.IsNullOrEmpty(templateTownId) ? d.Towns.Find(t => t.Id == templateTownId) : Closest(own.Count > 0 ? own : d.Towns, population);
            if (template == null) Fail("Unknown template town '" + templateTownId + "'.");
            if (Pop(template) <= 0) Fail("Template town '" + template.Id + "' has no people.");

            var t2 = ScaleTown(d, template, population, name, nationId);
            d.Towns.Add(t2);

            // roads to the nation's largest towns, at the template's own typical distances
            var dists = (d.Routes ?? new List<RouteDefinition>()).Where(r => !r.Sea && (r.From == template.Id || r.To == template.Id)).Select(r => r.DistanceKm).OrderBy(x => x).ToList();
            var targets = own.OrderByDescending(Pop).Take(2).ToList();
            if (d.Routes == null) d.Routes = new List<RouteDefinition>();
            for (int i = 0; i < targets.Count; i++)
                d.Routes.Add(new RouteDefinition { From = targets[i].Id, To = t2.Id, DistanceKm = dists.Count > 0 ? dists[Math.Min(i, dists.Count - 1)] : 50 });

            // a port copies its template's sea lane (to the same far port), so its ships have somewhere to sail
            var lane = (d.Routes).FirstOrDefault(r => r.Sea && (r.From == template.Id || r.To == template.Id));
            if (lane != null)
            {
                string other = lane.From == template.Id ? lane.To : lane.From;
                d.Routes.Add(new RouteDefinition { From = other, To = t2.Id, DistanceKm = lane.DistanceKm, Sea = true });
            }

            // the template's carriers, scaled (at least one, so the town trades from the first day)
            double k = (double)population / Pop(template);
            if (d.Traders == null) d.Traders = new List<TraderDefinition>();
            var traderIds = new HashSet<string>(d.Traders.Select(x => x.Id));
            foreach (var tr in d.Traders.Where(x => x.Home == template.Id).ToList())
            {
                if (tr.Sea && lane == null) continue;
                var c = Clone(tr);
                c.Id = Slug(t2.Id + "-" + Suffix(tr.Id, template.Id), traderIds); traderIds.Add(c.Id);
                c.Name = Rename(tr.Name, template.Name, t2.Name);
                c.Home = t2.Id;
                c.Count = Math.Max(1, (int)Math.Round(Math.Max(1, tr.Count) * k));
                var parts = (tr.Owner ?? "").Split(':');
                c.Owner = t2.Id + ":" + (parts.Length == 2 && t2.Households.Exists(h => h.Id == parts[1]) ? parts[1] : RichestId(t2));
                d.Traders.Add(c);
            }
            return t2;
        }

        static TownDefinition Closest(List<TownDefinition> towns, int population)
            => towns.Where(t => Pop(t) > 0).OrderBy(t => Math.Abs(Math.Log((double)Pop(t) / population))).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault();

        static string RichestId(TownDefinition t)
            => t.Households.OrderByDescending(h => h.Population > 0 ? h.Cash / h.Population : 0).First().Id;

        /// <summary>The part of a template id after its town's prefix ("mb-farm" in Millbrook gives "farm").</summary>
        static string Suffix(string id, string templateTownId)
        {
            if (string.IsNullOrEmpty(id)) return "x";
            if (id.StartsWith(templateTownId + "-", StringComparison.Ordinal)) return id.Substring(templateTownId.Length + 1);
            int dash = id.IndexOf('-');
            return dash > 0 && dash <= 4 ? id.Substring(dash + 1) : id;
        }

        static string Rename(string name, string oldTown, string newTown)
        {
            if (string.IsNullOrEmpty(name)) return newTown;
            if (!string.IsNullOrEmpty(oldTown) && name.Contains(oldTown)) return name.Replace(oldTown, newTown);
            return newTown + " " + name;
        }

        /// <summary>A scaled copy of <paramref name="template"/> with <paramref name="population"/> people. Not added to the world.</summary>
        public static TownDefinition ScaleTown(WorldDefinition d, TownDefinition template, int population, string name, string nationId)
        {
            int tpop = Pop(template);
            double k = (double)population / tpop;
            var t = Clone(template);
            var townIds = new HashSet<string>(d.Towns.Select(x => x.Id));
            if (string.IsNullOrWhiteSpace(name)) { int n = 2; do name = (template.Name ?? template.Id) + " " + Roman(n++); while (d.Towns.Exists(x => x.Name == name)); }
            t.Name = name.Trim();
            t.Id = Slug(t.Name, townIds);
            // towns of the legacy single nation (no id) carry no nation field
            t.Nation = d.Nation != null && string.IsNullOrEmpty(d.Nation.Id) && nationId == "nation" ? null : nationId;

            // strata: same shares of people, workers and cash a head
            foreach (var h in t.Households)
            {
                double share = h.Population > 0 ? (double)h.Workforce / h.Population : 0;
                h.Population = (int)Math.Round(h.Population * k);
                h.Workforce = Math.Min(h.Population, (int)Math.Round(h.Population * share));
                h.Cash = Scale(h.Cash, k);
            }
            int diff = population - t.Households.Sum(h => h.Population);
            if (diff != 0)
            {
                var big = t.Households.OrderByDescending(h => h.Population).First();
                double share = big.Population > 0 ? (double)big.Workforce / big.Population : 0;
                big.Population = Math.Max(0, big.Population + diff);
                big.Workforce = Math.Min(big.Population, (int)Math.Round(big.Population * share));
            }

            // firms: the same number per head; a kind too small for this town is left to start-ups
            var firmIds = new HashSet<string>(d.Towns.SelectMany(x => x.Firms ?? new List<FirmDefinition>()).Select(f => f.Id));
            var firms = new List<FirmDefinition>();
            foreach (var f in t.Firms ?? new List<FirmDefinition>())
            {
                int count = (int)Math.Round(Math.Max(1, f.Count) * k);
                if (count < 1) continue;
                f.Count = count;
                f.Id = Slug(t.Id + "-" + Suffix(f.Id, template.Id), firmIds); firmIds.Add(f.Id);
                f.Name = Rename(f.Name, template.Name, t.Name);
                firms.Add(f);
            }
            if (firms.Count == 0 && (t.Firms?.Count ?? 0) > 0)
            {
                var f = t.Firms.OrderByDescending(x => (long)Math.Max(1, x.Count) * Math.Max(x.Workers, x.MaxWorkers)).First();
                f.Count = 1; f.Id = Slug(t.Id + "-" + Suffix(f.Id, template.Id), firmIds); f.Name = Rename(f.Name, template.Name, t.Name);
                firms.Add(f);
            }
            // never more opening jobs than workers
            int workforce = t.Households.Sum(h => h.Workforce);
            long jobs = firms.Sum(f => (long)f.Count * Math.Max(f.Workers, f.MaxWorkers));
            if (jobs > workforce && jobs > 0)
                foreach (var f in firms)
                {
                    if (f.Workers > 0) f.Workers = Math.Max(1, (int)(f.Workers * workforce / jobs));
                    if (f.MaxWorkers > 0) f.MaxWorkers = Math.Max(f.Workers, (int)(f.MaxWorkers * workforce / jobs));
                }
            t.Firms = firms;

            // money and stock in proportion
            t.Treasury = Scale(template.Treasury, k);
            if (t.Market == null) t.Market = new MarketDefinition();
            t.Market.Cash = Scale(t.Market.Cash, k);
            if (t.Market.Stock != null) foreach (var key in t.Market.Stock.Keys.ToList()) t.Market.Stock[key] = Scale(t.Market.Stock[key], k);
            return t;
        }

        static string Roman(int n)
        {
            string[] r = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };
            return n < r.Length ? r[n] : n.ToString();
        }

        // ------------------------------------------------------------------ adding a nation

        /// <summary>
        /// Adds a nation called <paramref name="name"/> with one town per entry of <paramref name="towns"/>. It copies
        /// <paramref name="templateNationId"/> (default: the most populous nation): tax share, tariff, borders, bank rate
        /// and army are the same; treasury, reserve, bank capital and army cash scale with population. Each town is a
        /// scaled copy of the template nation's town closest in size. The first town is joined by road to the largest
        /// town of another nation. Returns the new nation.
        /// </summary>
        public static NationDefinition AddNation(WorldDefinition d, string name, IList<TownSpec> towns, string templateNationId = null)
        {
            if (string.IsNullOrWhiteSpace(name)) Fail("A new nation needs a name.");
            if (towns == null || towns.Count == 0) Fail("A new nation needs at least one town.");
            foreach (var s in towns) if (s == null || s.Population < MinPopulation) Fail("Each town needs at least " + MinPopulation + " people.");
            if (d.Towns == null || d.Towns.Count == 0) Fail("The world has no town to copy from.");

            var all = AllNations(d);
            NationDefinition tn = !string.IsNullOrEmpty(templateNationId) ? FindNation(d, templateNationId)
                : all.OrderByDescending(n => d.Towns.Where(t => NationOf(d, t) == IdOf(n)).Sum(Pop)).FirstOrDefault();
            if (!string.IsNullOrEmpty(templateNationId) && tn == null) Fail("Unknown template nation '" + templateNationId + "'.");
            var tTowns = tn != null ? d.Towns.Where(t => NationOf(d, t) == IdOf(tn)).ToList() : d.Towns.ToList();
            if (tTowns.Count == 0) tTowns = d.Towns.ToList();
            int tPop = Math.Max(1, tTowns.Sum(Pop));
            int newPop = towns.Sum(s => s.Population);
            double k = (double)newPop / tPop;

            var n2 = tn != null ? Clone(tn) : new NationDefinition { TaxShareBp = 2000 };
            n2.Name = name.Trim();
            n2.Id = Slug(n2.Name, all.Select(IdOf).Concat(d.Towns.Select(t => t.Id)).ToList());
            n2.Treasury = Scale(n2.Treasury, k);
            n2.Reserve = Scale(n2.Reserve, k);
            if (d.Nations == null) d.Nations = new List<NationDefinition>();
            d.Nations.Add(n2);

            // the bank and army are filled in once the towns exist
            var bank = n2.Bank; var army = n2.Army;
            n2.Bank = null; n2.Army = null;

            // the largest town of the world outside the new nation, for the border road
            var neighbour = d.Towns.OrderByDescending(Pop).FirstOrDefault();
            var cross = (d.Routes ?? new List<RouteDefinition>()).Where(r => !r.Sea && NationOf(d, d.Towns.Find(t => t.Id == r.From) ?? new TownDefinition()) != NationOf(d, d.Towns.Find(t => t.Id == r.To) ?? new TownDefinition())).Select(r => r.DistanceKm).ToList();

            var made = new List<TownDefinition>();
            foreach (var s in towns)
            {
                var template = Closest(tTowns, s.Population);
                made.Add(AddTown(d, n2.Id, s.Population, string.IsNullOrWhiteSpace(s.Name) ? n2.Name + (made.Count == 0 ? "" : " " + Roman(made.Count + 1)) : s.Name, template.Id));
            }
            if (neighbour != null)
                d.Routes.Add(new RouteDefinition { From = neighbour.Id, To = made[0].Id, DistanceKm = cross.Count > 0 ? (int)Math.Round(cross.Average()) : 150 });

            var capital = made.OrderByDescending(Pop).First();
            if (bank != null)
            {
                bank.Name = n2.Name + " Bank";
                bank.Cash = Scale(bank.Cash, k);
                var parts = (bank.Owner ?? "").Split(':');
                bank.Owner = capital.Id + ":" + (parts.Length == 2 && capital.Households.Exists(h => h.Id == parts[1]) ? parts[1] : RichestId(capital));
                n2.Bank = bank;
            }
            if (army != null)
            {
                army.Name = n2.Name + " Army";
                army.Home = capital.Id;
                army.Cash = Scale(army.Cash, k);
                n2.Army = army;
            }
            return n2;
        }

        // ------------------------------------------------------------------ removing

        /// <summary>
        /// Removes a town and everything that refers to it: its routes, its carriers, events aimed at it, and the army
        /// base or bank owner that pointed there. A nation that loses its last town goes with it. The world must keep
        /// at least one town.
        /// </summary>
        public static void RemoveTown(WorldDefinition d, string townId)
        {
            var t = d.Towns?.Find(x => x.Id == townId);
            if (t == null) Fail("Unknown town '" + townId + "'.");
            if (d.Towns.Count == 1) Fail("The world must keep at least one town.");
            string nation = NationOf(d, t);
            d.Towns.Remove(t);
            d.Routes?.RemoveAll(r => r.From == townId || r.To == townId);
            d.Traders?.RemoveAll(r => r.Home == townId);
            foreach (var tr in d.Traders ?? new List<TraderDefinition>())
                if ((tr.Owner ?? "").Split(':')[0] == townId) tr.Owner = tr.Home + ":town";
            // a ship whose home lost its last sea lane is laid up
            d.Traders?.RemoveAll(tr => tr.Sea && !(d.Routes ?? new List<RouteDefinition>()).Exists(r => r.Sea && (r.From == tr.Home || r.To == tr.Home)));
            d.Events?.RemoveAll(e => e.Town == townId || (e.Type == "closeRoute" && (e.From == townId || e.To == townId))
                || (e.Type == "closeRoute" && !(d.Routes ?? new List<RouteDefinition>()).Exists(r => (r.From == e.From && r.To == e.To) || (r.From == e.To && r.To == e.From))));
            foreach (var n in AllNations(d))
            {
                if (n.Army != null && n.Army.Home == townId) n.Army.Home = null;
                if (n.Bank != null && (n.Bank.Owner ?? "").Split(':')[0] == townId)
                {
                    var heir = d.Towns.Where(x => NationOf(d, x) == IdOf(n)).OrderByDescending(Pop).FirstOrDefault();
                    n.Bank.Owner = heir != null ? heir.Id + ":" + RichestId(heir) : null;
                }
            }
            if (nation != null && !d.Towns.Exists(x => NationOf(d, x) == nation)) RemoveNationOnly(d, nation);
        }

        /// <summary>Removes a nation, all its towns and everything that refers to either (routes, carriers, wars, embargoes and other events).</summary>
        public static void RemoveNation(WorldDefinition d, string nationId)
        {
            var n = FindNation(d, nationId);
            if (n == null) Fail("Unknown nation '" + nationId + "'.");
            var mine = d.Towns.Where(t => NationOf(d, t) == nationId).ToList();
            if (mine.Count == d.Towns.Count) Fail("The world must keep at least one town: add another nation first.");
            foreach (var t in mine) RemoveTown(d, t.Id); // the last one takes the nation too
            RemoveNationOnly(d, nationId);
        }

        static void RemoveNationOnly(WorldDefinition d, string nationId)
        {
            var n = FindNation(d, nationId);
            if (n != null) { if (n == d.Nation) d.Nation = null; else d.Nations.Remove(n); }
            string[] between = { "war", "peace", "blockade", "embargo" };
            d.Events?.RemoveAll(e => e.Nation == nationId || (Array.IndexOf(between, e.Type) >= 0 && (e.From == nationId || e.To == nationId)));
        }

        /// <summary>Throws <see cref="WorldValidationException"/> if the definition does not validate.</summary>
        public static void Check(WorldDefinition d)
        {
            var errors = WorldJson.Validate(d);
            if (errors.Count > 0) throw new WorldValidationException(errors);
        }
    }
}
