using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>One thing that happened in a followed person's life.</summary>
    public sealed class LifeEvent { public int Day; public string Kind, Text; }

    /// <summary>
    /// Follows one person through their days: work, marriage, children, schooling, moves, businesses, hard times and death.
    /// It only looks; following somebody never changes what happens to them.
    /// </summary>
    public sealed class LifeWatch
    {
        readonly World world;
        sealed class Seen { public Firm Employer; public bool Army, Graduate, DroppedOut; public int Years; }
        readonly Dictionary<Person, Seen> before = new Dictionary<Person, Seen>();
        readonly Dictionary<string, string> firms = new Dictionary<string, string>();
        Home home; bool ownsHome;
        Family family; Town town; Person partner; long markWealth; bool hungry, over; int jobless;

        internal LifeWatch(World w, Person p)
        {
            world = w; Person = p; town = p.Family.Town; partner = p.Partner; hungry = p.HungerBp > 2500;
            Settle(p.Family);
        }

        public Person Person { get; }
        /// <summary>The person's family now (their last one, if they have died).</summary>
        public Family Family => family;
        public List<LifeEvent> Story { get; } = new List<LifeEvent>();
        /// <summary>Businesses the family owns or part-owns today.</summary>
        public IEnumerable<Firm> Owned() { foreach (var t in world.Towns) foreach (var f in t.Firms) if (world.Owns(family, f)) yield return f; }

        static Seen Look(Person p) => new Seen { Employer = p.Employer, Army = p.Soldier, Years = p.AgeYears, Graduate = p.Graduate, DroppedOut = p.DroppedOut };
        void Note(string kind, string text) => Story.Add(new LifeEvent { Day = world.Day, Kind = kind, Text = text });
        void Settle(Family f)
        {
            family = f; markWealth = Math.Max(1, f.Wealth);
            foreach (var m in f.members) if (!before.ContainsKey(m)) before[m] = Look(m);
            home = f.Home; ownsHome = home != null && home.Owner == f;
            firms.Clear(); foreach (var x in Owned()) firms[x.Id] = x.Name;
        }

        internal void Update()
        {
            if (over) return;
            int adult = world.Settings.AdultAge, retire = world.Settings.RetirementAge;
            if (Person.Partner != partner)
            {
                if (Person.Partner != null) { Note("family", Person.FirstName + " and " + Person.Partner.FirstName + " moved in together."); before[Person.Partner] = Look(Person.Partner); }
                partner = Person.Partner;
            }
            if (Person.Alive && Person.Family != family)
            {
                if (partner == null) Note("home", Person.FirstName + " left home and set up on their own.");
                var left = family; Settle(Person.Family);
                foreach (var p in before.Keys.ToList()) if (p.Family == left) before.Remove(p); // the old household carries on without them
            }
            if (family.Town != town) { Note("moved", "The family moved from " + town.Name + " to " + family.Town.Name + (family.Refugee ? ", fleeing the fighting." : ".")); town = family.Town; }
            foreach (var p in before.Keys.ToList())
            {
                var was = before[p];
                if (!p.Alive)
                {
                    Note("died", p.FirstName + " died aged " + p.AgeYears + (p.HungerBp > 3000 ? ", after going hungry." : ".")); before.Remove(p);
                    if (p == Person) { over = true; return; }
                    continue;
                }
                if (p.Family != family) { Note("family", p.FirstName + " left for a home of their own."); before.Remove(p); continue; }
                if (p.Employer != was.Employer)
                {
                    if (p.Employer != null) Note("work", p.FirstName + (was.Employer == null ? " found work at " : " took a better-paid job at ") + p.Employer.Name + ", for " + world.Money(world.PayPerDay(p)) + " a day.");
                    else if (p.AgeYears >= retire && was.Years < retire) Note("work", p.FirstName + " retired.");
                    else if (!p.Soldier) Note("work", p.FirstName + (was.Employer.Open ? " no longer works at " + was.Employer.Name + "." : " lost the job when " + was.Employer.Name + " closed (" + was.Employer.ClosedReason + ")."));
                    was.Employer = p.Employer;
                }
                if (p.Soldier != was.Army) { Note("war", p.FirstName + (p.Soldier ? " was called up into the army." : " came home from the army.")); was.Army = p.Soldier; }
                if (p.Graduate && !was.Graduate) { Note("school", p.FirstName + " graduated from college."); was.Graduate = true; }
                if (p.DroppedOut && !was.DroppedOut) { Note("school", p.FirstName + " left college: the family could not pay for it."); was.DroppedOut = true; }
                if (p.AgeYears != was.Years)
                {
                    if (p.AgeYears == world.Settings.SchoolStartAge) Note("school", p.FirstName + " started school.");
                    else if (p.AgeYears == adult) Note("school", p.FirstName + (p.Student ? " came of age and went to college." : " came of age."));
                    was.Years = p.AgeYears;
                }
            }
            foreach (var m in family.members) if (!before.ContainsKey(m)) { Note("family", m.AgeDays < 30 ? m.FirstName + " was born." : m.FirstName + " joined the household."); before[m] = Look(m); }
            if (world.HousingOn)
            {
                bool owns = family.Home != null && family.Home.Owner == family;
                if (family.Home == null && home != null) Note("home", family.evictedDay == world.Day ? "The family lost its home: " + (ownsHome ? "the bank took it." : "it could not pay the rent.") : "The family gave up its home.");
                else if (family.Home != null && owns && !ownsHome) Note("home", "The family bought a home" + (family.Home.Loan != null ? ", with " + world.Money(family.Home.Loan.Principal) + " borrowed." : "."));
                else if (family.Home != home && family.Home != null) Note("home", owns ? "The family moved into a home it owns." : "The family moved into a rented home, for " + world.Money(family.Home.Rent) + " a month.");
                else if (ownsHome && !owns) Note("home", "The family sold its home and stayed on as tenants.");
                home = family.Home; ownsHome = owns;
            }
            if (world.Day % 7 != 0) return;
            var now = Owned().ToDictionary(f => f.Id, f => f.Name);
            foreach (var f in now) if (!firms.ContainsKey(f.Key)) { firms[f.Key] = f.Value; Note("business", "The family is now in business: " + f.Value + "."); }
            foreach (var f in firms.Where(x => !now.ContainsKey(x.Key)).ToList())
            {
                firms.Remove(f.Key); var shut = world.ClosedFirms.LastOrDefault(x => x.Id == f.Key);
                Note("business", shut == null ? "The family no longer owns " + f.Value + "." : "Their business " + f.Value + " closed (" + shut.ClosedReason + ").");
            }
            long w = family.Wealth;
            if (w > markWealth * 2 && w > 30 * Math.Max(1, family.ExpectedIncome)) { Note("money", "Savings have doubled to " + world.Money(w) + "."); markWealth = w; }
            else if (w * 2 < markWealth) { Note("money", "Savings have halved to " + world.Money(w) + "."); markWealth = Math.Max(1, w); }
            bool hungryNow = Person.HungerBp > (hungry ? 1000 : 2500);
            if (hungryNow != hungry) { hungry = hungryNow; Note("hunger", hungry ? "The family is going short of essentials." : "The family has enough to live on again."); }
            jobless = Person.WantsWork && Person.AgeYears >= adult && Person.Employer == null && !Person.Soldier ? jobless + 7 : 0;
            if (jobless == 91) Note("work", Person.FirstName + " has been out of work for three months.");
        }
    }

    public sealed partial class World
    {
        readonly List<LifeWatch> watches = new List<LifeWatch>();
        /// <summary>People being followed (see <see cref="Follow"/>).</summary>
        public IReadOnlyList<LifeWatch> Watches => watches;

        /// <summary>Starts keeping a person's life story from today on.</summary>
        public LifeWatch Follow(Person p)
        {
            if (p == null || !p.Alive) throw new ArgumentException("Only a living person can be followed.");
            var old = watches.Find(x => x.Person == p); if (old != null) return old;
            var w = new LifeWatch(this, p); watches.Add(w); return w;
        }
        public void Unfollow(LifeWatch w) => watches.Remove(w);

        /// <summary>A living person by number, or null.</summary>
        public Person FindPerson(int id) { foreach (var p in People) if (p.Id == id) return p; return null; }
        /// <summary>What a person earns in a day at their job, before tax.</summary>
        public long PayPerDay(Person p) => p.Employer == null ? 0 : DailyPay(p.Employer, p);
        /// <summary>Whether a family owns a firm, alone or with others.</summary>
        public bool Owns(Family fam, Firm f) => fam != null && (f.Owner == fam || f.partners.Exists(s => s.Family == fam));
    }

    /// <summary>Names for people and families, read off each one's number, so they cost nothing and never change the simulation.</summary>
    static class Names
    {
        static readonly string[] Women = { "Ada", "Alma", "Anya", "Asha", "Bea", "Cara", "Clara", "Dalia", "Dora", "Edie", "Elena", "Elsa", "Emi", "Esme", "Fern", "Freya", "Greta", "Hana", "Hazel", "Ida", "Ines", "Iris", "Ivy", "Joan", "June", "Kaya", "Lena", "Leila", "Lucia", "Mabel", "Mae", "Maya", "Mina", "Mira", "Nadia", "Nell", "Noor", "Nora", "Olive", "Opal", "Petra", "Priya", "Rosa", "Ruth", "Sana", "Selma", "Sofia", "Tess", "Thea", "Vera", "Wren", "Yara", "Zadie", "Zora" };
        static readonly string[] Men = { "Abel", "Amir", "Arlo", "Asa", "Basil", "Ben", "Boris", "Caleb", "Cyrus", "Dario", "Elias", "Emil", "Ezra", "Felix", "Finn", "Gus", "Hamid", "Hugo", "Idris", "Igor", "Ivan", "Jonas", "Jude", "Kai", "Karim", "Leo", "Levi", "Luca", "Magnus", "Marco", "Milo", "Musa", "Nico", "Noah", "Omar", "Oren", "Oscar", "Otto", "Pavel", "Ravi", "Remy", "Reuben", "Sami", "Silas", "Soren", "Theo", "Tomas", "Uri", "Victor", "Walt", "Yusuf", "Zane" };
        static readonly string[] Families = { "Abbott", "Alder", "Amari", "Archer", "Ashby", "Baker", "Banerjee", "Barros", "Beck", "Birch", "Bloom", "Brandt", "Calder", "Castro", "Chandra", "Cho", "Cole", "Crane", "Dahl", "Dane", "Diaz", "Drake", "Dunn", "Eaton", "Egan", "Ellis", "Farah", "Fenn", "Fischer", "Flint", "Ford", "Frost", "Garza", "Gale", "Grant", "Gray", "Haddad", "Hale", "Hart", "Hayes", "Holm", "Holt", "Ito", "Jansen", "Jarvis", "Kane", "Keller", "Khan", "Kim", "Lane", "Lark", "Lind", "Lowe", "Maddox", "Marsh", "Mendez", "Mercer", "Moss", "Nakamura", "Nash", "North", "Novak", "Oakes", "Okafor", "Osei", "Palmer", "Park", "Petrov", "Pike", "Quill", "Rahman", "Reed", "Reyes", "Rowe", "Saito", "Sato", "Shaw", "Silva", "Singh", "Sloan", "Stone", "Suzuki", "Tate", "Thorne", "Tran", "Underhill", "Vance", "Vega", "Wade", "Ward", "Webb", "Wells", "West", "Wolfe", "Yates", "Young", "Zeller", "Zhou" };
        static uint Mix(uint h) { h = (h ^ (h >> 16)) * 2246822519u; h = (h ^ (h >> 13)) * 3266489917u; return h ^ (h >> 16); }
        internal static string First(Person p) { var l = p.Sex == Sex.Female ? Women : Men; return l[Mix((uint)p.Id * 2654435761u) % (uint)l.Length]; }
        internal static string Surname(int number) => Families[Mix((uint)number * 2654435761u + 77) % (uint)Families.Length];
    }
}
