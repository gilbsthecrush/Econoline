using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    // v0.3 mechanics: capital and productivity, banks and credit, firm entry/growth/exit, spoilage, news.
    public sealed partial class World
    {
        int capitalIdx = -1;
        long techPpm = 1_000_000, techCarry;
        int firmCounter;
        readonly List<Bank> banks = new List<Bank>();
        readonly List<Firm> closedFirms = new List<Firm>();
        long[] spoiledToday;
        readonly Dictionary<Town, bool> hungerFlag = new Dictionary<Town, bool>();
        readonly Dictionary<Bank, int> lastRunNews = new Dictionary<Bank, int>();

        /// <summary>Banks, one per nation that defines one.</summary>
        public IReadOnlyList<Bank> Banks => banks;
        /// <summary>Firms that have closed (bankrupt or wound up), oldest first.</summary>
        public IReadOnlyList<Firm> ClosedFirms => closedFirms;
        /// <summary>Notable happenings since day 1: firms opening and closing, defaults, bank runs, hunger, events.</summary>
        public List<NewsItem> News { get; } = new List<NewsItem>();
        /// <summary>The good firms use as equipment, or null when capital is off.</summary>
        public Good CapitalGood => capitalIdx < 0 ? null : goods[capitalIdx];
        /// <summary>Technology level in bp (10000 at the start; grows with productivityGrowthPerYearBp and "productivity" events).</summary>
        public int TechnologyBp => (int)(techPpm / 100);
        public long SpoiledToday(Good g) => spoiledToday[g.Index];

        void News_(string kind, Town t, string text) => News.Add(new NewsItem { Day = Day, Kind = kind, Town = t?.Id, Nation = t?.Nation?.Id, Text = text });

        // ---------------------------------------------------------------- setup

        void SetupEconomy(WorldDefinition d)
        {
            spoiledToday = new long[goods.Count];
            if (!string.IsNullOrEmpty(Settings.CapitalGood)) capitalIdx = Good(Settings.CapitalGood).Index;
            var nationDefs = new List<NationDefinition>(d.Nations ?? new List<NationDefinition>());
            if (d.Nation != null) nationDefs.Add(d.Nation);
            for (int i = 0; i < nations.Count; i++)
            {
                var bd = nationDefs[i].Bank; if (bd == null) continue;
                var n = nations[i];
                var b = new Bank(bd.Name ?? n.Name + " Bank", n, Ledger.Open("bank:" + n.Id, AccountKind.Bank), bd.PolicyRateBp, bd.Cash);
                Ledger.Issue(b.Cash, bd.Cash, "opening");
                if (!string.IsNullOrEmpty(bd.Owner)) { var p = bd.Owner.Split(':'); b.Owner = OwnerAccount(Town(p[0]), p[1]); } else b.Owner = n.Treasury;
                n.Bank = b; banks.Add(b);
                foreach (var t in n.towns) b.depositors.AddRange(t.households);
            }
            foreach (var t in towns)
            {
                var td = d.Towns.First(x => x.Id == t.Id);
                foreach (var f in t.firms) { SetupFirm(f); if (!t.canBuild.Contains(f.Recipe)) t.canBuild.Add(f.Recipe); }
                foreach (var id in td.CanBuild ?? new List<string>()) if (!t.canBuild.Contains(recipes[id])) t.canBuild.Add(recipes[id]);
                // opening equipment: a share of what full productivity needs
                if (capitalIdx >= 0)
                    foreach (var f in t.firms) GoodsLedger.Seed(f.Equipment, capitalIdx, (long)f.MaxWorkers * Settings.CapitalPerWorker * Settings.StartingEquipmentBp / 10000);
            }
            foreach (var tr in traders) tr.spoilCarry = new long[goods.Count];
        }

        void SetupFirm(Firm f)
        {
            f.spoilCarry = new long[goods.Count];
            if (capitalIdx >= 0 && f.Equipment == null) f.Equipment = GoodsLedger.Open(f.Id + ":equipment");
        }

        // ---------------------------------------------------------------- capital

        long EquipmentNeed(Firm f) => (long)f.MaxWorkers * Settings.CapitalPerWorker;

        /// <summary>Output multiplier for a firm: equipment (up to capitalBoostBp) times technology, in bp.</summary>
        int OutputBp(Firm f)
        {
            long bp = 10000;
            if (capitalIdx >= 0)
            {
                long need = Math.Max(1, EquipmentNeed(f)), have = Math.Min(need, f.Equipment[capitalIdx]);
                bp += Settings.CapitalBoostBp * have / need;
            }
            f.ProductivityBp = (int)bp;
            return (int)(bp * techPpm / 1_000_000);
        }

        void Depreciate()
        {
            if (capitalIdx < 0) return;
            foreach (var t in towns)
                foreach (var f in t.firms)
                {
                    long have = f.Equipment[capitalIdx]; if (have <= 0) continue;
                    long num = have * Settings.DepreciationPerYearBp + f.depCarry;
                    long loss = num / 3_600_000; f.depCarry = num % 3_600_000;
                    loss = Math.Min(loss, have);
                    if (loss > 0) { GoodsLedger.Consume(f.Equipment, capitalIdx, loss); consumedToday[capitalIdx] += loss; }
                }
        }

        void GrowTechnology()
        {
            if (Settings.ProductivityGrowthPerYearBp <= 0) return;
            long num = techPpm * Settings.ProductivityGrowthPerYearBp + techCarry;
            techPpm += num / 3_600_000; techCarry = num % 3_600_000;
        }

        /// <summary>Buys equipment with up to <paramref name="budget"/>; returns what was spent.</summary>
        long Invest(Firm f, long budget)
        {
            if (capitalIdx < 0 || budget <= 0) return 0;
            var m = f.Town.Market; var cg = goods[capitalIdx];
            long gap = EquipmentNeed(f) - f.Equipment[capitalIdx];
            if (gap <= 0) return 0;
            long price = m.Price(cg, PriceKind.Wholesale);
            long available = Math.Max(0, m.Stock[capitalIdx] - m.target[capitalIdx] / 3);
            long units = Math.Min(gap, Math.Min(available, budget / Math.Max(1, price)));
            units = Math.Min(units, f.Cash.Balance / Math.Max(1, price));
            // demand the till could not meet still counts, so it stocks more equipment (spread over time)
            if (units < gap) m.lostToday[capitalIdx] += Math.Max(1, (gap - units) / 10);
            if (units <= 0) return 0;
            Ledger.Transfer(f.Cash, m.Till, units * price, "investment");
            GoodsLedger.Move(m.Stock, f.Equipment, capitalIdx, units);
            m.soldToday[capitalIdx] += units; f.InvestedTotal += units * price;
            return units * price;
        }

        // ---------------------------------------------------------------- credit

        long LoanRate(Bank b) => b.PolicyRateBp + Settings.LoanSpreadBp;

        long Installment(long principal, long rateBp, int days) => principal / Math.Max(1, days) + principal * rateBp / 3_600_000 + 1;

        long LendableCash(Bank b) => Math.Max(0, b.Cash.Balance - b.Deposits * Settings.BankReserveRatioBp / 10000);

        /// <summary>True when expected daily profit covers the payments on <paramref name="extra"/> more debt loanCoverBp times.</summary>
        bool Creditworthy(Bank b, long dailyProfit, long existing, long extra)
            // dearer money makes the bank warier: the cover it asks for grows with the rate (x0.6 at 1%, x1.3 at 8%, x2.3 at 18%)
            => dailyProfit > 0 && dailyProfit * 10000 >= Settings.LoanCoverBp * (5000 + LoanRate(b) * 10) / 10000 * Installment(existing + extra, LoanRate(b), Settings.LoanTermDays);

        /// <summary>How much dearer than normal (8% a year) credit is in this town, in bp; 0 without a bank. Negative = cheap money.</summary>
        long RateTilt(Town t) => t.Nation?.Bank == null ? 0 : LoanRate(t.Nation.Bank) - 800;

        void Lend(Bank b, Firm f, long amount)
        {
            if (amount <= 0) return;
            if (f.Loan == null) { f.Loan = new Loan { Firm = f, Bank = b, StartDay = Day }; b.loans.Add(f.Loan); }
            var l = f.Loan;
            l.Principal += amount; l.RateBp = (int)LoanRate(b); l.DaysLeft = Settings.LoanTermDays; l.ArrearsDays = 0;
            Ledger.Transfer(b.Cash, f.Cash, amount, "loan");
            b.LoansMade += amount; b.lentToday += amount;
        }

        void ServiceLoans()
        {
            var failed = new List<Firm>();
            foreach (var b in banks)
            {
                b.lentToday = 0; b.writtenOffToday = 0;
                foreach (var l in b.loans.ToList())
                {
                    var f = l.Firm;
                    long num = l.Principal * l.RateBp + l.interestCarry;
                    long interest = num / 3_600_000; l.interestCarry = num % 3_600_000;
                    long principalDue = l.Principal / Math.Max(1, l.DaysLeft);
                    long due = interest + principalDue;
                    long pay = Math.Min(due, f.Cash.Balance);
                    if (pay > 0) Ledger.Transfer(f.Cash, b.Cash, pay, "loan repayment");
                    long toInterest = Math.Min(pay, interest);
                    f.interestToday = toInterest;
                    l.Principal -= Math.Min(l.Principal, pay - toInterest);
                    l.ArrearsDays = pay < due ? l.ArrearsDays + 1 : 0;
                    if (l.DaysLeft > 1) l.DaysLeft--;
                    if (l.Principal <= 0) { b.loans.Remove(l); f.Loan = null; }
                    else if (l.ArrearsDays > Settings.LoanGraceDays) failed.Add(f);
                }
                // deposits earn the policy rate, scaled by how much of them the bank has lent out
                long deposits = b.Deposits, lent = b.LoansOutstanding;
                long rate = deposits <= 0 ? 0 : b.PolicyRateBp * Math.Min(deposits, lent) / deposits;
                foreach (var h in b.depositors)
                {
                    if (h.Deposit <= 0) continue;
                    long n2 = h.Deposit * rate + h.depositCarry;
                    h.Deposit += n2 / 3_600_000; h.depositCarry = n2 % 3_600_000;
                }
            }
            foreach (var f in failed) if (f.Open) Liquidate(f, "bankrupt");
        }

        /// <summary>Each payday: strata park part of their spare cash at the bank, or draw on deposits when short.</summary>
        void DepositsAndWithdrawals()
        {
            foreach (var b in banks)
            {
                b.UnpaidWithdrawalsToday = 0;
                // a higher rate makes saving more attractive: x0.2 at 0%, x1 at 5%, x1.8 at 10%
                long scale = Math.Max(0, Math.Min(20000, 2000 + b.PolicyRateBp * 16));
                foreach (var h in b.depositors)
                {
                    // keep a few days of normal spending (at least the savings buffer) in hand; save part of the rest, draw on savings when the wallet halves
                    long buffer = Math.Max(Provision(h) * Settings.SavingsDays, h.spendEma * 3), w = h.Wallet.Balance;
                    if (w > buffer)
                    {
                        long amt = (w - buffer) * Settings.DepositShareBp / 10000 * scale / 10000;
                        // savings top out at about a month of spending: past that, people spend rather than save more
                        amt = Math.Min(amt, Math.Max(0, Math.Max(h.spendEma, Provision(h)) * 30 - h.Deposit));
                        if (amt > 0) { Ledger.Transfer(h.Wallet, b.Cash, amt, "deposit"); h.Deposit += amt; }
                    }
                    else if (w < buffer / 2 && h.Deposit > 0)
                    {
                        long want = Math.Min(h.Deposit, buffer - w), pay = Math.Min(want, b.Cash.Balance);
                        if (pay > 0) { Ledger.Transfer(b.Cash, h.Wallet, pay, "withdrawal"); h.Deposit -= pay; }
                        if (pay < want) b.UnpaidWithdrawalsToday += want - pay;
                    }
                }
                if (b.UnpaidWithdrawalsToday > 0 && (!lastRunNews.TryGetValue(b, out int last) || Day - last > 30))
                {
                    lastRunNews[b] = Day;
                    News.Add(new NewsItem { Day = Day, Kind = "bankrun", Nation = b.Nation.Id, Text = b.Name + " cannot pay depositors: " + Money(b.UnpaidWithdrawalsToday) + " of withdrawals refused." });
                }
                // profit above the bank's capital goes to its owner, as far as its spare cash allows
                long surplus = Math.Min(b.Equity - b.Capital, LendableCash(b));
                if (surplus > 0 && b.Owner != b.Cash) { Ledger.Transfer(b.Cash, b.Owner, surplus, "dividend"); Credit(b.Owner, surplus); }
            }
        }

        // ---------------------------------------------------------------- firm lifecycle

        /// <summary>Winds a firm up: stock and equipment are sold to the till at half its bid, the bank is repaid what it can be, the owner gets the rest.</summary>
        void Liquidate(Firm f, string reason)
        {
            var t = f.Town; var m = t.Market;
            // the till buys the leftovers at half its bid, but only with cash it can spare: it must keep buying from working firms
            long budget = Math.Max(0, m.Till.Balance - m.OpeningCash / 2) / 2;
            foreach (var pile in new[] { f.Stock, f.Equipment })
            {
                if (pile == null) continue;
                foreach (var g in goods)
                {
                    long q = pile[g.Index]; if (q <= 0) continue;
                    long price = m.Price(g, PriceKind.Bid) / 2;
                    long n = price <= 0 ? 0 : Math.Min(Math.Min(q, m.Room(g)), budget / price);
                    if (n > 0) { budget -= n * price; Ledger.Transfer(m.Till, f.Cash, n * price, "liquidation"); GoodsLedger.Move(pile, m.Stock, g.Index, n); m.boughtToday[g.Index] += n; }
                    if (q - n > 0) { GoodsLedger.Consume(pile, g.Index, q - n); consumedToday[g.Index] += q - n; } // scrapped
                }
            }
            long lost = 0;
            if (f.Loan != null)
            {
                var l = f.Loan; long pay = Math.Min(f.Cash.Balance, l.Principal);
                if (pay > 0) Ledger.Transfer(f.Cash, l.Bank.Cash, pay, "loan recovery");
                lost = l.Principal - pay;
                if (lost > 0) { l.Bank.WrittenOff += lost; l.Bank.writtenOffToday += lost; l.Bank.Defaults++; }
                l.Principal = 0; l.Bank.loans.Remove(l); f.Loan = null;
            }
            if (f.Cash.Balance > 0 && f.Owner != f.Cash) Ledger.Transfer(f.Cash, f.Owner, f.Cash.Balance, "liquidation");
            f.ClosedDay = Day; f.ClosedReason = reason;
            t.firms.Remove(f); closedFirms.Add(f); t.FirmsClosed++;
            News_(reason == "bankrupt" ? "bankrupt" : "closed", t, reason == "bankrupt"
                ? f.Name + " (" + t.Name + ") went bankrupt" + (lost > 0 ? "; the bank wrote off " + Money(lost) : "") + "."
                : f.Name + " (" + t.Name + ") closed after weeks of losses.");
        }

        long FirmReserve(Firm f) => Math.Max(BatchCost(f) * 2, f.costEma * Settings.FirmReserveDays)
                                    + (f.Loan == null ? 0 : Installment(f.Loan.Principal, f.Loan.RateBp, f.Loan.DaysLeft) * 3);

        /// <summary>Payday investment: firms short of equipment buy it from profit, or borrow when profitable enough.</summary>
        void InvestOrBorrow(Firm f, ref long surplus)
        {
            if (capitalIdx < 0) return;
            long gap = EquipmentNeed(f) - f.Equipment[capitalIdx];
            var b = f.Town.Nation?.Bank;
            // dear money: owners pay debt down early out of profit instead of taking it as dividends
            if (b != null && f.Loan != null && surplus > 0 && RateTilt(f.Town) > 0)
            {
                long repay = Math.Min(f.Loan.Principal, surplus * Math.Min(10000, RateTilt(f.Town) * 10) / 10000);
                if (repay > 0) { Ledger.Transfer(f.Cash, b.Cash, repay, "early repayment"); f.Loan.Principal -= repay; surplus -= repay; if (f.Loan.Principal <= 0) { b.loans.Remove(f.Loan); f.Loan = null; } }
            }
            if (gap <= 0) return;
            // cheap money: owners borrow for equipment and keep their profit as dividends
            bool leverFirst = b != null && RateTilt(f.Town) < 0;
            if (!leverFirst && surplus > 0) surplus -= Invest(f, surplus);
            gap = EquipmentNeed(f) - f.Equipment[capitalIdx];
            // borrow when far enough short of equipment: 5% short when money is nearly free, 24% at 8%, 54% at 18%
            if (b == null || gap * 10000 < EquipmentNeed(f) * Math.Max(500, Math.Min(6000, LoanRate(b) * 3))) goto fallback;
            long price = f.Town.Market.Price(goods[capitalIdx], PriceKind.Wholesale);
            long avail = Math.Max(0, f.Town.Market.Stock[capitalIdx] - f.Town.Market.target[capitalIdx] / 3);
            long amount = Math.Min(gap, avail) * price;
            if (amount > 0 && amount <= LendableCash(b) && Creditworthy(b, f.profitEma, f.Debt, amount)) { Lend(b, f, amount); Invest(f, amount); }
        fallback:
            if (leverFirst && surplus > 0 && EquipmentNeed(f) > f.Equipment[capitalIdx]) surplus -= Invest(f, surplus);
        }

        void FirmLifecycle(Town t, long[] coverBp)
        {
            var s = Settings;
            foreach (var f in t.firms.ToList())
            {
                long util = f.periodCapacity <= 0 ? 0 : f.periodBatches * 10000 / f.periodCapacity;
                bool isPublic = f.Owner == t.Treasury;
                // cheap credit makes owners expand sooner; dear credit later
                long expandAt = Math.Max(6000, Math.Min(10000, s.ExpandUtilisationBp + RateTilt(t) * 2));
                bool canFund = f.Cash.Balance >= FirmReserve(f) / 2;
                var bank = t.Nation?.Bank;
                if (!canFund && bank != null && util >= expandAt && f.periodProfit > 0)
                {
                    long need = FirmReserve(f) / 2 - f.Cash.Balance;
                    if (need > 0 && need <= LendableCash(bank) && Creditworthy(bank, f.profitEma, f.Debt, need)) { Lend(bank, f, need); canFund = true; }
                }
                if (util >= expandAt && f.periodProfit > 0 && canFund && f.MaxWorkers < Math.Max(5, t.Workforce / 3))
                {
                    int add = Math.Max(1, f.MaxWorkers * s.ExpandStepBp / 10000);
                    f.MaxWorkers += add;
                    News_("expanded", t, f.Name + " (" + t.Name + ") is busy and grows to " + f.MaxWorkers + " workers.");
                }
                else if (util <= s.ShrinkUtilisationBp && f.MaxWorkers > 3)
                    f.MaxWorkers -= Math.Max(1, f.MaxWorkers * s.ExpandStepBp / 20000);
                f.UtilisationBp = (int)Math.Min(10000, util);
                // losing money while half idle, or barely used at all, counts towards closing
                f.lossPeriods = (f.periodProfit < 0 && util < 5000) || util < 1000 ? f.lossPeriods + 1 : 0;
                if (!isPublic && (long)f.lossPeriods * s.ReviewDays >= s.ExitLossDays) Liquidate(f, "losses");
                f.periodBatches = f.periodCapacity = f.periodProfit = 0;
            }
            TryFound(t, coverBp);
        }

        void TryFound(Town t, long[] coverBp)
        {
            var s = Settings; var m = t.Market;
            Recipe best = null; long bestScore = 0, bestMargin = 0;
            foreach (var r in t.canBuild)
            {
                if (t.firms.Count(x => x.Recipe == r) >= s.MaxFirmsPerRecipe) continue;
                // incumbents expand first: only a market whose existing firms are busy attracts a newcomer
                if (t.firms.Any(x => x.Recipe == r && x.UtilisationBp < 8000)) continue;
                bool inputsOk = true; long cost = WageFor(t, r.Minutes);
                foreach (var i in r.Inputs) { cost += m.Price(i.Key, PriceKind.Wholesale) * i.Value; if (m.Stock[i.Key.Index] < 2L * i.Value) inputsOk = false; }
                if (!inputsOk || cost <= 0) continue;
                long rev = 0; foreach (var o in r.Outputs) rev += m.Price(o.Key, PriceKind.Bid) * o.Value;
                long margin = rev * 10000 / cost - 10000;
                long cover = coverBp[r.MainOutput.Index];
                bool shortage = cover < s.EntryCoverBp;
                if (margin < s.EntryMarginBp + RateTilt(t) || !shortage) continue;
                long score = margin + 10000 - cover;
                if (score > bestScore) { bestScore = score; best = r; bestMargin = margin; }
            }
            if (best == null) return;
            // labour: a new firm needs idle hands, unless the margin is very large
            if (t.UnemploymentBp < 300 && bestMargin < 3 * s.EntryMarginBp) return;

            int workers = s.NewFirmWorkers;
            long batchCost = WageFor(t, best.Minutes); foreach (var i in best.Inputs) batchCost += m.Price(i.Key, PriceKind.Wholesale) * i.Value;
            long capBatches = Math.Max(1, (long)workers * s.WorkMinutesPerDay / best.Minutes);
            long working = batchCost * capBatches * Math.Max(3, s.FirmReserveDays);
            long equip = capitalIdx < 0 ? 0 : (long)workers * s.CapitalPerWorker * m.Price(goods[capitalIdx], PriceKind.Wholesale);
            long cost2 = working + equip;
            var founder = t.households.Where(h => h.Wallet.Balance / 4 >= cost2 * s.FounderEquityBp / 10000).OrderByDescending(h => h.CashPerHead).FirstOrDefault();
            if (founder == null) return;
            long own = Math.Min(cost2, founder.Wallet.Balance / 4);
            long loan = cost2 - own;
            var bank = t.Nation?.Bank;
            if (loan > 0)
            {
                if (own < cost2 * s.FounderEquityBp / 10000 || bank == null || loan > LendableCash(bank)) return;
                long dailyProfit = (batchCost * bestMargin / 10000) * capBatches * 7 / 10;
                if (!Creditworthy(bank, dailyProfit, 0, loan)) return;
            }
            firmCounter++;
            int nth = t.firms.Count(x => x.Recipe == best) + 1;
            string id = t.Id + "-" + best.Id + "-" + firmCounter;
            string name = t.Name + " " + best.MainOutput.Name + " Works " + nth;
            var f = new Firm(t, id, name, best, workers, Ledger.Open(id, AccountKind.Firm), GoodsLedger.Open(id), founder.Id) { FoundedDay = Day };
            f.Owner = founder.Wallet;
            SetupFirm(f);
            Ledger.Transfer(founder.Wallet, f.Cash, own, "investment");
            if (loan > 0) Lend(bank, f, loan);
            if (equip > 0) Invest(f, equip);
            t.firms.Add(f); t.FirmsOpened++;
            News_("founded", t, founder.Name + " of " + t.Name + " open " + name + " (" + best.Id + ")" + (loan > 0 ? " with a " + Money(loan) + " loan" : "") + ".");
        }

        // ---------------------------------------------------------------- goods

        void Spoil()
        {
            Array.Clear(spoiledToday, 0, spoiledToday.Length);
            foreach (var g in goods)
            {
                if (g.SpoilPerDayBp <= 0) continue;
                foreach (var t in towns)
                {
                    SpoilPile(t.Market.Stock, t.Market.spoilCarry, g);
                    foreach (var f in t.firms) SpoilPile(f.Stock, f.spoilCarry, g);
                }
                foreach (var tr in traders) SpoilPile(tr.Cargo, tr.spoilCarry, g);
            }
        }

        void SpoilPile(Stockpile p, long[] carry, Good g)
        {
            long q = p[g.Index]; if (q <= 0) return;
            long num = q * g.SpoilPerDayBp + carry[g.Index];
            long loss = Math.Min(q, num / 10000); carry[g.Index] = num % 10000;
            if (loss <= 0) return;
            GoodsLedger.Consume(p, g.Index, loss); consumedToday[g.Index] += loss; spoiledToday[g.Index] += loss;
        }

        void HungerNews(Town t)
        {
            long need = 0, unmet = 0; foreach (var h in t.households) { need += h.periodNeed; unmet += h.periodUnmet; }
            long bp = need <= 0 ? 0 : unmet * 10000 / need;
            hungerFlag.TryGetValue(t, out bool flagged);
            if (!flagged && bp >= 1000) { hungerFlag[t] = true; News_("famine", t, "Hunger in " + t.Name + ": " + bp / 100 + "% of essential needs went unmet this week."); }
            else if (flagged && bp < 300) { hungerFlag[t] = false; News_("recovered", t, t.Name + " has enough essentials again."); }
        }
    }
}
