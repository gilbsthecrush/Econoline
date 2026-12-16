using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>
    /// A place's totals on one day (a town, a nation or the whole world), and the measures worked out from them.
    /// Cheap enough to take every day; goals and the live Studio use it.
    /// </summary>
    public sealed class Tally
    {
        internal double people, workforce, unemployed, cpi, inflation, wage, need, unmet, wealth, output, firms, debt, treasury, soldiers, major = 1;
        /// <summary>Every measure a goal or a chart can use.</summary>
        public static readonly string[] Names;
        /// <summary>What each measure is called, its unit and which module it belongs to (null: always there).</summary>
        public static readonly IReadOnlyList<MeasureInfo> All = new[]
        {
            new MeasureInfo("population", null, "People", "", "Living here today"),
            new MeasureInfo("unemployment", null, "Unemployment", "%", "Share of the workforce without a job"),
            new MeasureInfo("inflation", null, "Inflation", "%", "Consumer prices against a year earlier"),
            new MeasureInfo("cpi", null, "Consumer prices", "", "Opening level = 100"),
            new MeasureInfo("wage", null, "Hourly pay", "", "Average offer"),
            new MeasureInfo("unmet", null, "Needs going unmet", "%", "Share of what people need that went unbought"),
            new MeasureInfo("wealthPerHead", null, "Savings per person", "", "Cash and bank deposits"),
            new MeasureInfo("outputPerHead", null, "Output per person", "", "Daily production at opening prices"),
            new MeasureInfo("firms", null, "Firms in business", "", "Open firms and shops"),
            new MeasureInfo("treasury", null, "Public purse", "", "Nation and town treasuries"),
            new MeasureInfo("publicDebt", null, "Public debt", "", "Owed to the bank"),
            new MeasureInfo("soldiers", null, "Soldiers", "", "Under arms"),
            new MeasureInfo("rent", "Housing", "Rent", "", "Monthly, for an average home, as new tenants agree to it"),
            new MeasureInfo("homePrice", "Housing", "Price of a home", "", "What an average home sells for"),
            new MeasureInfo("owners", "Housing", "Home owners", "%", "Households that own the home they live in"),
            new MeasureInfo("homeless", "Housing", "Without a home", "%", "Share of people"),
            new MeasureInfo("emptyHomes", "Housing", "Empty homes", "%", "Homes standing empty and to let"),
            new MeasureInfo("householdDebt", "Housing", "Household debt per person", "", "Mortgages and personal loans"),
            new MeasureInfo("knowHow", "Knowledge", "How well businesses work", "", "Output from the same people and machines; 100 at the start"),
            new MeasureInfo("graduates", "Knowledge", "Graduates", "%", "Share of adults with a degree"),
            new MeasureInfo("schools", "Knowledge", "School staffing", "%", "Teachers against what the children need"),
            new MeasureInfo("businessOwners", "Ownership", "Families with a share in a business", "%", "Alone or with partners"),
            new MeasureInfo("sharedJobs", "Ownership", "Jobs in shared businesses", "%", "Working for a business that several families own"),
            new MeasureInfo("exchangeRate", "Currencies", "Value of the currency", "", "Against the other currencies, averaged over about a week; 100 on day 0"),
            new MeasureInfo("approval", "Politics", "Approval of the government", "%", "Share of adults"),
        };
        internal double approval;
        internal double stakes, sharedJobs, exchange, knowHow, graduates, schools;
        /// <summary>Puts every sum of money into other money.</summary>
        internal Tally Times(double rate) { wage *= rate; wealth *= rate; treasury *= rate; debt *= rate; rent *= rate; homePrice *= rate; hhDebt *= rate; return this; }
        static Tally() { Names = new string[All.Count]; for (int i = 0; i < Names.Length; i++) Names[i] = All[i].Name; }
        internal double rent, homePrice, owners, homeless, homes, empty, hhDebt;

        internal void Add(Tally t)
        {
            people += t.people; workforce += t.workforce; unemployed += t.unemployed; cpi += t.cpi; inflation += t.inflation; wage += t.wage; need += t.need; unmet += t.unmet;
            stakes += t.stakes; sharedJobs += t.sharedJobs; knowHow += t.knowHow; graduates += t.graduates; schools += t.schools; exchange += t.exchange; approval += t.approval; rent += t.rent; homePrice += t.homePrice; owners += t.owners; homeless += t.homeless; homes += t.homes; empty += t.empty; hhDebt += t.hhDebt;
            wealth += t.wealth; output += t.output; firms += t.firms; debt += t.debt; treasury += t.treasury; soldiers += t.soldiers;
        }

        /// <summary>The value of a measure: percentages as 0..100, prices with the opening level at 100, money in major units.</summary>
        public double this[string name]
        {
            get
            {
                double p = Math.Max(1, people), w = Math.Max(1, workforce);
                switch (name)
                {
                    case "population": return people;
                    case "unemployment": return unemployed * 100 / w;
                    case "inflation": return inflation / p / 100;
                    case "cpi": return cpi / p / 100;
                    case "wage": return wage / w / major;
                    case "unmet": return need <= 0 ? 0 : unmet * 100 / need;
                    case "wealthPerHead": return wealth / p / major;
                    case "outputPerHead": return output / p / major;
                    case "firms": return firms;
                    case "treasury": return treasury / major;
                    case "publicDebt": return debt / major;
                    case "soldiers": return soldiers;
                    case "rent": return rent / p / major;
                    case "homePrice": return homePrice / p / major;
                    case "owners": return owners / p / 100;
                    case "homeless": return homeless * 100 / p;
                    case "emptyHomes": return empty * 100 / Math.Max(1, homes);
                    case "exchangeRate": return exchange / p;
                    case "businessOwners": return stakes / p;
                    case "sharedJobs": return sharedJobs / p;
                    case "knowHow": return knowHow / p;
                    case "graduates": return graduates / p;
                    case "schools": return schools / p;
                    case "approval": return approval / p / 100;
                    case "householdDebt": return hhDebt / p / major;
                    default: throw new ArgumentException("Unknown measure '" + name + "'. Use one of: " + string.Join(", ", Names) + ".");
                }
            }
        }
    }

    /// <summary>A measure's name, the module it needs (null: none), and how to label it.</summary>
    public sealed class MeasureInfo
    {
        internal MeasureInfo(string name, string module, string title, string unit, string note) { Name = name; Module = module; Title = title; Unit = unit; Note = note; }
        public string Name { get; }
        public string Module { get; }
        public string Title { get; }
        public string Unit { get; }
        public string Note { get; }
    }

    public sealed partial class World
    {
        /// <summary>The measures that mean something in this world: the usual ones and those of the modules it has switched on.</summary>
        public IReadOnlyList<MeasureInfo> Measures => Tally.All.Where(m => m.Module == null || ModuleOn(m.Module)).ToList();
        bool ModuleOn(string module) => module == "Housing" ? HousingOn : module == "Currencies" ? CurrenciesOn : module == "Knowledge" ? KnowledgeOn : module == "Ownership" ? PartnersOn : module == "Politics" && PoliticsOn;

        /// <summary>Today's module measures for the world, every nation and every town (for the history); null when no module with measures is on.</summary>
        double[][] ModuleValues()
        {
            var names = Measures.Where(m => m.Module != null).Select(m => m.Name).ToArray(); if (names.Length == 0) return null;
            var areas = new List<Tally>(); var byTown = towns.ToDictionary(t => t, TallyOf); var all = NewTally();
            foreach (var t in towns) all.Add(byTown[t]);
            areas.Add(all);
            if (CurrenciesOn) areas[0] = TallyOf();
            foreach (var n in nations) { var x = NewTally(); foreach (var t in n.towns) x.Add(byTown[t]); OfNation(x, n); areas.Add(x); }
            foreach (var t in towns) areas.Add(byTown[t]);
            return areas.Select(a => names.Select(m => Math.Round(a[m], 3)).ToArray()).ToArray();
        }

        /// <summary>What only a nation as a whole has.</summary>
        static void OfNation(Tally x, Nation n) { x.treasury += n.Treasury.Balance; x.debt += n.PublicDebt; x.soldiers += n.Army?.Size ?? 0; }

        Tally NewTally() => new Tally { major = Math.Max(1, Definition.Currency.MinorPerMajor) };

        /// <summary>Today's totals for one town.</summary>
        public Tally TallyOf(Town t)
        {
            var x = NewTally();
            x.people = t.Population; x.workforce = t.Workforce; x.unemployed = t.Unemployed; x.cpi = (double)t.Cpi * t.Population; x.inflation = (double)t.InflationBp * t.Population;
            x.wage = (double)t.Wage * t.Workforce; x.need = t.needToday; x.unmet = t.unmetNeedToday; x.firms = t.firms.Count; x.treasury = t.Treasury.Balance;
            foreach (var f in t.families) x.wealth += f.Wealth;
            if (PartnersOn) { x.stakes = t.stakeBp / 100.0 * t.Population; x.sharedJobs = t.sharedJobsBp / 100.0 * t.Population; }
            if (KnowledgeOn) { x.knowHow = t.knowHowBp / 100.0 * t.Population; x.graduates = t.graduatesBp / 100.0 * t.Population; x.schools = t.schoolBp / 100.0 * t.Population; }
            if (CurrenciesOn) x.exchange = Ledger.Currencies[t.currency].week / 10000.0 * t.Population;
            if (PoliticsOn) x.approval = (double)t.approvalBp * t.Population;
            if (HousingOn)
            {
                double p = t.Population; x.rent = t.rentLevel * p; x.homePrice = t.priceLevel * p; x.owners = t.ownersBp * p; x.homeless = t.homeless; x.homes = t.homes.Count; x.empty = t.toLet.Count;
                foreach (var f in t.families) { if (f.credit != null) x.hhDebt += f.credit.Principal; foreach (var h in f.owned) if (h.Loan != null) x.hhDebt += h.Loan.Principal; }
            }
            foreach (var f in t.firms) if (f.Recipe != null) x.output += (double)f.OutputToday * f.Recipe.MainOutput.BasePrice;
            return x;
        }

        /// <summary>Today's totals for a nation: its towns, its treasury, its debt and its army.</summary>
        public Tally TallyOf(Nation n)
        {
            var x = NewTally();
            foreach (var t in n.towns) x.Add(TallyOf(t));
            OfNation(x, n); return x;
        }

        /// <summary>Today's totals for the whole world.</summary>
        public Tally TallyOf()
        {
            var x = NewTally();
            // money adds up in the first currency, at today's rates
            double Rate(int currency) => CurrenciesOn ? Ledger.RatePpm(currency, 0) / 1000000.0 : 1;
            foreach (var n in nations) x.Add(TallyOf(n).Times(Rate(n.Treasury.Currency)));
            foreach (var t in towns) if (t.Nation == null) x.Add(TallyOf(t));
            return x;
        }
    }
}
