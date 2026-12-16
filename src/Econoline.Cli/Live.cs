using System;
using System.Collections.Generic;
using System.Linq;
using Econoline;

namespace Econoline.Cli
{
    /// <summary>
    /// One world being played live in the Studio. The page asks for days and sends orders; nothing moves between requests.
    /// Every order is remembered with its day, so the run can be repeated exactly as an ordinary report.
    /// </summary>
    public sealed class LiveSession
    {
        static int counter;
        readonly World world; int newsSent;
        public string Id { get; } = "live" + System.Threading.Interlocked.Increment(ref counter);
        /// <summary>Last use, for dropping the oldest session.</summary>
        public DateTime Used { get; private set; } = DateTime.UtcNow;

        public LiveSession(WorldDefinition d, ulong? seed)
        {
            world = World.FromDefinition(d ?? throw new ArgumentException("No world given."), seed);
            world.KeepHistory = false;
        }

        double Major => Math.Max(1, world.Definition.Currency.MinorPerMajor);
        double M(long minor) => Math.Round(minor / Major, 2);

        public sealed class Request
        {
            public string Id { get; set; }
            public WorldDefinition World { get; set; }
            public ulong? Seed { get; set; }
            public int Days { get; set; } = 1;
            public EventDefinition Event { get; set; }
            public GoalDefinition Goal { get; set; }
            public int Person { get; set; }
            public bool Stop { get; set; }
            public string Town { get; set; }
            public string Name { get; set; }
            /// <summary>For finding people: any, jobless, owner, rich, poor, soldier or student.</summary>
            public string Kind { get; set; }
        }

        public object Handle(string action, Request q)
        {
            lock (this)
            {
                Used = DateTime.UtcNow;
                switch (action)
                {
                    case "start": return new { id = Id, map = Map(), state = State(new List<object> { Row() }) };
                    case "step":
                        var rows = new List<object>(); int n = Math.Max(1, Math.Min(90, q.Days));
                        for (int i = 0; i < n; i++) { world.StepDay(); rows.Add(Row()); }
                        return State(rows);
                    case "order": world.Enact(q.Event ?? throw new ArgumentException("No event given.")); return State(new List<object>());
                    case "goal": world.AddGoal(q.Goal ?? throw new ArgumentException("No goal given.")); return State(new List<object>());
                    case "follow":
                        if (q.Stop) { var w = world.Watches.FirstOrDefault(x => x.Person.Id == q.Person); if (w != null) world.Unfollow(w); }
                        else
                        {
                            if (world.Watches.Count >= 6) throw new ArgumentException("You can follow six people at once. Stop following one first.");
                            world.Follow(world.FindPerson(q.Person) ?? throw new ArgumentException("That person is no longer alive."));
                        }
                        return State(new List<object>());
                    case "find": return new { people = Find(q) };
                    default: throw new ArgumentException("Unknown live action '" + action + "'.");
                }
            }
        }

        /// <summary>What never changes during a run: places, roads and the lists the order form offers.</summary>
        object Map() => new
        {
            name = world.Definition.Name,
            startYear = world.Definition.StartYear,
            currency = world.Definition.Currency,
            measures = world.Measures.Select(m => m.Name), info = world.Measures.Select(m => new { name = m.Name, module = m.Module, title = m.Title, unit = m.Unit, note = m.Note }), housing = world.HousingOn, politics = world.PoliticsOn, currencies = world.CurrenciesOn, knowledge = world.KnowledgeOn,
            nations = world.Nations.Select(n => new { id = n.Id, name = n.Name }),
            towns = world.Towns.Select(t => { var d = world.Definition.Towns.Find(x => x.Id == t.Id); return new { id = t.Id, name = t.Name, x = d?.X, y = d?.Y }; }),
            routes = world.Routes.Select(r => new { a = r.A.Id, b = r.B.Id, km = r.DistanceKm, sea = r.Sea }),
            goods = world.Goods.Select(g => new { id = g.Id, name = g.Name, price = M(g.BasePrice) }),
            recipes = world.Definition.Recipes.Select(r => r.Id),
            war = world.Settings.War.Enabled,
        };

        object Money(Currency c) => c == null ? null : new { name = c.Name, worth = Math.Round(world.ValueOf(c)), heldTo = c.PegTo?.Name };

        double[] Values(Tally t) => world.Measures.Select(m => Math.Round(t[m.Name], 2)).ToArray();

        /// <summary>Every measure this world has, for the world, each nation and each town, in <see cref="World.Measures"/> order.</summary>
        object Row() => new
        {
            day = world.Day,
            world = Values(world.TallyOf()),
            nations = world.Nations.Select(n => Values(world.TallyOf(n))).ToArray(), // worked out now: a later day must not change this row
            towns = world.Towns.Select(t => Values(world.TallyOf(t))).ToArray(),
        };

        object State(List<object> rows)
        {
            var fresh = world.News.Skip(newsSent).ToList(); newsSent = world.News.Count;
            return new
            {
                id = Id,
                day = world.Day,
                hash = world.Day % 30 == 0 ? world.StateHash() : null,
                rows,
                news = fresh.Select(x => new { day = x.Day, kind = x.Kind, town = x.Town, nation = x.Nation, text = x.Text, cause = x.Cause }),
                goals = world.Goals.Select(g => new { label = g.Label, kind = g.Definition.Kind, measure = g.Definition.Measure, nation = g.Definition.Nation, town = g.Definition.Town, min = g.Definition.Min, max = g.Definition.Max, until = g.Definition.Until, days = g.Definition.Days, status = g.Status.ToString().ToLowerInvariant(), value = Math.Round(g.Value, 2), streak = g.Streak, decided = g.DecidedDay }),
                orders = world.Enacted,
                nations = world.Nations.Select(n => new
                {
                    id = n.Id, tariffBp = n.TariffBp, openBorders = n.OpenBorders, rateBp = n.Bank?.PolicyRateBp, draftBp = n.DraftBp,
                    party = n.Government?.Name, runsItself = !n.PlayerRun, election = n.NextElectionDay, worries = world.PoliticsOn ? Worries(n) : null,
                    money = Money(world.CurrencyOf(n)),
                    atWarWith = world.Wars.Where(w => w.Active && w.Involves(n)).Select(w => (w.Attacker == n ? w.Defender : w.Attacker).Id),
                }),
                towns = world.Towns.Select(t => new
                {
                    id = t.Id, nation = t.Nation?.Id, occupiedBy = t.OccupiedBy?.Id, battle = t.BattleToday, besieged = t.Besieged,
                    incomeTaxBp = t.IncomeTaxBp, salesTaxBp = t.SalesTaxBp, minWage = M(t.MinWage), benefit = M(t.UnemploymentBenefit), pension = M(t.Pension), service = t.PublicMinutesPerHead, support = M(t.FamilySupport), propertyTaxBp = t.PropertyTaxBp, collegeFeeBp = t.CollegeFeeBp, researchSupportBp = t.ResearchSupportBp, rentCapBp = t.RentCapBp,
                }),
                closed = world.Routes.Select((r, i) => new { r, i }).Where(x => x.r.Closed(world.Day)).Select(x => x.i),
                carriers = world.Traders.Where(t => t.OnRoad && t.Destination != null).Select(t => new { from = t.Location.Id, to = t.Destination.Id, sea = t.Sea, part = Part(t), load = Load(t) }),
                armies = world.Nations.Where(n => n.Army != null && n.Army.Size > 0).Select(n => new { nation = n.Id, name = n.Army.Name, at = n.Army.Location.Id, to = n.Army.Target?.Id, size = n.Army.Size, marching = n.Army.Marching, battle = n.Army.InBattle }),
                lives = world.Watches.Select(Life),
            };
        }

        double Part(Trader t)
        {
            int km = t.SpeedKmPerDay; foreach (var r in world.Routes) if (r.Sea == t.Sea && r.Other(t.Location) == t.Destination) { km = r.DistanceKm; break; }
            int days = Math.Max(1, (km + t.SpeedKmPerDay - 1) / t.SpeedKmPerDay);
            return Math.Round(Math.Max(0, Math.Min(1, 1 - (double)t.DaysLeft / days)), 2);
        }
        string Load(Trader t)
        {
            Good most = null; long n = 0; foreach (var g in world.Goods) if (t.Cargo[g.Index] > n) { n = t.Cargo[g.Index]; most = g; }
            return most == null ? null : n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " " + most.Name.ToLowerInvariant();
        }

        /// <summary>The worries of a nation's voters, biggest first.</summary>
        static object Worries(Nation n)
        {
            var name = new[] { "jobs", "prices", "feeding the family", "housing", "taxes", "the war" }; int adults = n.Towns.Sum(t => t.Families.Sum(f => f.Members.Count(p => p.AgeYears >= 18)));
            return Enum.GetValues(typeof(Issue)).Cast<Issue>().Select(i => new { what = name[(int)i], pct = n.WorriedAbout(i) * 100 / Math.Max(1, adults) }).Where(x => x.pct >= 5).OrderByDescending(x => x.pct).Take(3);
        }

        string HomeOf(Family f)
        {
            if (!world.HousingOn) return null;
            var h = f.Home; if (h == null) return "no home of their own";
            int let = f.HomesOwned.Count(x => x != h); string more = let == 0 ? "" : let == 1 ? "; owns 1 more home" : "; owns " + let + " more homes";
            return (h.Owner == f ? "owns the home, worth " + world.Money(h.Town.HomePrice * h.QualityBp / 10000) + (h.Loan != null ? ", with " + world.Money(h.Loan.Principal) + " still to pay" : "") : h.Social ? "rents from the town" : "rents for " + world.Money(h.Rent) + " a month") + more;
        }

        string Work(Person p)
        {
            var s = world.Settings;
            if (p.Soldier) return "in the army";
            if (p.Employer != null) return p.Employer.Kind == FirmKind.Public ? "works in public service" : "works at " + p.Employer.Name;
            if (p.AgeYears < s.SchoolStartAge) return "at home";
            if (p.AgeYears < s.SchoolEndAge) return "at school";
            if (p.AgeYears >= s.RetirementAge) return "retired";
            return p.WantsWork ? "looking for work" : "keeps the home";
        }

        object Life(LifeWatch w)
        {
            var p = w.Person; var f = w.Family;
            return new
            {
                id = p.Id, name = p.FirstName + " " + f.Surname, age = p.AgeYears, alive = p.Alive, work = p.Alive ? Work(p) : "died", town = f.Town.Id, town_name = f.Town.Name,
                cls = f.Class, savings = M(f.Wealth), income = M(f.ExpectedIncome), hunger = p.HungerBp / 100, home = HomeOf(f), studies = p.Student, degree = p.Graduate, approves = world.PoliticsOn ? f.ApprovalBp / 100 : -1,
                family = f.Members.Where(x => x != p).Select(x => new { id = x.Id, name = x.FirstName, age = x.AgeYears, partner = x == p.Partner, work = Work(x) }),
                firms = w.Owned().Select(x => x.Name + " (" + x.Workers.Count + (x.Workers.Count == 1 ? " worker" : " workers") + (x.Partners.Count > 0 ? ", " + world.ShareBp(w.Family, x) / 100 + "% share)" : ")")),
                story = w.Story.Skip(Math.Max(0, w.Story.Count - 60)).Select(x => new { day = x.Day, kind = x.Kind, text = x.Text }),
            };
        }

        /// <summary>A few people matching a description, spread evenly over everyone who fits.</summary>
        List<object> Find(Request q)
        {
            int adult = world.Settings.AdultAge; string name = q.Name?.Trim();
            var owners = new HashSet<Family>(); if (q.Kind == "owner") foreach (var t in world.Towns) foreach (var f in t.Firms) { if (f.Owner != null) owners.Add(f.Owner); foreach (var s in f.Partners) owners.Add(s.Family); }
            var fits = new List<Person>();
            foreach (var t in world.Towns)
            {
                if (!string.IsNullOrEmpty(q.Town) && t.Id != q.Town) continue;
                var fams = t.Families.ToList();
                if (q.Kind == "rich" || q.Kind == "poor") { fams = fams.Where(f => f.Size > 0).OrderBy(f => f.Wealth / f.Size).ThenBy(f => f.Id, StringComparer.Ordinal).ToList(); int cut = Math.Max(1, fams.Count / 20); fams = q.Kind == "rich" ? fams.Skip(fams.Count - cut).ToList() : fams.Take(cut).ToList(); }
                foreach (var f in fams)
                    foreach (var p in f.Members)
                    {
                        if (q.Kind == "student" ? !p.Student && (p.AgeYears < world.Settings.SchoolStartAge || p.AgeYears >= adult) : p.AgeYears < adult) continue;
                        if (q.Kind == "jobless" && (p.Employer != null || !p.WantsWork || p.Soldier || p.AgeYears >= world.Settings.RetirementAge)) continue;
                        if (q.Kind == "soldier" && !p.Soldier) continue;
                        if (q.Kind == "owner" && !owners.Contains(f)) continue;
                        if (!string.IsNullOrEmpty(name) && (p.FirstName + " " + f.Surname).IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        fits.Add(p);
                    }
            }
            int want = 12; var pick = new List<object>(); double step = Math.Max(1, fits.Count / (double)want);
            for (double i = 0; i < fits.Count && pick.Count < want; i += step)
            {
                var p = fits[(int)i]; var f = p.Family;
                pick.Add(new { id = p.Id, name = p.FirstName + " " + f.Surname, age = p.AgeYears, town = f.Town.Name, work = Work(p), family = f.Size, savings = M(f.Wealth), cls = f.Class });
            }
            return pick;
        }
    }
}
