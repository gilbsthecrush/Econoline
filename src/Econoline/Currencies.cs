using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Econoline
{
    /// <summary>One kind of money. Its exchange rate moves with what people buy and sell of it, unless its nation holds it fixed.</summary>
    public sealed class Currency
    {
        internal Currency(string id, string name, int index, Nation issuer) { Id = id; Name = name; Index = index; Issuer = issuer; }
        public string Id { get; }
        public string Name { get; }
        internal readonly int Index;
        /// <summary>The nation whose central bank looks after it (the first, when several share it).</summary>
        public Nation Issuer { get; }
        /// <summary>The currency it is held fixed to, or null when it floats.</summary>
        public Currency PegTo { get; internal set; }
        /// <summary>Millionths of a unit of <see cref="PegTo"/> that one unit is held at.</summary>
        internal long pegPpm;
        /// <summary>What the central bank holds of <see cref="PegTo"/> to defend the rate with.</summary>
        internal Account reserves;
        public long Reserves => reserves == null ? 0 : reserves.Balance;
        /// <summary>The exchange market's holding of this currency.</summary>
        internal Account desk;
        /// <summary>Times a fixed rate had to be given up.</summary>
        public int Devaluations { get; internal set; }
        internal long soldMonth, boughtMonth, soldEma, boughtEma; // of this currency, on the exchange market
        internal readonly long[] valueByMonth = new long[12];
        internal int lastNews = -999;
        /// <summary>What it has been worth lately (about the last three months).</summary>
        internal long usual = 1000000, week = 1000000;
        public override string ToString() => Name;
    }

    public sealed partial class Ledger
    {
        // The exchange market: one pool of every currency. Selling a currency into it makes that currency cheaper and whatever is bought
        // dearer, in proportion to the size of the order against the pool. No money of any kind is made or lost in an exchange.
        internal List<Currency> Currencies = new List<Currency>();
        readonly long[] issued = new long[64];

        /// <summary>Millionths of a unit of one currency that a unit of another buys (the same currency: 1,000,000).</summary>
        internal long RatePpm(int from, int to) => from == to ? 1000000 : (long)((decimal)Currencies[to].desk.Balance * 1000000 / Currencies[from].desk.Balance);

        /// <summary>The worth of an amount in another currency at today's rate.</summary>
        internal long Convert(long amount, int from, int to) => from == to || amount == 0 ? amount : (long)((decimal)amount * Currencies[to].desk.Balance / Currencies[from].desk.Balance);

        /// <summary>Puts an amount into the market and returns what comes out of the other currency.</summary>
        long Exchange(long amount, int from, int to)
        {
            Account a = Currencies[from].desk, b = Currencies[to].desk;
            long got = (long)((decimal)b.Balance * amount / ((decimal)a.Balance + amount));
            a.Balance = checked(a.Balance + amount); b.Balance -= got;
            Currencies[from].soldMonth += amount; Currencies[to].boughtMonth += got;
            return got;
        }

        void PayAbroad(Account from, Account to, long amount, string memo)
        {
            if (from.Balance < amount) throw new ConservationException("Overdraft: " + from.Id + " has " + from.Balance + ", tried to pay " + amount + " (" + memo + ")");
            if (to.Closed) Reopen(to);
            from.Balance -= amount; to.Balance = checked(to.Balance + Exchange(amount, from.Currency, to.Currency));
        }

        /// <summary>Changes all the money in an account into another currency (its owner has crossed into a place that uses it).</summary>
        internal void ChangeInto(Account a, int currency)
        {
            if (a.Currency == currency) return;
            Lane.Forbid("Exchanging money");
            if (a.Balance > 0) a.Balance = Exchange(a.Balance, a.Currency, currency);
            a.Currency = currency;
        }
    }

    // Separate currencies: each nation has its own money. Carriers and migrants change theirs when they cross a border, and rates follow the
    // flow: a country that buys more abroad than it sells sees its money fall, until its goods are cheap enough for trade to turn.
    public sealed partial class World
    {
        CurrencySettingsDefinition X => S.Currencies;
        /// <summary>Whether nations have their own money (<c>settings.currencies</c>).</summary>
        public bool CurrenciesOn => S.Currencies != null && S.Currencies.Enabled && nations.Count > 0;
        /// <summary>Every currency in use (empty when the module is off and the world shares one).</summary>
        public IReadOnlyList<Currency> Currencies => Ledger.Currencies;

        /// <summary>The currency a town uses (null when the world shares one). A town that changes hands goes on using the money it has.</summary>
        public Currency CurrencyOf(Town t) => CurrenciesOn ? Ledger.Currencies[t.currency] : null;
        public Currency CurrencyOf(Nation n) => CurrenciesOn ? Ledger.Currencies[n.Treasury.Currency] : null;

        void AddCurrencies(List<NationDefinition> nds)
        {
            if (S.Currencies == null || !S.Currencies.Enabled || nds.Count == 0) return;
            foreach (var nd in nds)
            {
                string id = nd.Currency ?? nd.Id; if (Ledger.Currencies.Any(c => c.Id == id)) continue;
                string name = nd.CurrencyName ?? (nd.Name ?? nd.Id) + " " + Definition.Currency.Name;
                Ledger.Currencies.Add(new Currency(id, name, Ledger.Currencies.Count, null));
            }
        }
        int CurrencyIndex(NationDefinition nd) { if (Ledger.Currencies.Count == 0) return 0; string id = nd.Currency ?? nd.Id; return Ledger.Currencies.FindIndex(c => c.Id == id); }

        /// <summary>Opens the exchange market: it starts with the same amount of every currency, so all are worth the same on day 0.</summary>
        void InitCurrencies()
        {
            if (!CurrenciesOn) return;
            var cs = Ledger.Currencies; long money = 0; foreach (var a in Ledger.Accounts) money += a.Balance;
            long pool = Math.Max(100000, money / cs.Count * X.MarketDepthBp / 10000);
            for (int i = 0; i < cs.Count; i++)
            {
                var old = cs[i]; var c = cs[i] = new Currency(old.Id, old.Name, i, nations.Find(n => n.Treasury.Currency == i));
                c.desk = Ledger.Open("exchange:" + c.Id, AccountKind.Bank, i); Ledger.Issue(c.desk, pool, "opening exchange market");
                for (int m = 0; m < 12; m++) c.valueByMonth[m] = 1000000;
            }
            foreach (var b in banks)
            {
                b.abroad = new Account[cs.Count];
                foreach (var c in cs) if (c.Index != b.Cash.Currency) b.abroad[c.Index] = Ledger.Open(b.Cash.Id + ":" + c.Id, AccountKind.Bank, c.Index);
            }
            foreach (var n in nations)
                if (!string.IsNullOrEmpty(n.def.PegTo)) { var c = CurrencyOf(n); if (c.Issuer == n) Peg(c, cs.Find(x => x.Id == n.def.PegTo), 1000000, pool * X.ReservesBp / 10000); }
        }

        void Peg(Currency c, Currency anchor, long ppm, long reserves)
        {
            if (c.reserves != null && c.reserves.Currency != anchor.Index) Ledger.ChangeInto(c.reserves, anchor.Index);
            if (c.reserves == null) { c.reserves = Ledger.Open("reserves:" + c.Id, AccountKind.Bank, anchor.Index); Ledger.Issue(c.reserves, reserves, "opening foreign reserves"); }
            c.PegTo = anchor; c.pegPpm = ppm;
        }

        /// <summary>An amount in one town's money, in another's.</summary>
        long At(long amount, Town from, Town to) => Ledger.Convert(amount, from.currency, to.currency);

        /// <summary>The bank that lends and takes deposits in the town's money: its nation's own, or after a change of hands the one it had.</summary>
        Bank BankOf(Town t)
        {
            var own = t.Nation?.Bank; if (!CurrenciesOn || own == null || own.Cash.Currency == t.currency) return own;
            return banks.Find(b => b.Cash.Currency == t.currency) ?? own;
        }

        /// <summary>What a currency is worth against the others, on average: 100 on day 0.</summary>
        public double ValueOf(Currency c) => ValuePpm(c) / 10000.0;

        /// <summary>What a unit of a currency is worth in the others, on average (1,000,000 at the start).</summary>
        long ValuePpm(Currency c)
        {
            if (Ledger.Currencies.Count < 2) return 1000000;
            long sum = 0; foreach (var o in Ledger.Currencies) if (o != c) sum += Ledger.RatePpm(c.Index, o.Index);
            return sum / (Ledger.Currencies.Count - 1);
        }

        /// <summary>After the day's trade: central banks defend the rates they have fixed, and once a month the papers look at the others.</summary>
        void ExchangeDay()
        {
            foreach (var c in Ledger.Currencies) { c.usual += (ValuePpm(c) - c.usual) / 90; c.week += (ValuePpm(c) - c.week) / 7; }
            foreach (var b in banks) Invest(b);
            foreach (var c in Ledger.Currencies) if (c.PegTo != null) Defend(c);
            foreach (var b in banks) { b.foreignValue = 0; foreach (var a in b.abroad) if (a != null) b.foreignValue += Ledger.Convert(a.Balance, a.Currency, b.Cash.Currency); }
            if (Day % 30 != 0) return;
            int m = Day / 30 % 12;
            foreach (var c in Ledger.Currencies)
            {
                c.soldEma = Ema(c.soldEma, c.soldMonth, 2000); c.boughtEma = Ema(c.boughtEma, c.boughtMonth, 2000); c.soldMonth = c.boughtMonth = 0;
                long now = ValuePpm(c), was = c.valueByMonth[m]; c.valueByMonth[m] = now;
                if (Day < 180 || Day - c.lastNews < 180 || Math.Abs(now - was) * 100 < was * X.NewsMovePct) continue;
                c.lastNews = Day; bool down = now < was;
                Say(c.Issuer, null, "currency", "The " + c.Name + " is worth " + Change(now, was) + (down ? " less" : " more") + " abroad than " + Then + ".", WhyRate(c, down));
                if (down) Remember(360, "the fall of the " + c.Name + " (day " + Day + ")", null, c.Issuer, "money");
            }
        }

        /// <summary>The price level of the towns that use a currency (10,000 at the start).</summary>
        long PriceLevel(Currency c)
        {
            long sum = 0, people = 0; foreach (var t in towns) if (t.currency == c.Index) { sum += (long)t.Cpi * t.Population; people += t.Population; }
            return people == 0 ? 10000 : Math.Max(1, sum / people);
        }
        /// <summary>The interest rate on a currency after inflation: what saving in it is really worth.</summary>
        long RealRate(Currency c)
        {
            long rate = S.NeutralRateBp, sum = 0, people = 0; foreach (var b in banks) if (b.Cash.Currency == c.Index) { rate = b.PolicyRateBp; break; }
            foreach (var t in towns) if (t.currency == c.Index) { sum += (long)t.InflationBp * t.Population; people += t.Population; }
            return rate - (people == 0 ? 0 : sum / people);
        }

        /// <summary>
        /// A bank moves part of its assets into foreign money that looks cheap against prices there or that pays better interest, and brings it
        /// home when that is over. This is what steadies exchange rates from day to day, and what runs against a fixed rate nobody believes in.
        /// </summary>
        void Invest(Bank b)
        {
            var own = Ledger.Currencies[b.Cash.Currency]; long home = PriceLevel(own), cash = b.Cash.Balance;
            long assets = cash + b.foreignValue + b.LoansOutstanding + b.BondsHeld, most = Math.Min(assets * X.BankAbroadBp / 10000, (cash + b.foreignValue) / 2);
            long shortOf = Math.Min(b.UnpaidWithdrawalsToday, b.foreignValue), held = Math.Max(1, b.foreignValue); // customers wait for their money: it brings home what they asked for
            foreach (var c in Ledger.Currencies)
            {
                var a = b.abroad[c.Index]; if (a == null) continue;
                if (shortOf > 0) { long sell = (long)((decimal)a.Balance * shortOf / held); if (sell > 0) Ledger.Transfer(a, b.Cash, sell, "bank money home"); continue; }
                long cheap = home * 10000 / PriceLevel(c) * 1000000 / Math.Max(1, Ledger.RatePpm(c.Index, own.Index)) - 10000; // how far below its worth it trades
                // a swing away from the last months' rate is mostly a few big orders and passes in weeks: dealers take the other side
                long swing = (long)((decimal)c.usual * ValuePpm(own) * 10000 / own.usual / Math.Max(1, ValuePpm(c))) - 10000;
                long gain = cheap * X.ReturnPerYearBp / 10000 + swing * X.SwingReturnBp / 10000 + RealRate(c) - RealRate(own); // expected a year, bp
                // the whole allowance for a gain of a tenth a year, the usual swing of a floating rate
                long want = most * Clamp(gain, 0, 1000) / 1000, has = Ledger.Convert(a.Balance, c.Index, own.Index);
                if (want > has * 11 / 10 + 100) Ledger.Transfer(b.Cash, a, Math.Min(b.Cash.Balance, (want - has) / 20), "bank money abroad");
                else if (want < has * 9 / 10) Ledger.Transfer(a, b.Cash, Math.Max(1, (long)((decimal)a.Balance * (has - want) / has / 20)), "bank money home");
            }
        }

        string WhyRate(Currency c, bool down)
        {
            if (c.Issuer == null) return null;
            long home = c.Issuer.InflationNow(), abroad = 0; int k = 0; foreach (var n in nations) if (n.towns.Count > 0 && CurrencyOf(n) != c) { abroad += n.InflationNow(); k++; }
            if (k > 0) abroad /= k;
            var any = c.Issuer.towns.Count > 0 ? c.Issuer.towns[0] : null;
            if (down && home > abroad + 400) return "prices at home rose " + Near(home) + " in a year, against " + Near(abroad) + " abroad";
            if (!down && home < abroad - 400) return "prices rose less at home (" + Near(home) + ") than abroad (" + Near(abroad) + ")";
            string flow = down ? "the country pays more for what it buys abroad than it earns there" : "foreigners are buying more of its goods than it buys of theirs";
            return any == null ? flow : With(flow, Root(any, "war", "trade"));
        }

        /// <summary>
        /// Holds a fixed rate: buys back its own money with reserves when it weakens (the money bought is withdrawn, so credit tightens at home)
        /// and sells new money for reserves when it strengthens. When the reserves are gone, so is the fixed rate.
        /// </summary>
        void Defend(Currency c)
        {
            Account own = c.desk, other = c.PegTo.desk; long rate = Ledger.RatePpm(c.Index, c.PegTo.Index);
            if (Math.Abs(rate - c.pegPpm) * 10000 <= c.pegPpm * X.PegBandBp) return;
            // the pool's two holdings keep the same product through a trade: the one that gives the fixed rate again
            decimal product = (decimal)own.Balance * other.Balance;
            long wanted = (long)Math.Sqrt((double)(product * c.pegPpm / 1000000));
            if (rate < c.pegPpm)
            {
                long need = wanted - other.Balance; if (need <= 0) return;
                long spend = Math.Min(need, c.reserves.Balance);
                if (spend > 0)
                {
                    var till = c.Issuer.Bank?.Cash ?? c.Issuer.Treasury; long before = till.Balance;
                    Ledger.Transfer(c.reserves, till, spend, "defending the currency");
                    long got = till.Balance - before; if (got > 0) Ledger.Retire(till, got, "own currency bought back");
                }
                if (spend >= need) return;
                var anchor = c.PegTo; c.PegTo = null; c.Devaluations++; c.lastNews = Day;
                Say(c.Issuer, null, "currency", c.Issuer.Name + " gives up its fixed rate: the " + c.Name + " is no longer held to the " + anchor.Name + ".", "the central bank has spent its reserves defending it");
                Remember(720, "the end of the fixed exchange rate (day " + Day + ")", null, c.Issuer, "money");
            }
            else
            {
                long sell = (long)(product / wanted) - own.Balance; if (sell <= 0) return;
                var till = c.Issuer.Bank?.Cash ?? c.Issuer.Treasury;
                Ledger.Issue(till, sell, "own currency sold for reserves"); Ledger.Transfer(till, c.reserves, sell, "building reserves");
            }
        }

        string ExchangeRateEvent(EventDefinition e, Nation n)
        {
            var c = CurrencyOf(n);
            if (e.Goal == "float") { c.PegTo = null; return "the " + c.Name + " floats freely"; }
            var anchor = CurrencyOf(nations.Find(x => x.Id == e.To)); long ppm = Ledger.RatePpm(c.Index, anchor.Index) * e.Bp / 10000;
            Peg(c, anchor, ppm, c.desk.Balance * X.ReservesBp / 10000);
            return "the " + c.Name + " is held at " + (ppm / 1000000.0).ToString("0.00", CultureInfo.InvariantCulture) + " " + anchor.Name;
        }

        /// <summary>Whether a family could leave for a place with other money: it must be able to clear what it owes first.</summary>
        bool FreeToCross(Family f, Town dest)
        {
            if (f.Town.currency == dest.currency) return true;
            if (f.credit != null && f.credit.Principal > f.Wealth) return false;
            foreach (var h in f.owned) if (h.Loan != null) return false;
            return f.Deposit == 0 || f.bank == null || f.bank.Cash.Balance >= f.Deposit;
        }

        /// <summary>
        /// A family arrives where other money is used: it has closed its account at home, settled its debts as far as it could (refugees may leave
        /// some unpaid) and changes its cash. Called before it is counted in its new town.
        /// </summary>
        void CrossCurrency(Family f, Town dest)
        {
            int from = f.Town.currency, to = dest.currency; if (from == to) return;
            if (f.Deposit > 0 && f.bank != null)
            {
                long pay = Math.Min(f.Deposit, f.bank.Cash.Balance);
                if (pay > 0) { Ledger.Transfer(f.bank.Cash, f.Wallet, pay, "withdrawal"); f.Deposit -= pay; }
                if (f.Deposit > 0) { f.bank.UnpaidWithdrawalsToday += f.Deposit; f.Deposit = 0; } // savings a broken bank could not pay out are lost to those who flee
            }
            if (f.listedAt != null) { f.listedAt.depositors.Remove(f); f.listedAt = null; }
            if (HousingOn) SettleHousehold(f);
            Ledger.ChangeInto(f.Wallet, to);
            f.bank = BankOf(dest); f.ExpectedIncome = Ledger.Convert(f.ExpectedIncome, from, to); f.needSpendEma = Ledger.Convert(f.needSpendEma, from, to); f.nest = Ledger.Convert(f.nest, from, to);
        }

        static void OwnMoney(Holder who, Town t)
        {
            if (who.Account.Currency != t.currency) throw new InvalidOperationException("Other money is used in " + t.Name + ": change some first with World.ChangeMoney.");
        }

        /// <summary>A player's purse is changed into the money of a nation, at the market rate.</summary>
        public void ChangeMoney(Holder who, string nation)
        {
            var n = nations.Find(x => x.Id == nation) ?? throw new KeyNotFoundException("Unknown nation '" + nation + "'");
            if (CurrenciesOn) Ledger.ChangeInto(who.Account, n.Treasury.Currency);
        }
    }
}
