using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    // Banks, deposits, government transfers and the central bank.
    public sealed partial class World
    {
        void Banking()
        {
            foreach (var b in banks)
            {
                foreach (var l in b.loans.ToArray())
                {
                    var f = l.Firm;
                    if (!f.Open) { EndLoan(l); continue; }
                    l.interestCarry += l.Principal * l.RateBp;
                    long interest = l.interestCarry / 3600000; l.interestCarry -= interest * 3600000;
                    long principal = Math.Min(l.Principal, Math.Max(1, l.Principal / Math.Max(1, l.DaysLeft)));
                    if (f.Cash.Balance >= interest + principal)
                    {
                        if (interest > 0) { Ledger.Transfer(f.Cash, b.Cash, interest, "interest"); b.profitMonth += interest; f.interestToday += interest; f.CostToday += interest; }
                        Ledger.Retire(f.Cash, principal, "loan repaid");
                        l.Principal -= principal; l.DaysLeft = Math.Max(1, l.DaysLeft - 1); l.ArrearsDays = 0;
                        if (l.Principal <= 0) EndLoan(l);
                    }
                    else
                    {
                        l.ArrearsDays++; l.Principal += interest;
                        if (l.ArrearsDays > S.LoanGraceDays) CloseFirm(f, "bankrupt", "defaulted on its loan");
                    }
                }
            }
            // families move spare cash to the bank, and draw on it when short (weekly, spread over the week)
            foreach (var t in towns)
            {
                var bank = BankOf(t);
                for (int i = 0; i < t.families.Count; i++)
                {
                    var f = t.families[i];
                    if ((Day + i) % 7 != 0) continue;
                    var fb = f.bank ?? bank; if (fb == null) continue;
                    f.bank = fb;
                    long spend = Math.Max(f.needSpendEma + f.discretionaryToday, f.ExpectedIncome);
                    long buffer = Math.Max(1, spend) * S.CashBufferDays;
                    if (f.Cash > buffer * 3 / 2)
                    {
                        long amt = f.Cash - buffer;
                        Ledger.Transfer(f.Wallet, fb.Cash, amt, "deposit");
                        f.Deposit += amt; fb.List(f);
                    }
                    else if (f.Cash < buffer / 2 && f.Deposit > 0)
                    {
                        long want = Math.Min(f.Deposit, buffer - f.Cash);
                        long pay = Math.Min(want, fb.Cash.Balance);
                        if (pay < want) fb.UnpaidWithdrawalsToday += want - pay;
                        if (pay > 0) { Ledger.Transfer(fb.Cash, f.Wallet, pay, "withdrawal"); f.Deposit -= pay; }
                    }
                }
            }
            if (Day % 30 == 0)
                foreach (var b in banks)
                {
                    // deposit interest comes out of what the bank earned on its loans this month, never more
                    long due = 0; foreach (var f in b.depositors) due += f.Deposit * b.DepositRateBp / 120000;
                    long pool = Math.Max(0, b.profitMonth) * 8 / 10;
                    long scaleBp = due <= 0 ? 0 : Math.Min(10000, pool * 10000 / due);
                    foreach (var f in b.depositors) { f.depositCarry += f.Deposit * b.DepositRateBp * scaleBp / 10000; long add = f.depositCarry / 120000; f.depositCarry -= add * 120000; f.Deposit += add; b.profitMonth -= add; }
                    b.depositors.RemoveAll(f => { if (f.Deposit > 0 || f.members.Count > 0) return false; f.listedAt = null; return true; });
                    long reserveNeed = b.Deposits * S.BankReserveRatioBp / 10000 * 2;
                    if (b.profitMonth > 0 && b.Cash.Balance > reserveNeed + b.profitMonth)
                    {
                        // a bank well above the capital its loans call for has no reason to keep its profits
                        long div = HousingOn && b.Equity * 100 > b.LoansOutstanding * 12 ? b.profitMonth : b.profitMonth / 2;
                        if (b.Owner != null && b.Owner.members.Count > 0) PayOwners(b.Cash, b.Owner, b.partners, div, "bank dividend", true);
                        else Ledger.Transfer(b.Cash, b.Nation.Treasury, div, "bank dividend");
                    }
                    b.profitMonth = 0;
                    // the bank judges new businesses by recent experience: what it learnt from a loan fades over a couple of years
                    b.startupsLent -= (b.startupsLent - 1000) / 24; b.startupsFailed -= (b.startupsFailed - 100) / 24;
                }
        }

        int lastRunNewsDay = -999;
        void RunWatch(Bank b)
        {
            if (b.UnpaidWithdrawalsToday <= 0 || Day - lastRunNewsDay < 60) return;
            lastRunNewsDay = Day;
            News.Add(new NewsItem { Day = Day, Kind = "bankrun", Nation = b.Nation.Id, Text = b.Name + " cannot pay all withdrawals (" + Money(b.UnpaidWithdrawalsToday) + " refused)." });
        }

        /// <summary>Monthly: a nation hands its cash above its reserve to its towns, per head.</summary>
        void Government()
        {
            if (armies.Count > 0 || wars.Count > 0) WarFinanceMonthly();
            foreach (var n in nations)
            {
                long spare = n.Treasury.Balance - n.Reserve;
                int pop = n.Population;
                if (spare <= 0 || pop <= 0 || n.PublicDebt > 0) continue; // while it owes, the surplus repays the debt (below)
                foreach (var t in n.towns)
                {
                    long grant = spare * t.Population / pop;
                    if (grant > 0) Ledger.Transfer(n.Treasury, t.Treasury, grant, "national grant");
                }
            }
            // public debt: interest each month; a town in a slump that is running out of cash borrows from the bank's spare reserves, and repays from surpluses
            foreach (var n in nations)
            {
                var b = n.Bank; if (b == null) continue;
                if (n.PublicDebt > 0)
                {
                    long interest = n.PublicDebt * b.PolicyRateBp / 120000;
                    bool warOn = armies.Count > 0 || wars.Count > 0; // the war module's debt rules; worlds without armies keep the v0.4 rules
                    if (warOn && interest > 0 && n.Treasury.Balance > n.Reserve) { long pay = Math.Min(interest, n.Treasury.Balance - n.Reserve); Ledger.Transfer(n.Treasury, b.Cash, pay, "interest on public debt"); interest -= pay; }
                    foreach (var t in n.towns) { if (interest <= 0) break; long pay = Math.Min(interest, t.Treasury.Balance); if (pay > 0) { Ledger.Transfer(t.Treasury, b.Cash, pay, "interest on public debt"); interest -= pay; } }
                    // interest that cannot be paid is rolled into the debt; if the bank has no spare reserves left to carry it, the nation is in arrears
                    if (warOn && interest > 0) { n.PublicDebt += interest; b.BondsHeld += interest; if (b.Cash.Balance - b.Deposits * S.BankReserveRatioBp / 10000 < interest) n.unpaidThisMonth = true; }
                }
                foreach (var t in n.towns)
                {
                    // borrowing covers a cash shortfall in a slump (about a month's spending), not a cushion
                    long floor = t.spendEma * 30 + 300L * t.Population;
                    if (S.PublicBorrowing && t.Treasury.Balance < floor && t.UnemploymentBp > S.BorrowAboveUnemploymentBp)
                    {
                        long excess = b.Cash.Balance - b.Deposits * S.BankReserveRatioBp / 10000;
                        long amt = Math.Min(floor - t.Treasury.Balance, excess);
                        if (amt > 0) { Ledger.Transfer(b.Cash, t.Treasury, amt, "public borrowing"); n.PublicDebt += amt; b.BondsHeld += amt; }
                    }
                    // in better times the debt is paid down before anything goes back to residents
                    else if (n.PublicDebt > 0 && t.Treasury.Balance > floor * 2)
                    {
                        long repay = Math.Min(n.PublicDebt, (t.Treasury.Balance - floor * 2) / 2);
                        if (repay > 0) { Ledger.Transfer(t.Treasury, b.Cash, repay, "public debt repaid"); n.PublicDebt -= repay; b.BondsHeld -= repay; }
                    }
                }
                // the nation's own surplus (its tax share, tariffs, seigniorage) pays down the debt before it is granted out
                long nSpare = n.Treasury.Balance - n.Reserve;
                if (n.PublicDebt > 0 && nSpare > 0)
                {
                    long repay = Math.Min(n.PublicDebt, nSpare);
                    Ledger.Transfer(n.Treasury, b.Cash, repay, "public debt repaid"); n.PublicDebt -= repay; b.BondsHeld -= repay;
                }
            }
            // towns keep about four months of spending; a surplus beyond that goes back to residents as an equal payment per head
            foreach (var t in towns)
            {
                long keep = t.spendEma * 120 + 1000L * t.Population;
                long spare = t.Treasury.Balance - keep;
                int heads = 0; foreach (var f in t.families) heads += f.members.Count;
                if (spare <= 0 || heads == 0 || (t.Nation != null && t.Nation.PublicDebt > 0)) continue; // no rebates while the nation owes money
                long perHead = spare / 2 / heads; if (perHead <= 0) continue;
                foreach (var f in t.families) if (f.members.Count > 0) { PayFamily(t.Treasury, f, perHead * f.members.Count, "tax rebate"); t.rebatesTotal += perHead * f.members.Count; }
            }
            DebtWatch();
        }

        /// <summary>Monthly: the central bank sets the rate from inflation and unemployment (if automatic) and adds reserves (if money grows).</summary>
        void CentralBank()
        {
            foreach (var n in nations)
            {
                var b = n.Bank; if (b == null) continue;
                if (S.AutomaticRate)
                {
                    long pop = 0, infl = 0, unemp = 0;
                    foreach (var t in n.towns) { pop += t.Population; infl += (long)t.InflationBp * t.Population; unemp += (long)t.UnemploymentBp * t.Population; }
                    if (pop > 0)
                    {
                        infl /= pop; unemp /= pop;
                        long rate = S.NeutralRateBp + infl + (infl - S.InflationTargetBp) / 2 - (unemp - 500) / 2;
                        b.PolicyRateBp = (int)Clamp(rate, 0, 2500);
                    }
                }
                long growthBp = S.MoneyGrowthPerYearBp;
                if (S.AutomaticRate && growthBp > 0) { long pi = 0, pp = 0; foreach (var t in n.towns) { pi += (long)t.InflationBp * t.Population; pp += t.Population; } if (pp > 0) growthBp = Clamp(growthBp + (S.InflationTargetBp - pi / pp) / 2, 0, 2000); }
                if (growthBp > 0)
                {
                    long money = 0; foreach (var t in n.towns) { foreach (var f in t.families) money += f.Cash + f.Deposit; foreach (var f in t.firms) money += f.Cash.Balance; }
                    long add = money * growthBp / 120000;
                    // new money reaches the economy as seigniorage: the central bank remits it to the national treasury, which spends it through grants
                    if (add > 0) Ledger.Issue(n.Treasury, add, "central bank seigniorage day " + Day);
                }
            }
        }
    }
}
