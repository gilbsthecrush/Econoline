using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>
    /// A home. Somebody owns it (a family, or the town), somebody may live in it, it needs repairs, and it can be let, sold,
    /// mortgaged, repossessed or destroyed.
    /// </summary>
    public sealed class Home
    {
        internal Home(int id, Town town, int quality) { Id = id; Town = town; QualityBp = quality; }
        public int Id { get; }
        public Town Town { get; }
        /// <summary>The owning family, or null when the town owns it (or a bank holds it, see <see cref="HeldBy"/>).</summary>
        public Family Owner { get; internal set; }
        /// <summary>The bank that has repossessed it and is selling it, or null.</summary>
        public Bank HeldBy { get; internal set; }
        /// <summary>The family living here, or null.</summary>
        public Family Occupant { get; internal set; }
        /// <summary>Size and condition together (10000 = the town's average home at the start).</summary>
        public int QualityBp { get; internal set; }
        /// <summary>Monthly rent, asked or agreed.</summary>
        public long Rent { get; internal set; }
        public HouseholdLoan Loan { get; internal set; }
        public bool ForSale { get; internal set; }
        public long Ask { get; internal set; }
        /// <summary>Building work still to do before anyone can live here.</summary>
        public long WorkLeft { get; internal set; }
        public bool Finished => WorkLeft <= 0;
        public bool OwnerOccupied => Occupant != null && Occupant == Owner;
        public bool Social => Owner == null && HeldBy == null;
        internal Family formerOwner;
        internal long arrears, wear;
        internal int vacantSince, leaseDay, listedDay, lateMonths;
        public override string ToString() => "home:" + Id;
    }

    /// <summary>Money a family owes a bank: a mortgage on a home, or a small personal loan (no home).</summary>
    public sealed class HouseholdLoan
    {
        public Family Family { get; internal set; }
        public Bank Bank { get; internal set; }
        public Home Home { get; internal set; }
        public long Principal { get; internal set; }
        public long Original { get; internal set; }
        public int RateBp { get; internal set; }
        public int MonthsLeft { get; internal set; }
        /// <summary>Level monthly payment (interest and repayment), reset when the rate is.</summary>
        public long Payment { get; internal set; }
        public int ArrearsDays { get; internal set; }
        internal int age;
    }

    // Homes: who owns, rents, builds, buys and loses them, and the household debt behind that. Rents and prices are not set anywhere:
    // landlords and sellers ask, go up when homes are let or sold fast and come down while they stand empty, and families take what they can pay for.
    public sealed partial class World
    {
        HousingSettingsDefinition H => S.Housing;
        /// <summary>Whether the housing module is on (the world's settings have a housing block).</summary>
        public bool HousingOn => S.Housing != null && S.Housing.Enabled;
        int homeCounter, workIdx = -1;
        long workPerHome;
        Stockpile siteWork;
        readonly Dictionary<long, long> annuity = new Dictionary<long, long>();

        /// <summary>Adds the building trade to a world that has homes but no trade of its own for them: a good, a recipe and some builders in every town.</summary>
        static void PrepareHousing(WorldDefinition d)
        {
            var h = d.Settings.Housing; if (h == null || !h.Enabled) return;
            long wage = 0, n = 0; foreach (var t in d.Towns) { long p = Math.Max(1, t.Households.Sum(x => (long)x.Population)); wage += t.Wage * p; n += p; }
            long day = Math.Max(1, wage / Math.Max(1, n) * d.Settings.WorkMinutesPerDay / 60);
            if (d.Goods.Find(g => g.Id == h.Good) == null)
                d.Goods.Add(new GoodDefinition { Id = h.Good, Name = "Building work", BasePrice = Math.Max(1, day * 13 / 100), SpoilPerDayBp = 10000 });
            var made = d.Recipes.Where(r => r.Outputs.ContainsKey(h.Good)).Select(r => r.Id).ToList();
            if (made.Count == 0) { d.Recipes.Add(new RecipeDefinition { Id = "build", Outputs = new Dictionary<string, int> { [h.Good] = 10 }, Minutes = d.Settings.WorkMinutesPerDay }); made.Add("build"); }
            foreach (var t in d.Towns)
            {
                if (t.CanBuild == null) t.CanBuild = new List<string>();
                if (!t.CanBuild.Any(made.Contains)) t.CanBuild.Add(made[0]);
                if (t.Firms.Any(f => made.Contains(f.Recipe))) continue;
                int crew = (int)Math.Max(2, t.Households.Sum(x => (long)x.Workforce) * h.BuildersBp / 10000), firms = Math.Max(1, crew / 12);
                var owners = t.Households.OrderByDescending(x => x.Population <= 0 ? 0 : x.Cash / x.Population).ToList();
                t.Firms.Add(new FirmDefinition { Id = t.Id + "-builders", Name = (t.Name ?? t.Id) + " Builders", Recipe = made[0], Count = firms, Workers = Math.Max(1, crew / firms), Cash = Math.Max(1, crew / firms) * day * 45, Owner = owners[Math.Min(1, owners.Count - 1)].Id });
            }
        }

        // ---------------------------------------------------------------- the opening housing stock

        long OpeningIncome(Family f)
        {
            var t = f.Town; long inc = f.ExpectedIncome;
            foreach (var p in f.members) inc += p.AgeYears >= S.RetirementAge ? t.Pension : p.WantsWork && p.Employer == null ? t.UnemploymentBenefit : 0;
            return Math.Max(inc, t.FamilySupport * f.members.Count);
        }

        void InitHousing()
        {
            if (!HousingOn) return;
            foreach (var b in banks) for (int m = 0; m < 12; m++) b.rateByMonth[m] = b.PolicyRateBp;
            workIdx = Good(H.Good).Index; siteWork = GoodsLedger.Open("building sites");
            long priceSum = 0, homesSum = 0;
            foreach (var t in towns)
            {
                var fams = t.families.Where(f => f.members.Count > 0).ToList(); if (fams.Count == 0) continue;
                var income = fams.ToDictionary(f => f, OpeningIncome);
                long mean = Math.Max(1, income.Values.Sum() / fams.Count);
                t.rentLevel = Math.Max(1, mean * 30 * H.RentShareBp / 10000);
                t.priceLevel = t.rentLevel * 12 * 10000 / Math.Max(1, H.RentYieldBp);
                t.openingRent = t.rentLevel; for (int m = 0; m < 12; m++) { t.homePriceByMonth[m] = t.priceLevel; t.rentByMonth[m] = t.rentLevel; }
                var byWealth = fams.OrderBy(f => f.Wealth).ThenBy(f => f.Number).ToList();
                var rank = new Dictionary<Family, int>(); for (int i = 0; i < byWealth.Count; i++) rank[byWealth[i]] = i * 10000 / byWealth.Count;
                var landlords = byWealth.Skip(byWealth.Count * 85 / 100).ToList();
                var renting = new List<Family>();
                foreach (var f in fams)
                {
                    int q = (int)Clamp((5000 + 5000 * income[f] / mean) * rng.Range(8500, 11500) / 10000, 4000, 30000);
                    var h = AddHome(t, q); Settle(f, h);
                    int age = f.members.Max(p => p.AgeYears);
                    long p1 = (long)H.OwnersBp * (4000 + 12000L * rank[f] / 10000) / 10000; if (age < 28) p1 /= 3;
                    if (!rng.Chance(Math.Min(9700, p1))) { renting.Add(f); continue; }
                    GiveHome(h, f);
                    if (age < 62 && f.bank != null && rng.Chance(H.MortgagedBp))
                    {
                        int months = rng.Range(24, H.MortgageMonths); int rate = MortgageRate(f.bank);
                        long owed = Value(h) * H.MaxLoanToValueBp / 10000 * months / Math.Max(1, H.MortgageMonths);
                        long can = income[f] * 30 * H.MaxPaymentShareBp / 10000 * 1000000 / Math.Max(1, AnnuityPpm(rate, months));
                        owed = Math.Min(owed, can);
                        if (owed > 0) Mortgage(f, h, f.bank, owed, rate, months);
                    }
                }
                // the poorest tenants live in the town's own housing; everyone else rents from a family that owns property
                int social = (int)((long)fams.Count * H.SocialBp / 10000);
                foreach (var f in renting.OrderBy(f => income[f]).ThenBy(f => f.Number))
                {
                    if (social > 0) { social--; continue; }
                    GiveHome(f.Home, landlords[rng.Range(0, landlords.Count - 1)]);
                }
                long empty = (long)fams.Count * H.VacancyBp / Math.Max(1, 10000 - H.VacancyBp);
                for (long i = 0; i < empty; i++) GiveHome(AddHome(t, rng.Range(5000, 13000)), landlords[rng.Range(0, landlords.Count - 1)]);
                t.salesPerMonth = Math.Max(1000, t.homes.Count * 1000L * 4 / 100 / 12);
                ListHomes(t); priceSum += t.priceLevel * t.homes.Count; homesSum += t.homes.Count;
            }
            workPerHome = H.WorkPerHome > 0 ? H.WorkPerHome : Math.Max(1, priceSum / Math.Max(1, homesSum) * 65 / 100 / goods[workIdx].BasePrice);
            foreach (var t in towns) { CountOwners(t); foreach (var f in t.families) Outgoings(f); }
        }

        static void CountOwners(Town t)
        {
            long owners = 0, living = 0; foreach (var h in t.homes) if (h.Occupant != null) { living++; if (h.OwnerOccupied) owners++; }
            t.ownersBp = living == 0 ? 0 : (int)(owners * 10000 / living);
        }

        Home AddHome(Town t, int quality)
        {
            var h = new Home(++homeCounter, t, quality) { vacantSince = Day, leaseDay = Day };
            h.Rent = Math.Max(1, t.rentLevel * quality / 10000);
            t.homes.Add(h); return h;
        }

        void GiveHome(Home h, Family to) { h.Owner?.owned.Remove(h); h.Owner = to; h.HeldBy = null; if (to != null) to.owned.Add(h); }

        void Settle(Family f, Home h) { Leave(f); h.Occupant = f; f.Home = h; h.leaseDay = Day; h.arrears = 0; h.lateMonths = 0; }

        void Leave(Family f)
        {
            var h = f.Home; if (h == null) return;
            h.Occupant = null; f.Home = null; h.vacantSince = Day; h.arrears = 0; h.lateMonths = 0;
            h.Rent = Math.Max(1, h.Town.rentLevel * h.QualityBp / 10000 * (10000 + Lean(h.Town) * 5 / 100) / 10000);
        }

        long Value(Home h) => Math.Max(1, h.Town.priceLevel * h.QualityBp / 10000);

        /// <summary>
        /// How the letting market leans, from -10000 (twice as many homes empty as usual, or more) to 10000 (none empty). Landlords watch
        /// how long homes around theirs stand empty: at the usual share they leave what they ask alone, below it they ask more, above it less.
        /// </summary>
        long Lean(Town t)
        {
            if (t.homes.Count == 0 || H.VacancyBp <= 0) return 0;
            return Math.Max(-10000, 10000 - (long)t.toLet.Count * 10000 / t.homes.Count * 10000 / H.VacancyBp);
        }

        /// <summary>Level monthly payment per million owed, for a yearly rate and a number of months.</summary>
        long AnnuityPpm(int rateBp, int months)
        {
            months = Math.Max(1, months); if (rateBp <= 0) return 1000000 / months;
            long key = (long)rateBp * 10000 + months; if (annuity.TryGetValue(key, out long v)) return v;
            decimal r = rateBp / 120000m, g = 1; for (int i = 0; i < months; i++) g *= 1 + r;
            return annuity[key] = (long)(1000000m * r * g / (g - 1));
        }

        HouseholdLoan Mortgage(Family f, Home h, Bank b, long amount, int rate, int months)
        {
            var l = new HouseholdLoan { Family = f, Bank = b, Home = h, Principal = amount, Original = amount, RateBp = rate, MonthsLeft = months };
            l.Payment = amount * AnnuityPpm(rate, months) / 1000000 + 1;
            b.householdLoans.Add(l); b.householdDebt += amount;
            if (h != null) h.Loan = l; else f.credit = l;
            return l;
        }

        void EndHouseholdLoan(HouseholdLoan l)
        {
            l.Bank.householdDebt -= l.Principal; l.Principal = 0; l.Bank.householdLoans.Remove(l);
            if (l.Home != null && l.Home.Loan == l) l.Home.Loan = null;
            if (l.Family?.credit == l) l.Family.credit = null;
        }

        void Owe(HouseholdLoan l, long change) { l.Principal += change; l.Bank.householdDebt += change; }

        /// <summary>The interest rate people reckon with over the years a home or a mortgage lasts: rates have always come back towards normal, so it moves by a third of what the central bank does.</summary>
        int LongRate(Bank b)
        {
            if (b == null) return S.NeutralRateBp;
            int sum = 0; foreach (int r in b.rateByMonth) sum += r;
            return (S.NeutralRateBp * 2 + sum / 12) / 3;
        }

        int MortgageRate(Bank b) => LongRate(b) + H.MortgageSpreadBp;

        bool MayLend(Bank b, long amount)
        {
            if (b == null || amount <= 0) return false;
            long deposits = b.Deposits;
            if (b.Cash.Balance < deposits * S.BankReserveRatioBp / 10000) return false;
            return b.LoansOutstanding + amount <= Math.Max(0, b.Cash.Balance + b.LoansOutstanding - deposits) * 12;
        }

        // ---------------------------------------------------------------- the daily round

        /// <summary>One thirtieth of the homes each day: repairs, rent, mortgage, tax. Weekly: lettings. Monthly: sales and new building.</summary>
        void HousingDay()
        {
            if (!HousingOn) return;
            foreach (var t in towns)
            {
                t.rentToday = 0; t.workWanted = 0;
                for (int i = 0; i < t.homes.Count; i++)
                {
                    var h = t.homes[i];
                    if (!h.Finished) Construct(h);
                    else if ((h.Id + Day) % 30 == 0) HomeMonth(h);
                }
                if (Day % 7 == 3) { ListHomes(t); Lettings(t); }
                if (Day % 30 == 15) { ListHomes(t); Sales(t); Develop(t); }
                if (Day % 30 == 0) HousingMonth(t);
            }
            if (Day % 30 == 0) foreach (var b in banks) b.rateByMonth[Day / 30 % 12] = b.PolicyRateBp;
            if (Day % 30 == 10) foreach (var b in banks) foreach (var l in b.householdLoans.ToArray()) if (l.Home == null) Repay(l);
            if (siteWork[workIdx] > 0) ConsumeGoods(siteWork, workIdx, siteWork[workIdx]);
        }

        void Withdraw(Family f, long need)
        {
            if (f.Cash >= need || f.Deposit <= 0 || f.bank == null) return;
            long w = Math.Min(f.Deposit, Math.Min(need - f.Cash, f.bank.Cash.Balance));
            if (w > 0) { Ledger.Transfer(f.bank.Cash, f.Wallet, w, "withdrawal"); f.Deposit -= w; }
        }

        /// <summary>Buys building work in town for a home, from whoever offers it cheapest. Returns the units done.</summary>
        long Work(Town t, Account payer, long units, long maxSpend)
        {
            if (units <= 0) return 0;
            t.workWanted += units;
            return BusinessBuy(null, payer, siteWork, t, workIdx, units, maxSpend, out _);
        }

        /// <summary>What an owner will pay for a unit of work that can wait: half as much again as it usually costs next to everything else.</summary>
        long FairWork(Town t) => Math.Max(1, goods[workIdx].BasePrice * t.Cpi / 10000 * 3 / 2);

        /// <summary>The going price of building work, or that limit while there is hardly any to be had.</summary>
        long WorkPrice(Town t) => Math.Max(1, Math.Min(t.avgPrice[workIdx] > 0 ? t.avgPrice[workIdx] : goods[workIdx].BasePrice, FairWork(t)));

        long RepairsPerMonth(Home h) => Math.Max(1, workPerHome * h.QualityBp / 10000 * H.RepairsPerYearBp / 120000);

        void HomeMonth(Home h)
        {
            var t = h.Town; var o = h.Owner; var f = h.Occupant;
            // 1. rent
            if (f != null && f != o)
            {
                long rent = h.Social ? Math.Min(h.Rent, Math.Max(0, f.ExpectedIncome) * 30 * H.SocialRentBp / 10000) : h.Rent;
                long late = h.arrears, due = rent + late;
                // towns that support poor families also help with a rent they cannot carry: up to the going rent of an ordinary home, less what
                // the family can find itself (30% of its income, or what is left after food and fuel if that is less)
                long fair = Math.Min(f.ExpectedIncome * 30 * 3 / 10, Math.Max(0, f.ExpectedIncome - f.needSpendEma) * 30);
                if (!h.Social && t.FamilySupport > 0 && rent > fair && f.Wealth < rent * 4)
                {
                    long help = (Math.Min(rent, t.rentLevel) - fair) * H.RentSupportBp / 10000;
                    if (help > 0 && t.Treasury.Balance > help) { PayFamily(t.Treasury, f, help, "rent support"); t.benefitsToday += help; }
                }
                Withdraw(f, due);
                if (f.Cash < due) Borrow(f, due - f.Cash);
                long pay = Math.Min(due, f.Cash);
                if (pay > 0)
                {
                    if (o != null) PayOwner(f.Wallet, o, pay, "rent");
                    else if (h.HeldBy != null) { Ledger.Transfer(f.Wallet, h.HeldBy.Cash, pay, "rent"); h.HeldBy.profitMonth += pay; }
                    else { Ledger.Transfer(f.Wallet, t.Treasury, pay, "rent"); t.taxToday += pay; }
                    f.spentToday += pay;
                }
                h.arrears = due - pay;
                if (h.arrears <= 0) h.lateMonths = 0; else h.lateMonths = pay >= rent ? h.lateMonths : h.lateMonths + 1;
                if (h.lateMonths * 30 >= H.EvictionDays && h.arrears >= rent * 2)
                {
                    if (h.Social) { h.arrears = 0; h.lateMonths = 0; } // the town does not put its own poorest out on the street
                    else { t.evictions++; t.evictionsMonth++; f.evictedDay = Day; Leave(f); Outgoings(f); f = null; }
                }
                else if (Day - h.leaseDay >= 330 && (Day - h.leaseDay) / 30 % 12 == 0)
                {
                    // the yearly review moves a sitting tenant's rent part of the way to what the home would let for now, within any rent cap
                    long going = t.rentLevel * h.QualityBp / 10000, next = h.Rent + (going - h.Rent) * H.SittingTenantBp / 10000;
                    if (t.rentCapBp >= 0) next = Math.Min(next, h.Rent + h.Rent * t.rentCapBp / 10000);
                    h.Rent = Math.Max(1, next);
                }
            }
            // 2. repairs: an owner who cannot or does not pay lets the place run down
            long units = RepairsPerMonth(h), done = 0;
            if (h.HeldBy != null) done = Work(t, h.HeldBy.Cash, units, h.HeldBy.Cash.Balance / 100);
            else if (o != null)
            {
                long keep = o.needSpendEma * 30; Withdraw(o, keep + units * FairWork(t));
                long before = o.Cash; done = Work(t, o.Wallet, units, Math.Min(units * FairWork(t), Math.Max(0, o.Cash - keep))); o.spentToday += before - o.Cash;
            }
            else done = Work(t, t.Treasury, units, Math.Min(units * FairWork(t), t.Treasury.Balance / 4));
            h.wear += units - done;
            while (h.wear * 100 >= workPerHome * h.QualityBp / 10000 && h.QualityBp > 1000) { h.wear -= Math.Max(1, workPerHome * h.QualityBp / 1000000); h.QualityBp -= h.QualityBp / 100; }
            // 3. property tax
            if (o != null && t.propertyTaxBp > 0)
            {
                long tax = Value(h) * t.propertyTaxBp / 120000; Withdraw(o, tax); tax = Math.Min(tax, o.Cash);
                if (tax > 0) { Ledger.Transfer(o.Wallet, t.Treasury, tax, "property tax"); TaxIn(t, tax); }
            }
            // 4. the mortgage
            if (h.Loan != null && h.HeldBy == null && !Repay(h.Loan)) return;
            // 5. whether to keep it
            if (o != null && !h.ForSale)
            {
                if (o.Town != t && h.Occupant == null) PutUp(h);
                else if (f == o) { if (o.Wealth < o.needSpendEma * 20 && o.ExpectedIncome < o.needSpendEma + o.outgoings) PutUp(h); } // living off a home that can no longer be afforded
                else if ((Day / 30 + h.Id) % 12 == 0 && ReturnBp(h, Value(h)) < LongRate(BankOf(t)) - 200) PutUp(h); // selling costs money too
            }
            if (h.Occupant != null) Outgoings(h.Occupant);
        }

        /// <summary>What a home earns its owner in a year: rent less repairs, tax and empty weeks, plus part of the last year's price change (buyers expect prices to go on as they have).</summary>
        long ReturnBp(Home h, long price)
        {
            var t = h.Town; long unit = WorkPrice(t);
            long net = t.rentLevel * h.QualityBp / 10000 * 11 - RepairsPerMonth(h) * 12 * unit;
            return net * 10000 / Math.Max(1, price) - t.propertyTaxBp + Growth(t) * H.TrendBeliefBp / 10000;
        }

        long Growth(Town t) => (t.priceLevel - t.homePriceByMonth[(Day / 30 + 1) % 12]) * 10000 / Math.Max(1, t.homePriceByMonth[(Day / 30 + 1) % 12]);

        /// <summary>What a family pays for its home per day: kept back from what it feels free to spend.</summary>
        void Outgoings(Family f)
        {
            var h = f.Home; long month = 0;
            if (h != null)
            {
                if (h.Owner == f) { month = RepairsPerMonth(h) * goods[workIdx].BasePrice * h.Town.Cpi / 10000 + Value(h) * h.Town.propertyTaxBp / 120000; if (h.Loan != null) month += h.Loan.Payment; }
                else month = h.Social ? Math.Min(h.Rent, f.ExpectedIncome * 30 * H.SocialRentBp / 10000) : h.Rent;
            }
            if (f.credit != null) month += f.credit.Payment;
            f.outgoings = month / 30;
        }

        // ---------------------------------------------------------------- household debt

        /// <summary>A small loan to bridge a hard month: at most a month's income, to a family with somebody in work and no such loan yet.</summary>
        void Borrow(Family f, long need)
        {
            if (f.credit != null || f.bank == null || Day < f.noCreditUntil || need > f.ExpectedIncome * 30) return;
            bool works = false; foreach (var p in f.members) if (p.Employer != null) works = true;
            if (!works || !MayLend(f.bank, need)) return;
            Ledger.Issue(f.Wallet, need, "personal loan");
            Mortgage(f, null, f.bank, need, f.bank.PolicyRateBp + H.PersonalSpreadBp, 12);
            f.bank.LoansMade += need; f.bank.lentToday += need;
        }

        /// <summary>One month's payment. Returns false if the bank took the home.</summary>
        bool Repay(HouseholdLoan l)
        {
            var f = l.Family; var b = l.Bank;
            // the rate follows the central bank's once a year, as most of the world's mortgages do
            if (l.Home != null && ++l.age % 12 == 0) { int rate = MortgageRate(b); if (rate != l.RateBp) { l.RateBp = rate; l.Payment = l.Principal * AnnuityPpm(rate, l.MonthsLeft) / 1000000 + 1; } }
            long interest = l.Principal * l.RateBp / 120000, pay = Math.Min(l.Payment, l.Principal + interest);
            Withdraw(f, pay);
            if (f.Cash < pay && l.Home != null) Borrow(f, pay - f.Cash);
            if (f.Cash >= pay)
            {
                long i = Math.Min(interest, pay);
                if (i > 0) { Ledger.Transfer(f.Wallet, b.Cash, i, "mortgage interest"); b.profitMonth += i; }
                long principal = pay - i; if (principal > 0) { Ledger.Retire(f.Wallet, principal, "household loan repaid"); Owe(l, -principal); }
                f.spentToday += pay; l.MonthsLeft = Math.Max(1, l.MonthsLeft - 1); l.ArrearsDays = Math.Max(0, l.ArrearsDays - 30);
                if (l.Principal <= 0) EndHouseholdLoan(l);
                return true;
            }
            l.ArrearsDays += 30; Owe(l, interest);
            if (l.ArrearsDays <= H.RepossessionDays) return true;
            b.Defaults++; f.noCreditUntil = Day + 360 * 5;
            if (l.Home == null) { b.WrittenOff += l.Principal; b.writtenOffToday += l.Principal; EndHouseholdLoan(l); Outgoings(f); return true; }
            var h = l.Home; var lived = h.OwnerOccupied;
            h.formerOwner = f; h.Owner?.owned.Remove(h); h.Owner = null; h.HeldBy = b; h.Town.repossessions++; h.Town.repossessionsMonth++;
            if (lived) { f.evictedDay = Day; Leave(f); }
            Outgoings(f); PutUp(h);
            return false;
        }

        // ---------------------------------------------------------------- lettings

        void ListHomes(Town t)
        {
            t.toLet.Clear(); t.onSale.Clear();
            foreach (var h in t.homes)
            {
                if (!h.Finished) continue;
                if (h.ForSale) t.onSale.Add(h);
                if (h.Occupant == null && h.HeldBy == null && (!h.ForSale || Day - h.listedDay > 90)) t.toLet.Add(h);
            }
        }

        /// <summary>The best home a family can find among a handful it views, or null.</summary>
        Home FindHome(Town t, long monthIncome, long wealth, int limitBp, long atMost = long.MaxValue)
        {
            if (t.toLet.Count == 0) return null;
            Home best = null; bool bestFair = false;
            long fair = monthIncome * 28 / 100 + wealth / 60, most = monthIncome * limitBp / 10000 + wealth / 24;
            for (int look = 0; look < H.Viewings; look++)
            {
                var h = t.toLet[rng.Range(0, t.toLet.Count - 1)];
                if (h.Occupant != null || h.Rent >= atMost) continue;
                long rent = h.Social ? Math.Min(h.Rent, monthIncome * H.SocialRentBp / 10000) : h.Rent;
                if (rent > most) continue;
                bool ok = rent <= fair;
                // the best home within comfortable reach; failing that, the cheapest
                if (best == null || (ok && !bestFair) || (ok && h.QualityBp > best.QualityBp) || (!ok && !bestFair && h.Rent < best.Rent)) { best = h; bestFair = ok; }
            }
            return best;
        }

        bool MoveIn(Family f, int limitBp, long atMost = long.MaxValue)
        {
            var h = FindHome(f.Town, Math.Max(f.ExpectedIncome, f.Town.FamilySupport * f.members.Count) * 30, Math.Max(0, f.Wealth - f.nest), limitBp, atMost);
            if (h == null) return false;
            var old = f.Home; if (old != null && old.Owner == f) PutUp(old);
            Settle(f, h); f.Town.toLet.Remove(h); f.Town.letsMonth++;
            Outgoings(f); return true;
        }

        void Lettings(Town t)
        {
            // what is asked for an empty home moves week by week with how many others stand empty (never below what its repairs cost)
            long lean = Lean(t);
            long unit = WorkPrice(t);
            foreach (var h in t.toLet) h.Rent = Math.Max(RepairsPerMonth(h) * unit, h.Rent + h.Rent * H.AskStepPerWeekBp / 10000 * lean / 10000);
            var seek = new List<Family>();
            foreach (var f in t.families) if (f.members.Count > 0 && f.Home == null) seek.Add(f);
            t.seekers = seek.Count;
            if (seek.Count > 0)
            {
                int start = rng.Range(0, seek.Count - 1);
                for (int i = 0; i < seek.Count; i++) MoveIn(seek[(start + i) % seek.Count], 5000);
            }
            // tenants whose rent has become a burden look for something cheaper; the comfortable look for something better
            foreach (var f in t.families.ToArray())
            {
                var h = f.Home; if (h == null || h.Owner == f || h.Social || t.toLet.Count == 0) continue;
                long month = Math.Max(1, f.ExpectedIncome * 30);
                if (h.Rent * 10 > month * 4) { if (rng.Chance(1500)) MoveIn(f, 3500, h.Rent * 9 / 10); }
                else if (h.Rent * 100 < month * 18 && rng.Chance(150)) { var better = FindHome(t, month, Math.Max(0, f.Wealth - f.nest), 2800); if (better != null && better.QualityBp > h.QualityBp * 12 / 10) { Settle(f, better); t.toLet.Remove(better); Outgoings(f); } }
            }
            // the going rent is what landlords ask and what new tenants have agreed to lately (asks count too, or the bargains that go first would drag it down)
            long sum = 0; int seen = 0;
            foreach (var h in t.homes) if (h.Finished && !h.Social && h.HeldBy == null && !h.OwnerOccupied && (h.Occupant == null ? !h.ForSale : Day - h.leaseDay < 180)) { sum += h.Rent * 10000 / Math.Max(1, h.QualityBp); seen++; }
            if (seen > 0) t.rentLevel = Math.Max(1, t.rentLevel + (sum / seen - t.rentLevel) * Math.Min(3000, seen * 300) / 10000);
            t.homeless = 0; foreach (var f in t.families) if (f.Home == null) t.homeless += f.members.Count;
        }

        // ---------------------------------------------------------------- buying and selling

        void PutUp(Home h)
        {
            if (h.ForSale) return;
            h.ForSale = true; h.listedDay = Day;
            h.Ask = Math.Max(1, Value(h) * (10000 + Clamp(h.Town.pressure, -500, 500)) / 10000);
        }

        void Sales(Town t)
        {
            // about half a year's sales on the market is usual; with more, sellers cut what they ask, with less they hold out for more. Banks and the dead cut regardless
            long usual = Math.Max(1000, t.salesPerMonth * H.MonthsOnSale), glut = Clamp((usual - t.onSale.Count * 1000L) * 10000 / usual, -10000, 10000);
            foreach (var h in t.onSale) if (Day - h.listedDay > 30) h.Ask = Math.Max(1, h.Ask + h.Ask * H.SaleStepPerMonthBp / 10000 * (h.Owner == null ? Math.Min(-5000, glut) : glut) / 10000);
            long growth = Growth(t) * H.TrendBeliefBp / 10000, sumPrice = 0; int sold = 0;
            long unit = WorkPrice(t);
            var buyers = new List<Family>();
            foreach (var f in t.families)
            {
                f.savingForHome = false; if (f.members.Count == 0) continue;
                f.nest -= f.nest / (f.Home != null && f.Home.Owner != f ? 600 : 48); // money from a sale is spent slowly, over many years
                bool owns = f.Home != null && f.Home.Owner == f;
                if (!owns)
                {
                    bool works = false; int age = 0; foreach (var p in f.members) { if (p.Employer != null) works = true; age = Math.Max(age, p.AgeYears); }
                    if (works && age < 55 && f.nest < Math.Min(t.priceLevel, f.ExpectedIncome * 360 * 4) * (11000 - H.MaxLoanToValueBp) / 10000) f.savingForHome = true; // until the deposit is there
                    if ((works || f.Wealth > t.priceLevel) && rng.Chance(H.HouseHuntPerMonthBp)) buyers.Add(f);
                }
                else if (f.Wealth > t.priceLevel / 4 && rng.Chance(H.InvestPerMonthBp)) buyers.Add(f);
            }
            for (int i = buyers.Count - 1; i > 0; i--) { int j = rng.Range(0, i); var x = buyers[i]; buyers[i] = buyers[j]; buyers[j] = x; }
            foreach (var f in buyers)
            {
                var b = f.bank ?? BankOf(t); bool toLive = f.Home == null || f.Home.Owner != f;
                int age = 0; foreach (var p in f.members) age = Math.Max(age, p.AgeYears);
                int months = Math.Min(H.MortgageMonths, Math.Max(0, (70 - age) * 12));
                long purse = Math.Max(0, f.Wealth - f.ExpectedIncome * 30), room = Math.Max(0, f.ExpectedIncome * 30 * H.MaxPaymentShareBp / 10000 - Debts(f));
                long borrow = b == null || months < 60 || Day < f.noCreditUntil ? 0 : room * 1000000 / Math.Max(1, AnnuityPpm(MortgageRate(b), months));
                int ltv = toLive ? H.MaxLoanToValueBp : 6000;
                long reach = Math.Min(purse + borrow, purse * 10000 / Math.Max(1, 10000 - ltv));
                
                Home best = null; long bestScore = long.MinValue;
                for (int look = 0; look < H.Viewings && t.onSale.Count > 0; look++)
                {
                    var h = t.onSale[rng.Range(0, t.onSale.Count - 1)];
                    if (!h.ForSale || h.Ask > reach || h.Owner == f) continue;
                    if (toLive)
                    {
                        if (h.Occupant != null && h.Occupant != h.Owner && h.Occupant != f) continue; // let: no use to somebody who wants to live there
                        // owning must not cost much more than renting the same home: interest and repairs, less the price rise they expect
                        long cost = h.Ask * ((b == null ? 400 : MortgageRate(b)) + t.propertyTaxBp - growth) / 10000 + RepairsPerMonth(h) * 12 * unit;
                        if (cost > t.rentLevel * h.QualityBp / 10000 * 12 * (10000 + H.OwningWorthBp) / 10000) continue;
                        if (h.QualityBp > bestScore) { bestScore = h.QualityBp; best = h; }
                    }
                    else
                    {
                        long r = ReturnBp(h, h.Ask), hurdle = LongRate(b) - 100 + f.RiskAversionBp / 20;
                        if (r >= hurdle && r > bestScore) { bestScore = r; best = h; }
                    }
                }
                if (best == null) continue;
                long price = best.Ask, down = Math.Max(price * (10000 - ltv) / 10000, Math.Min(price, toLive ? purse * 9 / 10 : purse / 2)), loan = price - down;
                if (loan > borrow) { loan = borrow; down = price - loan; }
                if (down > purse || (loan > 0 && !MayLend(b, loan))) continue;
                int q = best.QualityBp;
                if (!Buy(best, f, price, loan, b, loan > 0 ? MortgageRate(b) : 0, months)) continue;
                sold++; sumPrice += price * 10000 / Math.Max(1, q); t.onSale.Remove(best); t.toLet.Remove(best);
            }
            int unsold = t.onSale.Count; t.pressure = (int)(glut * 3 / 100); // the next sellers ask a little over or under the going price
            // the going price: what homes sold for this month and what is asked for the rest
            foreach (var h in t.onSale) sumPrice += h.Ask * 10000 / Math.Max(1, h.QualityBp);
            if (sold + unsold > 0) t.priceLevel = Math.Max(1, t.priceLevel + (sumPrice / (sold + unsold) - t.priceLevel) * Math.Min(5000, (sold + unsold) * 500L) / 10000);
            t.salesPerMonth += (sold * 1000L - t.salesPerMonth) / 6; t.homesSold += sold;
        }

        long Debts(Family f) { long m = f.credit?.Payment ?? 0; foreach (var h in f.owned) if (h.Loan != null) m += h.Loan.Payment; return m; }

        bool Buy(Home h, Family f, long price, long loan, Bank b, int rate, int months)
        {
            long down = price - loan; Withdraw(f, down); if (f.Cash < down) return false;
            if (loan > 0) { Ledger.Issue(f.Wallet, loan, "mortgage"); b.LoansMade += loan; b.lentToday += loan; }
            f.nest = Math.Max(0, f.nest - down);
            long left = price; var seller = h.Owner;
            if (h.Loan != null)
            {
                var old = h.Loan; long pay = Math.Min(old.Principal, left); Ledger.Retire(f.Wallet, pay, "household loan repaid"); Owe(old, -pay); left -= pay;
                if (old.Principal > 0)
                {
                    // sold for less than is owed: the seller makes up what they can, the bank loses the rest
                    if (h.HeldBy == null && seller != null) { Withdraw(seller, old.Principal); long more = Math.Min(old.Principal, seller.Cash); if (more > 0) { Ledger.Retire(seller.Wallet, more, "household loan repaid"); Owe(old, -more); } }
                    if (old.Principal > 0) { b = old.Bank; b.WrittenOff += old.Principal; b.writtenOffToday += old.Principal; }
                }
                EndHouseholdLoan(old);
            }
            var to = h.HeldBy != null ? h.formerOwner : seller;
            if (left > 0)
            {
                if (to != null && to.members.Count > 0) { Ledger.Transfer(f.Wallet, to.Wallet, left, "home sale"); to.nest += left; }
                else Ledger.Transfer(f.Wallet, h.Town.Treasury, left, "home sale");
            }
            bool toLive = f.Home == null || f.Home.Owner != f;
            GiveHome(h, f); h.ForSale = false; h.formerOwner = null;
            if (loan > 0) Mortgage(f, h, f.bank ?? b, loan, rate, months);
            var who = h.Occupant;
            if (toLive)
            {
                if (who != f) { if (who != null) { Leave(who); Settle(f, h); if (!MoveIn(who, 5000)) Outgoings(who); } else Settle(f, h); }
            }
            else if (who != null && who != f) { h.leaseDay = Day; if (who == seller) h.Rent = Math.Max(1, h.Town.rentLevel * h.QualityBp / 10000); Outgoings(who); } // sold over a tenant's head, or sold and rented back
            Outgoings(f); return true;
        }

        // ---------------------------------------------------------------- building

        /// <summary>Families with money build homes to sell when one sells for more than the work and the plot cost, and stop when homes stand unsold.</summary>
        void Develop(Town t)
        {
            long unit = WorkPrice(t), cost = workPerHome * unit;
            long margin = (t.priceLevel - cost) * 10000 / Math.Max(1, cost);
            if (margin < H.BuilderMarginBp) return;
            long under = 0; foreach (var h in t.homes) if (!h.Finished) under++;
            // about half a year's sales under way or unsold is as much as developers care to have on their hands
            long room = t.salesPerMonth * H.MonthsOnSale / 1000 + t.seekers / 2 - under - t.onSale.Count;
            for (int i = 0; i < 40 && room > 0 && t.families.Count > 0; i++)
            {
                var f = t.families[rng.Range(0, t.families.Count - 1)];
                int q = rng.Range(7000, 13000); long build = cost * q / 10000, plot = Math.Max(0, (t.priceLevel - cost * (10000 + H.BuilderMarginBp) / 10000) * q / 20000);
                if (f.members.Count == 0 || f.Wealth - f.ExpectedIncome * 60 < build * 4 / 10 + plot || f.bank == null) continue;
                if (margin < H.BuilderMarginBp + f.RiskAversionBp / 10 || !MayLend(f.bank, build * 6 / 10)) continue;
                Withdraw(f, plot); if (f.Cash < plot) continue;
                if (plot > 0) { Ledger.Transfer(f.Wallet, t.Treasury, plot, "building plot"); t.taxToday += plot; }
                var h = AddHome(t, q); h.WorkLeft = workPerHome * q / 10000; GiveHome(h, f); f.nest += build * 4 / 10; room--;
            }
        }

        void Construct(Home h)
        {
            var t = h.Town; var o = h.Owner;
            long today = Math.Max(1, Math.Min(h.WorkLeft, workPerHome * h.QualityBp / 10000 / Math.Max(1, H.BuildDays)));
            long done;
            if (o == null) done = Work(t, t.Treasury, today, Math.Min(today * FairWork(t), t.Treasury.Balance / 10));
            else
            {
                long need = today * FairWork(t); Withdraw(o, need); long before = o.Cash;
                done = Work(t, o.Wallet, today, Math.Min(need, o.Cash)); long spent = before - o.Cash; o.nest = Math.Max(0, o.nest - spent * 4 / 10);
                // the bank advances its part as the walls go up
                long part = spent * 6 / 10;
                if (part > 0 && o.bank != null && (h.Loan != null || MayLend(o.bank, part)))
                {
                    Ledger.Issue(o.Wallet, part, "building loan"); o.bank.lentToday += part; o.bank.LoansMade += part;
                    if (h.Loan == null) Mortgage(o, h, o.bank, part, LongRate(o.bank) + S.LoanSpreadBp, H.MortgageMonths); else { Owe(h.Loan, part); h.Loan.Original += part; h.Loan.Payment = h.Loan.Principal * AnnuityPpm(h.Loan.RateBp, h.Loan.MonthsLeft) / 1000000 + 1; }
                }
            }
            h.WorkLeft -= done;
            if (h.WorkLeft > 0) return;
            h.WorkLeft = 0; h.vacantSince = Day; h.Rent = Math.Max(1, t.rentLevel * h.QualityBp / 10000); t.homesBuilt++;
            if (o != null) PutUp(h);
        }

        // ---------------------------------------------------------------- families coming and going

        /// <summary>A family that is ending: its home, the homes it owns and what it owes.</summary>
        void EstateHomes(Family f, Family heir)
        {
            if (heir != null && heir.Wallet.Currency != f.Wallet.Currency) heir = null; // homes and debts stay with the money they are reckoned in
            if (f.credit != null)
            {
                var l = f.credit; long pay = Math.Min(l.Principal, f.Cash); if (pay > 0) { Ledger.Retire(f.Wallet, pay, "household loan repaid"); Owe(l, -pay); }
                if (l.Principal > 0) { l.Bank.WrittenOff += l.Principal; l.Bank.writtenOffToday += l.Principal; }
                EndHouseholdLoan(l);
            }
            var lived = f.Home; bool owned = lived != null && lived.Owner == f; Leave(f);
            foreach (var h in f.owned.ToArray())
            {
                if (h.Loan != null && heir == null)
                {
                    // nobody inherits the debt: the bank sells the home
                    f.owned.Remove(h); h.Owner = null; h.HeldBy = h.Loan.Bank; h.formerOwner = null; h.Loan.Family = null; PutUp(h); continue;
                }
                GiveHome(h, heir); if (h.Loan != null) h.Loan.Family = heir;
                if (h.Finished && !h.ForSale && h != lived && heir == null) PutUp(h);
            }
            if (heir != null)
            {
                heir.nest += f.nest;
                // whoever joins the family keeps the better-founded roof: their own home, else the one that came with the marriage or the will
                if (lived != null && heir.Town == lived.Town && (heir.Home == null || (owned && heir.Home.Owner != heir))) Settle(heir, lived);
                else if (owned && lived.Owner == heir && !lived.ForSale && ReturnBp(lived, Value(lived)) < LongRate(heir.bank) - 100 + heir.RiskAversionBp / 20) PutUp(lived);
                Outgoings(heir);
            }
            f.nest = 0;
        }

        /// <summary>A family moving to another town: gives up its home, puts one it owns on the market, and looks for a place on arrival.</summary>
        void Resettle(Family f)
        {
            var old = f.Home; Leave(f);
            if (old != null && old.Owner == f) PutUp(old);
            if (!MoveIn(f, 5000)) Outgoings(f);
        }

        /// <summary>What a family owes before it goes where other money is used: it pays what it can, and its bank takes any home it has not paid off.</summary>
        void SettleHousehold(Family f)
        {
            if (f.credit != null)
            {
                var l = f.credit; long pay = Math.Min(l.Principal, f.Cash); if (pay > 0) { Ledger.Retire(f.Wallet, pay, "household loan repaid"); Owe(l, -pay); }
                if (l.Principal > 0) { l.Bank.WrittenOff += l.Principal; l.Bank.writtenOffToday += l.Principal; }
                EndHouseholdLoan(l);
            }
            foreach (var h in f.owned.ToArray())
                if (h.Loan != null) { if (h == f.Home) Leave(f); f.owned.Remove(h); h.Owner = null; h.HeldBy = h.Loan.Bank; h.formerOwner = null; h.Loan.Family = null; PutUp(h); }
        }

        /// <summary>Homes lost to fighting.</summary>
        void WreckHomes(Town t, long chancePpm)
        {
            for (int i = t.homes.Count - 1; i >= 0; i--)
            {
                if (!rng.ChancePpm(chancePpm)) continue;
                var h = t.homes[i]; t.homes.RemoveAt(i); t.toLet.Remove(h); t.onSale.Remove(h); t.homesDestroyed++;
                var who = h.Occupant; if (who != null) { Leave(who); who.evictedDay = Day; Outgoings(who); }
                h.Owner?.owned.Remove(h);
                if (h.Loan != null) { var l = h.Loan; l.Bank.WrittenOff += l.Principal; l.Bank.writtenOffToday += l.Principal; l.Bank.Defaults++; EndHouseholdLoan(l); }
                h.Owner = null; h.HeldBy = null;
            }
        }

        // ---------------------------------------------------------------- statistics and news

        void HousingMonth(Town t)
        {
            int m = Day / 30 % 12; // the slot of a year ago is read before it is written
            long rent = 0, quality = 0;
            foreach (var h in t.homes) if (h.Occupant != null && !h.OwnerOccupied && !h.Social) { rent += h.Rent; quality += h.QualityBp; }
            if (quality > 0) t.rentIndex = rent * 10000 / quality * 10000 / Math.Max(1, t.openingRent);
            CountOwners(t);
            HousingNews(t);
            t.homePriceByMonth[m] = t.priceLevel; t.rentByMonth[m] = t.rentLevel; t.evictionsMonth = 0; t.repossessionsMonth = 0; t.letsMonth = 0;
        }

        void HousingNews(Town t)
        {
            if (Day < 360) return;
            int m = Day / 30 % 12; long was = t.homePriceByMonth[m], g = (t.priceLevel - was) * 10000 / Math.Max(1, was);
            int b = Bucket(Math.Abs(g), 1000, 2000, 4000);
            if (b == 0) { if (Math.Abs(g) < 400) t.mood.Homes = 0; }
            else if (b > Math.Abs(t.mood.Homes) || Math.Sign(g) != Math.Sign(t.mood.Homes))
            {
                t.mood.Homes = g > 0 ? b : -b; var bank = BankOf(t); int dr = bank == null ? 0 : bank.PolicyRateBp - bank.rateByMonth[m];
                long empty = (long)t.toLet.Count * 10000 / Math.Max(1, t.homes.Count); string why;
                if (g > 0) why = dr <= -75 ? "borrowing is cheaper: the bank's rate is down to " + Pct(bank.PolicyRateBp) + " from " + Pct(bank.rateByMonth[m]) : empty < H.VacancyBp / 2 ? "only " + Near(empty) + " of homes stand empty" : "more families can afford to buy than there are homes for sale";
                else why = dr >= 75 ? "borrowing costs more: the bank's rate is up to " + Pct(bank.PolicyRateBp) + " from " + Pct(bank.rateByMonth[m]) : t.repossessionsMonth * 200 > t.homes.Count ? "banks are selling homes they repossessed" : empty > H.VacancyBp * 2 ? Near(empty) + " of homes stand empty" : t.UnemploymentBp > 1200 ? "with " + Near(t.UnemploymentBp) + " out of work, few can buy" : "there are more sellers than families able to buy";
                Say(t.Nation, t, "homes", "Homes in " + t.Name + (g > 0 ? " cost " : " have lost ") + Change(t.priceLevel, was) + (g > 0 ? " more than a year ago." : " of their price in a year."), why);
            }
            long without = t.Population <= 0 ? 0 : (long)t.homeless * 10000 / t.Population;
            if (without >= 300 && !t.mood.Homeless)
            {
                t.mood.Homeless = true;
                Say(t.Nation, t, "homes", Near(without) + " of people in " + t.Name + " have no home.", t.toLet.Count * 100 < t.homes.Count * 2 ? (t.homesDestroyed > 0 && Day - t.threatDay < 360 ? "the fighting has destroyed " + N0(t.homesDestroyed) + " homes" : "there are hardly any homes to let") : "the rents asked are beyond what they earn");
            }
            else if (without < 100) t.mood.Homeless = false;
        }
    }
}
