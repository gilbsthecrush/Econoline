using System;
using System.Collections.Generic;

namespace Econoline
{
    /// <summary>Which side of the market a price is for.</summary>
    public enum PriceKind
    {
        /// <summary>What households and players pay (before sales tax).</summary>
        Retail,
        /// <summary>What firms and traders pay for stock (mid plus handling fee).</summary>
        Wholesale,
        /// <summary>What the market pays sellers.</summary>
        Bid,
        /// <summary>The reference price, before any markup.</summary>
        Mid
    }

    public sealed class Good
    {
        internal Good(int index, GoodDefinition d) { Index = index; Id = d.Id; Name = d.Name ?? d.Id; BasePrice = d.BasePrice; SpoilPerDayBp = d.SpoilPerDayBp; }
        public int Index { get; }
        public string Id { get; }
        public string Name { get; }
        public long BasePrice { get; }
        /// <summary>Share of stock lost to spoilage per day, in bp.</summary>
        public int SpoilPerDayBp { get; }
    }

    public sealed class Recipe
    {
        internal Recipe(RecipeDefinition d, Func<string, Good> good)
        {
            Id = d.Id; Minutes = d.Minutes; SeasonalityBp = d.SeasonalityBp; PeakDay = d.PeakDay; YieldVarianceBp = d.YieldVarianceBp;
            var ins = new List<KeyValuePair<Good, int>>(); foreach (var kv in d.Inputs) ins.Add(new KeyValuePair<Good, int>(good(kv.Key), kv.Value));
            var outs = new List<KeyValuePair<Good, int>>(); foreach (var kv in d.Outputs) outs.Add(new KeyValuePair<Good, int>(good(kv.Key), kv.Value));
            Inputs = ins; Outputs = outs;
        }
        public string Id { get; }
        public IReadOnlyList<KeyValuePair<Good, int>> Inputs { get; }
        public IReadOnlyList<KeyValuePair<Good, int>> Outputs { get; }
        public int Minutes { get; }
        public int SeasonalityBp { get; }
        public int PeakDay { get; }
        public int YieldVarianceBp { get; }
        /// <summary>Production depth: 0 for raw recipes, else 1 + deepest input producer.</summary>
        public int Tier { get; internal set; }
        public Good MainOutput => Outputs[0].Key;
    }

    /// <summary>A town's market: a merchant till that holds stock and cash and quotes prices from stock vs target.</summary>
    public sealed class Market
    {
        internal Market(Town town, World world, Account till, Stockpile stock, long openingCash)
        {
            Town = town; this.world = world; Till = till; Stock = stock; OpeningCash = openingCash;
            int n = world.Goods.Count;
            target = new long[n]; salesEmaMilli = new long[n]; soldToday = new long[n]; boughtToday = new long[n]; floor = new long[n];
            lostToday = new long[n]; coverSumBp = new long[n]; refPrice = new long[n]; spoilCarry = new long[n]; coverPeriodBp = new long[n];
            for (int i = 0; i < n; i++) refPrice[i] = world.Goods[i].BasePrice;
        }
        readonly World world;
        internal readonly long[] target, salesEmaMilli, soldToday, boughtToday, floor, lostToday, coverSumBp, refPrice, spoilCarry, coverPeriodBp;
        internal long purchasesToday, purchasesEma;
        internal Account Owner;
        internal readonly long OpeningCash;

        public Town Town { get; }
        /// <summary>The till's cash account.</summary>
        public Account Till { get; }
        public Stockpile Stock { get; }

        public long StockOf(string good) => Stock[world.Good(good).Index];
        public long TargetOf(string good) => target[world.Good(good).Index];
        /// <summary>Units sold per day, averaged over the recent trend window.</summary>
        public double SalesTrend(string good) => salesEmaMilli[world.Good(good).Index] / 1000.0;

        /// <summary>Current unit price of a good, in minor units.</summary>
        public long Price(string good, PriceKind kind) => Price(world.Good(good), kind);

        public long Price(Good g, PriceKind kind)
        {
            var s = world.Settings;
            long mid = Mid(g.Index, refPrice[g.Index]);
            switch (kind)
            {
                case PriceKind.Retail: return Math.Max(1, mid + mid * s.RetailMarkupBp / 10000);
                case PriceKind.Wholesale: return Math.Max(1, mid + mid * s.HandlingFeeBp / 10000);
                case PriceKind.Bid: return Math.Max(0, mid - mid * s.BidDiscountBp / 10000);
                default: return mid;
            }
        }

        long Mid(int g, long basePrice)
        {
            var s = world.Settings;
            long t = Math.Max(1, target[g]), st = Math.Max(0, Stock[g]);
            // pressure: +1 when empty, 0 at target, toward -1 when heavily overstocked
            decimal pressure = (decimal)(t - st) / (t + st);
            decimal f = 1m + pressure * s.PriceElasticityBp / 10000m;
            f = Math.Max(s.MinPriceBp / 10000m, Math.Min(s.MaxPriceBp / 10000m, f));
            return Math.Max(1, (long)Math.Floor(basePrice * f));
        }

        /// <summary>Units the till will still take before it is full (twice target).</summary>
        public long Room(Good g) => Math.Max(0, 2 * Math.Max(1, target[g.Index]) + 2 - Stock[g.Index]);
    }

    /// <summary>One social stratum of a town (e.g. labourers, artisans, proprietors) with a shared wallet.</summary>
    public sealed class Household
    {
        internal Household(Town town, HouseholdDefinition d, Account wallet, Stockpile pantry)
        {
            Town = town; Id = d.Id; Name = d.Name ?? d.Id; Population = d.Population; Workforce = d.Workforce; TasteBp = d.TasteBp; Wallet = wallet; Pantry = pantry;
            workforceRatioBp = d.Population <= 0 ? 0 : (int)((long)d.Workforce * 10000 / d.Population);
        }
        public Town Town { get; }
        public string Id { get; }
        public string Name { get; }
        public int Population { get; internal set; }
        public int Workforce { get; internal set; }
        public int TasteBp { get; }
        public Account Wallet { get; }
        /// <summary>Where purchases land before they are consumed (normally empty at day end).</summary>
        public Stockpile Pantry { get; }
        public long Cash => Wallet.Balance;
        public long CashPerHead => Population <= 0 ? 0 : Wallet.Balance / Population;

        /// <summary>Essential goods and units (thousandths per head per day) this stratum needs.</summary>
        public IReadOnlyList<KeyValuePair<Good, int>> Needs { get; internal set; }
        /// <summary>Discretionary goods and weights.</summary>
        public IReadOnlyList<KeyValuePair<Good, int>> Wants { get; internal set; }
        internal int workforceRatioBp;
        internal long popCarryMilli, deathCarryMilli, periodNeed, periodUnmet;
        /// <summary>People who left this stratum for the one above / below (social mobility).</summary>
        public long MovedUp { get; internal set; }
        public long MovedDown { get; internal set; }
        /// <summary>Births, deaths and migrants since the start.</summary>
        public long Births { get; internal set; }
        public long Deaths { get; internal set; }
        public long MigratedIn { get; internal set; }
        public long MigratedOut { get; internal set; }
        /// <summary>Money this stratum holds on deposit at its nation's bank (a claim on the bank, not cash).</summary>
        public long Deposit { get; internal set; }
        internal long depositCarry;
        internal void SetPopulation(int p) { Population = Math.Max(0, p); Workforce = (int)((long)Population * workforceRatioBp / 10000); }
        internal long[] needCarryMilli, wantCarry;
        /// <summary>Substitutes for each need (aligned with Needs): good and thousandths of a unit per unit of need.</summary>
        internal List<List<KeyValuePair<Good, int>>> needSubs = new List<List<KeyValuePair<Good, int>>>();
        internal int[] wantLuxuryBp = new int[0];
        internal long incomeToday, incomeEma, spentToday, spendEma;
        /// <summary>Essential units needed and missed today.</summary>
        public long NeedUnitsToday { get; internal set; }
        public long UnmetUnitsToday { get; internal set; }
        public long IncomeToday => incomeToday;
        public long SpentToday => spentToday;
        public long DiscretionaryToday { get; internal set; }
    }

    /// <summary>A producer: turns inputs and worker-minutes into outputs using one recipe.</summary>
    public sealed class Firm
    {
        internal Firm(Town town, FirmDefinition d, Recipe r, Account cash, Stockpile stock)
        {
            Town = town; Id = d.Id; Name = d.Name ?? d.Id; Recipe = r; MaxWorkers = d.MaxWorkers; Cash = cash; Stock = stock; OwnerId = d.Owner;
        }
        internal Firm(Town town, string id, string name, Recipe r, int workers, Account cash, Stockpile stock, string ownerId)
        {
            Town = town; Id = id; Name = name; Recipe = r; MaxWorkers = workers; Cash = cash; Stock = stock; OwnerId = ownerId;
        }
        /// <summary>Equipment (units of the capital good) the firm works with.</summary>
        public Stockpile Equipment { get; internal set; }
        public long EquipmentUnits(int capitalGood) => Equipment == null || capitalGood < 0 ? 0 : Equipment[capitalGood];
        /// <summary>Outstanding bank loan, or null.</summary>
        public Loan Loan { get; internal set; }
        public long Debt => Loan == null ? 0 : Loan.Principal;
        public int FoundedDay { get; internal set; }
        /// <summary>Day the firm closed (0 while open) and why ("bankrupt", "losses").</summary>
        public int ClosedDay { get; internal set; }
        public string ClosedReason { get; internal set; }
        public bool Open => ClosedDay == 0;
        /// <summary>Output multiplier from equipment, in bp (10000 = none).</summary>
        public int ProductivityBp { get; internal set; } = 10000;
        public long InvestedTotal { get; internal set; }
        internal long depCarry, periodBatches, periodCapacity, periodProfit, interestToday, profitEma;
        internal int lossPeriods;
        /// <summary>Share of capacity used over the last review period, in bp.</summary>
        public int UtilisationBp { get; internal set; }
        internal long[] spoilCarry;
        public Town Town { get; }
        public string Id { get; }
        public string Name { get; }
        public Recipe Recipe { get; }
        public int MaxWorkers { get; internal set; }
        public Account Cash { get; }
        /// <summary>Unsold output waiting for market room.</summary>
        public Stockpile Stock { get; }
        public string OwnerId { get; }
        internal Account Owner;
        internal long plannedBatches, wantedMinutes, grantedMinutes;
        internal long costEma;
        public long BatchesToday { get; internal set; }
        public long OutputToday { get; internal set; }
        public long MinutesToday { get; internal set; }
        public long RevenueToday { get; internal set; }
        public long CostToday { get; internal set; }
        public long DividendsPaid { get; internal set; }
    }

    public sealed class Town
    {
        internal Town(TownDefinition d) { Id = d.Id; Name = d.Name ?? d.Id; Wage = d.Wage; MinWage = d.MinWage > 0 ? d.MinWage : Math.Max(1, d.Wage / 3); IncomeTaxBp = d.IncomeTaxBp; SalesTaxBp = d.SalesTaxBp; PublicMinutesPerHead = d.PublicMinutesPerHead; }
        public string Id { get; }
        public string Name { get; }
        /// <summary>Current wage per worked hour, set by the town's weekly wage review.</summary>
        public long Wage { get; internal set; }
        public long MinWage { get; internal set; }
        public int IncomeTaxBp { get; internal set; }
        public int SalesTaxBp { get; internal set; }
        public int PublicMinutesPerHead { get; internal set; }
        public Market Market { get; internal set; }
        /// <summary>The nation this town belongs to, or null.</summary>
        public Nation Nation { get; internal set; }
        public Account Treasury { get; internal set; }
        internal readonly List<Household> households = new List<Household>();
        internal readonly List<Firm> firms = new List<Firm>();
        public IReadOnlyList<Household> Households => households;
        public IReadOnlyList<Firm> Firms => firms;

        public int Population { get { int p = 0; foreach (var h in households) p += h.Population; return p; } }
        public int Workforce { get { int p = 0; foreach (var h in households) p += h.Workforce; return p; } }

        internal long labourLeft, employedMinutes, wantedMinutes, publicMinutes, publicWanted;
        internal long periodEmployed, periodWanted, periodSupply, periodPublicPay, publicPayEma;
        internal long taxToday, publicPayToday, serviceMinutes;
        public long ServiceMinutesToday => serviceMinutes;
        public long EmployedMinutesToday => employedMinutes;
        public long PublicMinutesToday => publicMinutes;
        public long PublicMinutesWanted => publicWanted;
        /// <summary>Unemployment over the last review period, in bp.</summary>
        public int UnemploymentBp { get; internal set; }
        /// <summary>Firms opened and closed here since day 1.</summary>
        public int FirmsOpened { get; internal set; }
        public int FirmsClosed { get; internal set; }
        /// <summary>Recipes new firms may be founded with here.</summary>
        internal readonly List<Recipe> canBuild = new List<Recipe>();
        public long TaxToday => taxToday;
        public long PublicPayrollToday => publicPayToday;
        /// <summary>Share of the workforce's minutes employed today, in bp.</summary>
        public int EmploymentBp(int workMinutes) => Workforce <= 0 ? 0 : (int)Math.Min(10000, employedMinutes * 10000 / ((long)Workforce * workMinutes));
    }

    /// <summary>A carrier that buys where goods are cheap and sells where they are dear, paying real cash both ends.</summary>
    public sealed class Trader
    {
        internal Trader(TraderDefinition d, Town home, Account cash, Stockpile cargo)
        {
            Id = d.Id; Name = d.Name ?? d.Id; Home = home; Location = home; Cash = cash; Cargo = cargo; Capacity = d.Capacity; SpeedKmPerDay = Math.Max(1, d.SpeedKmPerDay); OwnerId = d.Owner;
        }
        public string Id { get; }
        public string Name { get; }
        public Town Home { get; }
        /// <summary>Current town, or the town it last left while on the road.</summary>
        public Town Location { get; internal set; }
        public Town Destination { get; internal set; }
        public int DaysLeft { get; internal set; }
        public Account Cash { get; }
        public Stockpile Cargo { get; }
        public int Capacity { get; }
        public int SpeedKmPerDay { get; }
        public string OwnerId { get; }
        internal Account Owner;
        internal long openingCash;
        internal int stuckDays;
        internal Nation cargoNation;
        internal long[] spoilCarry;
        public bool OnRoad => DaysLeft > 0;
    }

    /// <summary>One leg of a trade (a trader buying at origin or selling at destination).</summary>
    public sealed class TradeEvent
    {
        public int Day;
        public string Trader, Town, Good, Action;
        public long Quantity, UnitPrice, Total;
        public string Destination;
    }

    /// <summary>Result of a player purchase or sale.</summary>
    public sealed class TradeReceipt
    {
        public long Quantity, UnitPrice, Total, Tax;
        public bool Ok => Quantity > 0;
        public string Note;
    }

    /// <summary>A cash account and goods store for a player or other outside actor.</summary>
    public sealed class Holder
    {
        internal Holder(Account a, Stockpile s) { Account = a; Goods = s; }
        public Account Account { get; }
        public Stockpile Goods { get; }
        public string Id => Account.Id;
    }

    public sealed class Route
    {
        internal Route(Town a, Town b, int km) { A = a; B = b; DistanceKm = km; }
        public Town A { get; }
        public Town B { get; }
        public int DistanceKm { get; }
        /// <summary>Last day the route is closed (0 = open).</summary>
        public int ClosedUntilDay { get; internal set; }
        public Town Other(Town t) => t == A ? B : t == B ? A : null;
    }
}

namespace Econoline
{
    /// <summary>A nation: a group of towns with a shared treasury, tariff and border policy.</summary>
    public sealed class Nation
    {
        internal Nation(NationDefinition d, string id, Account treasury)
        {
            Id = id; Name = d.Name ?? id; Treasury = treasury; TaxShareBp = d.TaxShareBp; Reserve = d.Reserve; TariffBp = d.TariffBp; OpenBorders = d.OpenBorders;
        }
        public string Id { get; }
        public string Name { get; }
        public Account Treasury { get; }
        public int TaxShareBp { get; }
        public long Reserve { get; }
        /// <summary>Tariff on imports from other nations, in bp of the sale value.</summary>
        public int TariffBp { get; internal set; }
        public bool OpenBorders { get; internal set; }
        internal readonly System.Collections.Generic.List<Town> towns = new System.Collections.Generic.List<Town>();
        public System.Collections.Generic.IReadOnlyList<Town> Towns => towns;
        public int Population { get { int p = 0; foreach (var t in towns) p += t.Population; return p; } }
        public long TariffsCollected { get; internal set; }
        /// <summary>The nation's bank, or null.</summary>
        public Bank Bank { get; internal set; }
    }

    /// <summary>A nation's bank: takes deposits from households (claims, not cash) and lends its cash to firms.</summary>
    public sealed class Bank
    {
        internal Bank(string name, Nation nation, Account cash, int rateBp, long capital) { Name = name; Nation = nation; Cash = cash; PolicyRateBp = rateBp; Capital = capital; }
        public string Name { get; }
        public Nation Nation { get; }
        public Account Cash { get; }
        /// <summary>Policy rate per year in bp; deposits earn it, loans pay it plus the spread.</summary>
        public int PolicyRateBp { get; internal set; }
        public long Capital { get; }
        internal Account Owner;
        internal readonly System.Collections.Generic.List<Loan> loans = new System.Collections.Generic.List<Loan>();
        internal readonly System.Collections.Generic.List<Household> depositors = new System.Collections.Generic.List<Household>();
        public System.Collections.Generic.IReadOnlyList<Loan> Loans => loans;
        public long Deposits { get { long d = 0; foreach (var h in depositors) d += h.Deposit; return d; } }
        public long LoansOutstanding { get { long d = 0; foreach (var l in loans) d += l.Principal; return d; } }
        /// <summary>Cash plus loans minus deposits. Negative = insolvent.</summary>
        public long Equity => Cash.Balance + LoansOutstanding - Deposits;
        /// <summary>Total money lent since the start (top-ups included).</summary>
        public long LoansMade { get; internal set; }
        public long WrittenOff { get; internal set; }
        public int Defaults { get; internal set; }
        /// <summary>Withdrawals the bank could not pay today (a run on the bank).</summary>
        public long UnpaidWithdrawalsToday { get; internal set; }
        internal long lentToday, writtenOffToday;
    }

    /// <summary>A bank loan to a firm, repaid daily.</summary>
    public sealed class Loan
    {
        public Firm Firm { get; internal set; }
        public Bank Bank { get; internal set; }
        public long Principal { get; internal set; }
        public int RateBp { get; internal set; }
        public int DaysLeft { get; internal set; }
        public int ArrearsDays { get; internal set; }
        public int StartDay { get; internal set; }
        internal long interestCarry;
    }

    /// <summary>A notable happening, for news feeds: firms opening and closing, defaults, bank runs, famine, events.</summary>
    public sealed class NewsItem
    {
        public int Day;
        /// <summary>founded, expanded, closed, bankrupt, bankrun, famine, migration, event, price.</summary>
        public string Kind;
        public string Town, Nation, Text;
    }
}
