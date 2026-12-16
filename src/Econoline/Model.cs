using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>Which town price to read: the average price buyers paid, producers' average ask, or the cheapest ask.</summary>
    public enum PriceKind
    {
        /// <summary>Average price buyers paid lately (or, with no sales, the average ask of sellers with stock).</summary>
        Retail,
        /// <summary>Average ask of producers (what a shop or trader pays).</summary>
        Wholesale,
        /// <summary>The cheapest ask of any seller with stock.</summary>
        Bid,
    }

    public sealed class Good
    {
        internal Good(int index, GoodDefinition d) { Index = index; Id = d.Id; Name = d.Name ?? d.Id; BasePrice = d.BasePrice; SpoilPerDayBp = d.SpoilPerDayBp; }
        public int Index { get; }
        public string Id { get; }
        public string Name { get; }
        /// <summary>Opening price (sellers start here and then set their own).</summary>
        public long BasePrice { get; }
        public int SpoilPerDayBp { get; internal set; }
        public override string ToString() => Id;
    }

    public sealed class Recipe
    {
        internal Recipe(RecipeDefinition d, Func<string, Good> good)
        {
            Id = d.Id; Minutes = Math.Max(1, d.Minutes); SeasonalityBp = d.SeasonalityBp; PeakDay = d.PeakDay; YieldVarianceBp = d.YieldVarianceBp; Resource = d.Resource; BuildDays = Math.Max(0, d.BuildDays);
            var i = new List<KeyValuePair<Good, int>>(); foreach (var kv in d.Inputs ?? new Dictionary<string, int>()) i.Add(new KeyValuePair<Good, int>(good(kv.Key), kv.Value));
            var o = new List<KeyValuePair<Good, int>>(); foreach (var kv in d.Outputs) o.Add(new KeyValuePair<Good, int>(good(kv.Key), kv.Value));
            Inputs = i; Outputs = o;
        }
        public string Id { get; }
        public IReadOnlyList<KeyValuePair<Good, int>> Inputs { get; }
        public IReadOnlyList<KeyValuePair<Good, int>> Outputs { get; }
        /// <summary>Worker-minutes per batch at average skill.</summary>
        public int Minutes { get; }
        public int SeasonalityBp { get; }
        public int PeakDay { get; }
        /// <summary>Sensitivity to the weather.</summary>
        public int YieldVarianceBp { get; }
        public ResourceDefinition Resource { get; }
        /// <summary>Days a new firm spends building before it produces.</summary>
        public int BuildDays { get; }
        public Good MainOutput => Outputs[0].Key;
        internal int MainQty => Outputs[0].Value;
        internal int slot;
        /// <summary>Productivity from events and discoveries (bp, 10000 = normal).</summary>
        public int ProductivityBp { get; internal set; } = 10000;
        public override string ToString() => Id;
    }

    public enum Sex { Female, Male }

    /// <summary>One person: ages, learns, works, has children and dies.</summary>
    public sealed class Person
    {
        internal Person(int id) { Id = id; }
        public int Id { get; }
        /// <summary>Age in days (360-day years).</summary>
        public int AgeDays { get; internal set; }
        public int AgeYears => AgeDays / 360;
        public Sex Sex { get; internal set; }
        /// <summary>Productivity in bp (10000 = an average worker).</summary>
        public int SkillBp { get; internal set; }
        /// <summary>Days of schooling completed.</summary>
        public int SchoolDays { get; internal set; }
        public Family Family { get; internal set; }
        /// <summary>The firm or public service this person works for, or null.</summary>
        public Firm Employer { get; internal set; }
        /// <summary>Whether this adult wants paid work.</summary>
        public bool WantsWork { get; internal set; }
        public bool Alive { get; internal set; } = true;
        /// <summary>Lowest hourly wage (for average skill) this person will take now.</summary>
        public long ReservationWage { get; internal set; }
        public int UnemployedDays { get; internal set; }
        /// <summary>Share of needs unmet lately (bp, smoothed).</summary>
        public int HungerBp { get; internal set; }
        /// <summary>Has finished college (with settings.knowledge).</summary>
        public bool Graduate { get; internal set; }
        /// <summary>Left college early because the family could no longer pay.</summary>
        public bool DroppedOut { get; internal set; }
        public bool Student => studyMonths > 0;
        internal int studyMonths, knowsBp;
        internal long feesDue;
        /// <summary>The kind of work last done for somebody else, and how well that business did it.</summary>
        internal Recipe knows;
        internal Army army;
        /// <summary>The army this person serves in, or null.</summary>
        public Army Army => army;
        public bool Soldier => army != null;
        internal Person partner;
        /// <summary>This person's partner, if any.</summary>
        public Person Partner => partner;
        public string FirstName => Names.First(this);
        public override string ToString() => "#" + Id + " " + AgeYears + "y";
    }

    /// <summary>
    /// A family: people who share a purse and a pantry. It decides what to buy, how much to save,
    /// whether to start a business and whether to move.
    /// </summary>
    public sealed class Family
    {
        internal Family(string id, Town town, Account wallet, Stockpile pantry, int goods, int known)
        {
            Id = id; Town = town; Wallet = wallet; Pantry = pantry;
            Known = new Firm[goods][]; for (int g = 0; g < goods; g++) Known[g] = new Firm[known];
            wantCarry = new long[goods];
        }
        public string Id { get; }
        public Town Town { get; internal set; }
        internal int Number;
        /// <summary>The bank whose depositor list this family is on.</summary>
        internal Bank listedAt;
        internal readonly List<Person> members = new List<Person>();
        public IReadOnlyList<Person> Members => members;
        public Account Wallet { get; }
        public Stockpile Pantry { get; }
        public long Cash => Wallet.Balance;
        /// <summary>Money held at the bank (a claim on it, not cash).</summary>
        public long Deposit { get; internal set; }
        public long Wealth => Wallet.Balance + Deposit;
        /// <summary>War bonds the family holds: a claim on its nation, paid interest monthly and redeemed after the war (not cash).</summary>
        public long Bonds { get; internal set; }
        /// <summary>The family fled fighting at least once.</summary>
        public bool Refugee { get; internal set; }
        internal Nation bondNation;
        /// <summary>The stratum template this family was generated from.</summary>
        public string Origin { get; internal set; }
        /// <summary>Social class, from its wealth rank in the town (labels and shares come from the town's strata).</summary>
        public string Class { get; internal set; }
        public int TasteBp { get; internal set; } = 10000;
        /// <summary>Where wealth goes if the family dies out.</summary>
        public Family Kin { get; internal set; }
        internal List<NeedDefinition> needDefs;
        internal List<WantDefinition> wantDefs;
        /// <summary>The goods this family needs every day (world, nation, town and class needs layered).</summary>
        public IEnumerable<string> NeedGoods => needDefs == null ? Enumerable.Empty<string>() : needDefs.Select(n => n.Good);
        internal Bank bank;

        // traits
        public int PatienceMonths { get; internal set; }
        public int RiskAversionBp { get; internal set; }
        public int PriceSearchBp { get; internal set; }
        public int MobilityBp { get; internal set; }
        public int AdaptationBp { get; internal set; }
        public int EntrepreneurshipBp { get; internal set; }
        public int ReservationDecayBp { get; internal set; }
        public int JobSearchBp { get; internal set; }

        /// <summary>Expected daily income (after tax), learnt from experience.</summary>
        public long ExpectedIncome { get; internal set; }
        internal long incomeToday, spentToday, needSpendEma, depositCarry, homeCarryMilli;
        internal readonly long[] wantCarry;
        internal long[] needCarryMilli = new long[0];
        /// <summary>Sellers the family knows, per good (it buys from the cheapest with stock and now and then looks for a cheaper one).</summary>
        internal readonly Firm[][] Known;
        internal long needUnitsToday, unmetUnitsToday, discretionaryToday;
        // housing
        /// <summary>The home the family lives in (null: none, or the housing module is off).</summary>
        public Home Home { get; internal set; }
        internal readonly List<Home> owned = new List<Home>();
        /// <summary>Homes the family owns: the one it lives in and any it lets or is selling.</summary>
        public IReadOnlyList<Home> HomesOwned => owned;
        internal HouseholdLoan credit;
        /// <summary>The family's small personal loan, if it has one.</summary>
        public HouseholdLoan PersonalLoan => credit;
        /// <summary>Savings set aside for a home, or left from selling one: spent slowly, not as everyday money.</summary>
        internal long nest;
        /// <summary>Rent, mortgage and repairs per day.</summary>
        internal long outgoings;
        public long HousingCostPerDay => outgoings;
        internal bool savingForHome;
        // politics
        internal int approvalBp = -1, leaning = -1;
        /// <summary>The real daily income the family is used to.</summary>
        internal long realIncome = 1;
        /// <summary>How much the family approves of its government (-1: politics is off).</summary>
        public int ApprovalBp => approvalBp;
        internal int evictedDay = -9999, noCreditUntil;
        internal int lastClassRank, movedOnDay = -999;
        public long IncomeToday => incomeToday;
        public long SpentToday => spentToday;
        public long NeedUnitsToday => needUnitsToday;
        public long UnmetUnitsToday => unmetUnitsToday;
        public int Size => members.Count;
        /// <summary>The family's surname (several families can share one; <see cref="Id"/> is unique).</summary>
        public string Surname => Names.Surname(Number);
        public override string ToString() => Id + " (" + members.Count + ")";
    }

    public enum FirmKind { Producer, Shop, Public }

    /// <summary>A business (or the town's public service). It sets its own prices and wage offer, hires, fires, borrows and can fail.</summary>
    public sealed class Firm
    {
        internal Firm(string id, string name, Town town, Recipe recipe, FirmKind kind, Account cash, Stockpile stock, int goods)
        {
            Id = id; Name = name ?? id; Town = town; Recipe = recipe; Kind = kind; Cash = cash; Stock = stock;
            Price = new long[goods]; salesEmaMilli = new long[goods]; soldToday = new long[goods]; missedToday = new long[goods]; costEma = new long[goods];
        }
        public string Id { get; }
        public string Name { get; }
        public Town Town { get; internal set; }
        /// <summary>What it makes (null for shops and the public service).</summary>
        public Recipe Recipe { get; }
        public FirmKind Kind { get; }
        public Account Cash { get; }
        public Stockpile Stock { get; }
        public Stockpile Equipment { get; internal set; }
        public long EquipmentUnits(int capitalGood) => Equipment == null || capitalGood < 0 ? 0 : Equipment[capitalGood];
        /// <summary>The owning family (null: owned by the town).</summary>
        public Family Owner { get; internal set; }
        public string OwnerId => Owner?.Id ?? "town";
        internal readonly List<Stake> partners = new List<Stake>();
        /// <summary>The other families with a share in it (with settings.partners).</summary>
        public IReadOnlyList<Stake> Partners => partners;
        internal readonly List<Person> workers = new List<Person>();
        public IReadOnlyList<Person> Workers => workers;
        /// <summary>Hourly wage offered for average skill (each worker earns this x their skill).</summary>
        public long WageOffer { get; internal set; }
        /// <summary>One person working for themselves, who lives on what the business makes rather than on a wage. Ends when they take on staff.</summary>
        public bool OwnAccount { get; internal set; }
        public int Vacancies { get; internal set; }
        /// <summary>Posted price per good (0 = does not sell it).</summary>
        internal readonly long[] Price;
        public long PriceOf(Good g) => Price[g.Index];
        internal readonly long[] salesEmaMilli, soldToday, missedToday, costEma;
        public Loan Loan { get; internal set; }
        public long Debt => Loan == null ? 0 : Loan.Principal;
        public int FoundedDay { get; internal set; }
        public int ClosedDay { get; internal set; }
        public string ClosedReason { get; internal set; }
        public bool Open => ClosedDay == 0;
        /// <summary>Output multiplier from equipment (bp).</summary>
        public int ProductivityBp { get; internal set; } = 10000;
        /// <summary>How well it does its work against the usual at the start (with settings.knowledge): its own methods, beside people and machines.</summary>
        public int KnowHowBp { get; internal set; } = 10000;
        /// <summary>Share of its work that goes into research.</summary>
        public int ResearchBp => researchBp;
        internal int researchBp, ideas;
        internal long learnCarry;
        /// <summary>Share of the staff's capacity used last week (bp).</summary>
        public int UtilisationBp { get; internal set; } = 10000;

        // traits
        public int InventoryDays { get; internal set; } = 6;
        public int MarkupFloorBp { get; internal set; } = 500;
        public int MarkupCeilingBp { get; internal set; } = 4000;

        internal long batchCarryMilli, depCarry, profitEma, capacityMilli, wageBillToday, inputCostToday, interestToday, revenueEma, wageBillEma;
        internal int hiresWeek, lossDays, unpaidDays, idleDays, lastVacancies, slot;
        /// <summary>The largest crew the firm has had the plant for (shut-in capacity can be restaffed quickly; more must be built).</summary>
        internal int builtCrew;
        /// <summary>Capacity under construction: [ready day, crew places].</summary>
        internal readonly System.Collections.Generic.Queue<int[]> newCapacity = new System.Collections.Generic.Queue<int[]>();
        /// <summary>Opened in a mothballed plant: no construction wait.</summary>
        internal bool prebuilt;
        internal long inputUseToday, outputEmaMilli, inputCostEma;
        internal long dividendsPaid, investedTotal;
        public long BatchesToday { get; internal set; }
        public long OutputToday { get; internal set; }
        public long MinutesToday { get; internal set; }
        public long RevenueToday { get; internal set; }
        public long CostToday { get; internal set; }
        /// <summary>Profit per day, smoothed (revenue minus wages, inputs and interest).</summary>
        public long ProfitPerDay => profitEma;
        public double SalesTrend(Good g) => salesEmaMilli[g.Index] / 1000.0;
        public long DividendsPaid => dividendsPaid;
        public long InvestedTotal => investedTotal;
        public override string ToString() => Id;
    }

    public sealed class Town
    {
        internal Town(TownDefinition d, int goods)
        {
            Id = d.Id; Name = d.Name ?? d.Id; MinWage = d.MinWage; IncomeTaxBp = d.IncomeTaxBp; SalesTaxBp = d.SalesTaxBp; PublicMinutesPerHead = d.PublicMinutesPerHead;
            UnemploymentBenefit = d.UnemploymentBenefit; Pension = d.Pension; SchoolFee = d.SchoolFee; FamilySupport = d.FamilySupport; IndexBenefits = d.IndexBenefits; OpeningWage = d.Wage; Wage = d.Wage;
            sellers = new List<Firm>[goods]; for (int g = 0; g < goods; g++) sellers[g] = new List<Firm>();
            avgPrice = new long[goods]; paidPrice = new long[goods]; unmetEmaMilli = new long[goods]; unmetToday = new long[goods]; salesUnits = new long[goods]; salesValue = new long[goods]; salesEmaMilli = new long[goods];
            for (int m = 0; m < 12; m++) priceByMonth[m] = new long[goods];
            priceFloor = new long[goods]; priceCap = new long[goods]; rationMilli = new int[goods]; basketMilli = new long[goods];
        }
        public string Id { get; }
        public string Name { get; }
        public Nation Nation { get; internal set; }
        public Account Treasury { get; internal set; }
        public long OpeningWage { get; }
        public long MinWage { get; internal set; }
        public int IncomeTaxBp { get; internal set; }
        public int SalesTaxBp { get; internal set; }
        public int PublicMinutesPerHead { get; internal set; }
        public long UnemploymentBenefit { get; internal set; }
        public long Pension { get; internal set; }
        public long SchoolFee { get; internal set; }
        public long FamilySupport { get; internal set; }
        public bool IndexBenefits { get; internal set; }
        public Market Market { get; internal set; }
        internal readonly List<Family> families = new List<Family>();
        internal readonly List<Firm> firms = new List<Firm>();
        public IReadOnlyList<Family> Families => families;
        /// <summary>Open firms and shops (not the public service).</summary>
        public IReadOnlyList<Firm> Firms => firms;
        /// <summary>The town's public service (paid from the treasury).</summary>
        public Firm Public { get; internal set; }
        internal readonly List<Firm>[] sellers;
        internal bool sellersDirty = true;
        /// <summary>The town's own random stream, used while towns run side by side.</summary>
        internal Rng rng;
        internal readonly List<Firm> shortFirms = new List<Firm>(), dueFirms = new List<Firm>();
        internal readonly List<Person> dying = new List<Person>(), bearing = new List<Person>();
        internal readonly long[] avgPrice, paidPrice, unmetEmaMilli, unmetToday, salesUnits, salesValue, salesEmaMilli, basketMilli;
        internal readonly long[] priceFloor, priceCap;
        internal readonly int[] rationMilli;
        internal List<HouseholdDefinition> strata = new List<HouseholdDefinition>();
        internal List<NeedDefinition> needDefs;
        internal List<WantDefinition> wantDefs;
        internal HashSet<string> canBuild = new HashSet<string>();
        internal Dictionary<string, long> resource = new Dictionary<string, long>();
        /// <summary>Crew places at closed mines, wells and plants (by recipe) that a new owner can restaff without building.</summary>
        internal Dictionary<string, int> mothballed = new Dictionary<string, int>();
        internal int epidemicUntil, epidemicBp;
        /// <summary>The nation holding this town by force (it takes tribute from its taxes), or null.</summary>
        public Nation OccupiedBy { get; internal set; }
        /// <summary>The nation that controls the town today: the occupier if there is one.</summary>
        public Nation Controller => OccupiedBy ?? Nation;
        /// <summary>Fighting in or around the town today (a battle or a siege).</summary>
        public bool BattleToday { get; internal set; }
        public bool Besieged { get; internal set; }
        internal int siegeDays, garrison, garrisonStart, threatDay = -999;
        public long RefugeesIn { get; internal set; }
        public long RefugeesOut { get; internal set; }
        public long CivilianWarDeaths { get; internal set; }
        /// <summary>Goods destroyed by fighting, valued at base prices.</summary>
        public long WarDamage { get; internal set; }
        public int FirmsDestroyed { get; internal set; }
        /// <summary>Today's weather in bp (0 = normal, +/-10000 = extreme).</summary>
        /// <summary>How good the growing weather is: -10000 (worst) to 10000 (best), 0 = normal.</summary>
        public int WeatherBp { get; internal set; }
        internal int localWeather;

        // statistics, refreshed daily
        public int Population { get; internal set; }
        public int Workforce { get; internal set; }
        public int Employed { get; internal set; }
        public int Unemployed => Math.Max(0, Workforce - Employed);
        public int UnemploymentBp => Workforce <= 0 ? 0 : (int)((long)Unemployed * 10000 / Workforce);
        public int OpenVacancies { get; internal set; }
        /// <summary>Average hourly wage offer, weighted by workers.</summary>
        public long Wage { get; internal set; }
        /// <summary>Consumer price index (10000 = opening prices).</summary>
        public long Cpi { get; internal set; } = 10000;
        /// <summary>Price change over the last 12 months (bp).</summary>
        public int InflationBp { get; internal set; }
        internal readonly long[] cpiByMonth = new long[12];
        // a year's memory, so headlines can say what changed
        internal readonly long[][] priceByMonth = new long[12][];
        internal readonly long[] wageByMonth = new long[12];
        // housing (see Housing.cs)
        internal readonly List<Home> homes = new List<Home>(), toLet = new List<Home>(), onSale = new List<Home>();
        public IReadOnlyList<Home> Homes => homes;
        /// <summary>Monthly rent new tenants agree to for an average home.</summary>
        public long RentLevel => rentLevel;
        /// <summary>What an average home sells for.</summary>
        public long HomePrice => priceLevel;
        internal long rentLevel, priceLevel, openingRent, rentIndex = 10000, rentToday, workWanted, salesPerMonth;
        internal int letsMonth, seekers, homeless, pressure, ownersBp, rentCapBp = -1, propertyTaxBp, evictionsMonth, repossessionsMonth;
        internal readonly long[] homePriceByMonth = new long[12], rentByMonth = new long[12];
        internal long evictions, repossessions, homesBuilt, homesSold, homesDestroyed;
        /// <summary>People without a home.</summary>
        public int Homeless => homeless;
        /// <summary>Share of households that own the home they live in.</summary>
        public int OwnersBp => ownersBp;
        /// <summary>Yearly property tax, as a share of a home's value.</summary>
        public int PropertyTaxBp => propertyTaxBp;
        /// <summary>Most a sitting tenant's rent may rise in a year (-1: no limit).</summary>
        public int RentCapBp => rentCapBp;
        public int HomesToLet => toLet.Count;
        public int HomesForSale => onSale.Count;
        public long Evictions => evictions;
        public long Repossessions => repossessions;
        public long HomesBuilt => homesBuilt;
        public long HomesSold => homesSold;
        // politics (see Politics.cs)
        internal int stakeBp, sharedJobsBp;
        internal long[] practice, bestPractice, heardPractice;
        internal long knowHowBp = 10000;
        internal int schoolBp = 10000, graduatesBp, students, graduated, droppedOut, retrained, collegeFeeBp, researchSupportBp;
        internal readonly List<Firm> breakthroughs = new List<Firm>();
        /// <summary>How well its businesses work against the start (bp), how well its schools are staffed (bp) and how many adults are graduates (bp).</summary>
        public long KnowHowBp => knowHowBp;
        public int SchoolBp => schoolBp;
        public int GraduatesBp => graduatesBp;
        public int Students => students;
        public int CollegeFeeBp => collegeFeeBp;
        public int ResearchSupportBp => researchSupportBp;
        /// <summary>The kind of money used here.</summary>
        internal int currency;
        internal int approvalBp, voters, strikeUntil = -999, strikeBp, strikes;
        internal readonly int[] worried = new int[6];
        /// <summary>How much the town approves of its government.</summary>
        public int ApprovalBp => approvalBp;
        public int Strikes => strikes;
        internal readonly int[] unempByMonth = new int[12];
        internal readonly Dictionary<string, int>[] jobsByMonth = new Dictionary<string, int>[12];
        internal long needMonth, unmetMonth, needLastMonth, unmetLastMonth;
        internal readonly Mood mood = new Mood();
        public int FirmsOpened { get; internal set; }
        /// <summary>Failing businesses sold to a new owner as going concerns instead of closing.</summary>
        public int FirmsSold { get; internal set; }
        /// <summary>People who started working for themselves after being unemployed.</summary>
        public int SelfEmployedStarts { get; internal set; }
        public int FirmsClosed { get; internal set; }
        public long Births { get; internal set; }
        public long Deaths { get; internal set; }
        public long MigratedIn { get; internal set; }
        public long MigratedOut { get; internal set; }
        internal long spendEma, taxEma, benefitsEma, rebatesTotal;
        internal long taxToday, publicPayToday, benefitsToday, birthsToday, deathsToday, hungerDeathsToday, needToday, unmetNeedToday;
        public long TaxToday => taxToday;
        public long PublicPayrollToday => publicPayToday;
        public long BenefitsToday => benefitsToday;
        public override string ToString() => Id;
    }

    /// <summary>A read-only view of a town's goods market: prices and stock across all its sellers.</summary>
    public sealed class Market
    {
        readonly World world; readonly Town town;
        internal Market(World w, Town t) { world = w; town = t; }
        public Town Town => town;
        /// <summary>The town's opening shop (null if it closed).</summary>
        public Firm Shop { get; internal set; }
        /// <summary>Stock held for sale by every seller in town.</summary>
        public long StockOf(string good) => StockOf(world.Good(good));
        public long StockOf(Good g) { long s = 0; foreach (var f in town.sellers[g.Index]) if (f.Open) s += f.Stock[g.Index]; return s; }
        public long Price(string good) => Price(world.Good(good), PriceKind.Retail);
        public long Price(string good, PriceKind kind) => Price(world.Good(good), kind);
        public long Price(Good g, PriceKind kind)
        {
            if (kind == PriceKind.Retail) return town.avgPrice[g.Index] > 0 ? town.avgPrice[g.Index] : g.BasePrice;
            long best = long.MaxValue, sum = 0; int n = 0;
            foreach (var f in town.sellers[g.Index])
            {
                if (!f.Open || f.Stock[g.Index] <= 0) continue;
                if (kind == PriceKind.Wholesale && f.Kind != FirmKind.Producer) continue;
                best = Math.Min(best, f.Price[g.Index]); sum += f.Price[g.Index]; n++;
            }
            if (n == 0) return Price(g, PriceKind.Retail);
            return kind == PriceKind.Bid ? best : sum / n;
        }
        /// <summary>Units of the good sold today in town.</summary>
        public long SoldToday(string good) => town.salesUnits[world.Good(good).Index];
        /// <summary>Sellers of the good in town.</summary>
        public int SellerCount(string good) => town.sellers[world.Good(good).Index].Count;
    }

    public sealed class Trader
    {
        internal Trader(string id, string name, Town home, Account cash, Stockpile cargo, int capacity, int speed, Family owner)
        { Id = id; Name = name ?? id; Home = home; Location = home; Cash = cash; Cargo = cargo; Capacity = capacity; SpeedKmPerDay = Math.Max(1, speed); Owner = owner; }
        public string Id { get; }
        public string Name { get; }
        public Town Home { get; }
        public Town Location { get; internal set; }
        public Town Destination { get; internal set; }
        public int DaysLeft { get; internal set; }
        public Account Cash { get; }
        public Stockpile Cargo { get; }
        public int Capacity { get; }
        public int SpeedKmPerDay { get; }
        public Family Owner { get; internal set; }
        public string OwnerId => Owner?.Id ?? "town";
        internal readonly List<Stake> partners = new List<Stake>();
        public IReadOnlyList<Stake> Partners => partners;
        internal long openingCash, askPrice;
        internal int stuckDays, idle;
        internal Town loadedIn;
        /// <summary>The trader's market stall: sells its cargo straight to families while it is in a town (shares its cash and cargo).</summary>
        internal Firm stall;
        internal Stockpile tank;
        /// <summary>Transport fuel burnt per unit-km, in basis points of the usual rate.</summary>
        public int FuelUseBp { get; internal set; } = 10000;
        /// <summary>A ship, which sails sea lanes only; otherwise a lorry, which uses roads only.</summary>
        public bool Sea { get; internal set; }
        internal long[] unitCost;
        public bool OnRoad => DaysLeft > 0;
    }

    public sealed class TradeEvent
    {
        public int Day;
        public string Trader, Town, Good, Action;
        public long Quantity, UnitPrice, Total;
        public string Destination;
    }

    public sealed class TradeReceipt
    {
        public long Quantity, UnitPrice, Total, Tax;
        public bool Ok => Quantity > 0;
        public string Note;
    }

    /// <summary>A player's (or other outside actor's) cash and goods.</summary>
    public sealed class Holder
    {
        internal Holder(Account a, Stockpile g) { Account = a; Goods = g; }
        public Account Account { get; }
        public Stockpile Goods { get; }
        public string Id => Account.Id;
    }

    public sealed class Route
    {
        internal Route(Town a, Town b, int km, bool sea) { A = a; B = b; DistanceKm = km; Sea = sea; }
        /// <summary>A sea lane (ships only) rather than a road.</summary>
        public bool Sea { get; }
        public Town A { get; }
        public Town B { get; }
        public int DistanceKm { get; }
        public int ClosedUntilDay { get; internal set; }
        /// <summary>The route crosses a front line between two nations at war: no trade or migration.</summary>
        public bool Front { get; internal set; }
        /// <summary>Cut by a siege at one end.</summary>
        internal int cutUntilDay;
        /// <summary>The nation blockading this route, while <see cref="BlockadeUntilDay"/> lasts.</summary>
        public Nation BlockadedBy { get; internal set; }
        public int BlockadeUntilDay { get; internal set; }
        /// <summary>Chance that a carrier running the blockade loses its cargo (10000 = the route is shut).</summary>
        public int SeizeBp { get; internal set; }
        public bool Blockaded(int day) => BlockadedBy != null && BlockadeUntilDay >= day;
        /// <summary>Closed to trade and migration on this day: a flood or closure order, a front line, a siege or a full blockade.</summary>
        public bool Closed(int day) => ClosedUntilDay >= Math.Max(1, day) || Front || cutUntilDay >= Math.Max(1, day) || (Blockaded(day) && SeizeBp >= 10000);
        public Town Other(Town t) => t == A ? B : t == B ? A : null;
    }

    public sealed class Nation
    {
        internal Nation(NationDefinition d, Account treasury)
        { Id = d.Id ?? "nation"; Name = d.Name ?? Id; Treasury = treasury; TaxShareBp = d.TaxShareBp; Reserve = d.Reserve; TariffBp = lastTariffBp = d.TariffBp; OpenBorders = d.OpenBorders; }
        public string Id { get; }
        public string Name { get; }
        public Account Treasury { get; }
        public int TaxShareBp { get; }
        public long Reserve { get; }
        public int TariffBp { get; internal set; }
        public bool OpenBorders { get; internal set; }
        internal readonly List<Town> towns = new List<Town>();
        public IReadOnlyList<Town> Towns => towns;
        public int Population { get { int p = 0; foreach (var t in towns) p += t.Population; return p; } }
        public long TariffsCollected { get; internal set; }
        /// <summary>Money the state has kept from selling goods abroad above the home price (see the exportPrice event).</summary>
        public long ExportLevies { get; internal set; }
        internal long[] exportPrice;
        internal long ExportPrice(int g) => exportPrice == null ? 0 : exportPrice[g];
        public Bank Bank { get; internal set; }
        /// <summary>What the nation owes its bank for money borrowed to keep public services and benefits paid in lean times.</summary>
        public long PublicDebt { get; internal set; }
        internal NationDefinition def;
        // politics (see Politics.cs)
        /// <summary>The party in office (null: politics is off).</summary>
        public Party Government { get; internal set; }
        public int ApprovalBp { get; internal set; }
        /// <summary>The government takes no decisions by itself: a player does (see the govern event).</summary>
        public bool PlayerRun { get; internal set; }
        public int NextElectionDay => nextElection;
        internal int termStart, nextElection, lowMonths, voters, lastTariffBp, snubRise, snubDay, capped = -1;
        internal readonly int[] worried = new int[6];
        /// <summary>Adults whose main worry is this issue.</summary>
        public int WorriedAbout(Issue i) => worried[(int)i];
        /// <summary>The day each policy last changed.</summary>
        internal readonly Dictionary<string, int> decided = new Dictionary<string, int>();
        /// <summary>What each policy was last tried against: the worry, how many had it, and when.</summary>
        internal readonly Dictionary<string, (int worry, int day)> tried = new Dictionary<string, (int, int)>();
        internal Nation snubbedBy;
        internal long InflationNow() { long p = 0, i = 0; foreach (var t in towns) { p += t.Population; i += (long)t.InflationBp * t.Population; } return p == 0 ? 0 : i / p; }
        internal readonly Mood mood = new Mood();
        /// <summary>The nation's army (null until it has one).</summary>
        public Army Army { get; internal set; }
        /// <summary>Share of the workforce the nation wants under arms (bp).</summary>
        public int DraftBp { get; internal set; }
        internal int peaceDraftBp;
        /// <summary>How a war budget the treasury cannot cover is paid: tax (the towns' treasuries), bonds (borrowing from the bank) or print (new money).</summary>
        public string WarFinance { get; internal set; } = "bonds";
        /// <summary>War bonds held by families.</summary>
        public long BondsOutstanding { get; internal set; }
        /// <summary>Money created to pay for war (logged issues).</summary>
        public long MoneyPrinted { get; internal set; }
        /// <summary>Spent on the army: pay and supplies.</summary>
        public long WarSpending { get; internal set; }
        public long CivilianWarDeaths { get; internal set; }
        public long RefugeesOut { get; internal set; }
        public long ReparationsPaid { get; internal set; }
        public long ReparationsReceived { get; internal set; }
        /// <summary>Times the nation has written down its debts.</summary>
        public int Defaults { get; internal set; }
        internal int unpaidMonths; internal bool unpaidThisMonth;
        internal long bondDriveLeft; internal int bondDriveUntil;
        internal readonly List<Reparation> reparations = new List<Reparation>();
        internal readonly List<Family> bondHolders = new List<Family>();
    }

    /// <summary>A bank: takes deposits, prices risk, and creates money when it lends (repayments destroy it).</summary>
    public sealed class Bank
    {
        internal Bank(string name, Nation nation, Account cash, int rate) { Name = name; Nation = nation; Cash = cash; PolicyRateBp = rate; }
        public string Name { get; }
        public Nation Nation { get; }
        /// <summary>Reserves.</summary>
        public Account Cash { get; }
        public int PolicyRateBp { get; internal set; }
        public Family Owner { get; internal set; }
        internal readonly List<Stake> partners = new List<Stake>();
        public IReadOnlyList<Stake> Partners => partners;
        internal readonly List<Loan> loans = new List<Loan>();
        internal readonly List<Family> depositors = new List<Family>();
        internal void List(Family f) { if (f.listedAt == this) return; f.listedAt?.depositors.Remove(f); f.listedAt = this; depositors.Add(f); }
        public IReadOnlyList<Loan> Loans => loans;
        public long Deposits { get { long d = 0; foreach (var h in depositors) d += h.Deposit; return d; } }
        public long LoansOutstanding { get { long d = householdDebt; foreach (var l in loans) d += l.Principal; return d; } }
        internal readonly List<HouseholdLoan> householdLoans = new List<HouseholdLoan>();
        /// <summary>Mortgages and personal loans.</summary>
        public IReadOnlyList<HouseholdLoan> HouseholdLoans => householdLoans;
        internal long householdDebt;
        public long HouseholdDebt => householdDebt;
        internal readonly int[] rateByMonth = new int[12];
        /// <summary>Public debt the bank holds (lent to its nation's treasury).</summary>
        public long BondsHeld { get; internal set; }
        public long Equity => Cash.Balance + LoansOutstanding + BondsHeld + foreignValue - Deposits;
        /// <summary>With separate currencies: what it holds of each, and the worth of it all in its own money at today's rates.</summary>
        internal Account[] abroad;
        internal long foreignValue;
        public long ForeignAssets => foreignValue;
        public long LoansMade { get; internal set; }
        public long WrittenOff { get; internal set; }
        public int Defaults { get; internal set; }
        internal long startupsLent = 1000, startupsFailed = 100; // hundredths of a loan; starts from a prior of one failure in ten
        public long UnpaidWithdrawalsToday { get; internal set; }
        internal long lentToday, writtenOffToday, profitMonth;
        public int DepositRateBp => Math.Max(0, PolicyRateBp - 100);
    }

    public sealed class Loan
    {
        public Firm Firm { get; internal set; }
        public Bank Bank { get; internal set; }
        public long Principal { get; internal set; }
        public long Original { get; internal set; }
        public int RateBp { get; internal set; }
        public int DaysLeft { get; internal set; }
        public int ArrearsDays { get; internal set; }
        public int StartDay { get; internal set; }
        internal long interestCarry;
    }

    /// <summary>Something worth a headline: a firm opening or failing, a famine, a bank run, an event.</summary>
    public sealed class NewsItem
    {
        public int Day;
        /// <summary>founded, closed, bankrupt, sold, prices, jobs, famine, recovered, goal, bankrun, event, random, and the war kinds.</summary>
        public string Kind;
        public string Town, Nation, Text;
        /// <summary>Why it happened, as far as the engine's own books show (null when there is nothing to add).</summary>
        public string Cause;
    }

    public sealed class AppliedEvent
    {
        public int Day;
        public string Type, Label, Detail;
        /// <summary>From the world file, a scenario or an order, rather than chance.</summary>
        public bool Planned;
    }
}
