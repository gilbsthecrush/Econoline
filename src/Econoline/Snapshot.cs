using System.Linq;
using System.Collections.Generic;

namespace Econoline
{
    /// <summary>A plain, detached copy of the world's state at the end of a day, for reports, UIs and saves.</summary>
    public sealed class DaySnapshot
    {
        public int Day;
        public long TotalMoney, MoneyIssued;
        public bool MoneyConserved, GoodsConserved;
        public string ConservationError;
        /// <summary>Value of today's production at base prices ("GDP-ish").</summary>
        public long OutputValue;
        public long NationTreasury;
        public int TradeLegsToday;
        public List<TownSnapshot> Towns = new List<TownSnapshot>();
        public List<FirmSnapshot> Firms = new List<FirmSnapshot>();
        public List<TraderSnapshot> Traders = new List<TraderSnapshot>();
        public List<NationSnapshot> Nations = new List<NationSnapshot>();
        public List<BankSnapshot> Banks = new List<BankSnapshot>();
        public Dictionary<string, long> Spoiled = new Dictionary<string, long>();
        /// <summary>Technology level in bp (10000 at the start).</summary>
        public int TechnologyBp;
        public Dictionary<string, long> Produced = new Dictionary<string, long>();
        public Dictionary<string, long> Consumed = new Dictionary<string, long>();
    }

    public sealed class BankSnapshot
    {
        public string Nation, Name;
        public long Cash, Deposits, Loans, Equity, LentToday, WrittenOffToday, WrittenOff, UnpaidWithdrawals;
        public int PolicyRateBp, Defaults, LoanCount;
    }

    public sealed class NationSnapshot
    {
        public string Id, Name;
        public long Treasury, TariffsCollected;
        public int Population, TariffBp;
        public bool OpenBorders;
    }

    public sealed class TownSnapshot
    {
        public string Id, Name, Nation;
        public int UnemploymentBp;
        public long ServiceMinutes;
        public int Population, Workforce;
        public long Wage, Treasury, TillCash, HouseholdCash, TaxToday, PublicPayroll;
        /// <summary>Share of the workforce's minutes employed today, in bp.</summary>
        public int EmploymentBp;
        /// <summary>Share of public-service minutes staffed today, in bp.</summary>
        public int PublicServiceBp;
        public long NeedUnits, UnmetUnits;
        public int Firms, FirmsOpened, FirmsClosed;
        /// <summary>Average output multiplier from equipment across firms, in bp.</summary>
        public int AvgProductivityBp;
        public List<GoodSnapshot> Goods = new List<GoodSnapshot>();
        public List<HouseholdSnapshot> Households = new List<HouseholdSnapshot>();
    }

    public sealed class GoodSnapshot
    {
        public string Good;
        public long Retail, Wholesale, Bid, Stock, Target, Sold, Bought;
    }

    public sealed class HouseholdSnapshot
    {
        public string Id, Name;
        public int Population, Workforce;
        public long Cash, CashPerHead, Income, Spent, Discretionary, NeedUnits, UnmetUnits;
        public long Births, Deaths, MigratedIn, MigratedOut, MovedUp, MovedDown;
        public long Deposit;
    }

    public sealed class FirmSnapshot
    {
        public string Id, Town, Recipe, Good;
        public long Batches, Output, Minutes, Revenue, Cost, Cash, Unsold;
        public string Name;
        public int MaxWorkers, ProductivityBp, UtilisationBp, FoundedDay;
        public long Equipment, Debt;
    }

    public sealed class TraderSnapshot
    {
        public string Id, Location, Destination;
        public int DaysLeft;
        public long Cash, CargoUnits;
    }

    public sealed partial class World
    {
        /// <summary>Copies the current state into a <see cref="DaySnapshot"/>.</summary>
        public DaySnapshot Snapshot()
        {
            var s = new DaySnapshot { Day = Day, TotalMoney = Ledger.TotalMoney(), MoneyIssued = Ledger.TotalIssued };
            string m = Ledger.Check(), g = GoodsLedger.Check();
            s.MoneyConserved = m == null; s.GoodsConserved = g == null; s.ConservationError = m ?? g;
            foreach (var n in nations)
            {
                s.NationTreasury += n.Treasury.Balance;
                s.Nations.Add(new NationSnapshot { Id = n.Id, Name = n.Name, Treasury = n.Treasury.Balance, Population = n.Population, TariffBp = n.TariffBp, OpenBorders = n.OpenBorders, TariffsCollected = n.TariffsCollected });
            }
            s.TechnologyBp = TechnologyBp;
            foreach (var b in banks)
                s.Banks.Add(new BankSnapshot
                {
                    Nation = b.Nation.Id, Name = b.Name, Cash = b.Cash.Balance, Deposits = b.Deposits, Loans = b.LoansOutstanding, Equity = b.Equity, LentToday = b.lentToday,
                    WrittenOffToday = b.writtenOffToday, WrittenOff = b.WrittenOff, UnpaidWithdrawals = b.UnpaidWithdrawalsToday, PolicyRateBp = b.PolicyRateBp, Defaults = b.Defaults, LoanCount = b.loans.Count,
                });
            foreach (var good in goods)
            {
                s.Produced[good.Id] = producedToday[good.Index]; s.Consumed[good.Id] = consumedToday[good.Index]; s.Spoiled[good.Id] = spoiledToday[good.Index];
                s.OutputValue += producedToday[good.Index] * good.BasePrice;
            }
            foreach (var e in TradeLog) if (e.Day == Day) s.TradeLegsToday++;
            foreach (var t in towns)
            {
                var ts = new TownSnapshot
                {
                    Id = t.Id, Name = t.Name, Population = t.Population, Nation = t.Nation?.Id, UnemploymentBp = t.UnemploymentBp, ServiceMinutes = t.serviceMinutes, Workforce = t.Workforce, Wage = t.Wage,
                    Treasury = t.Treasury.Balance, TillCash = t.Market.Till.Balance, TaxToday = t.taxToday, PublicPayroll = t.publicPayToday,
                    EmploymentBp = t.EmploymentBp(Settings.WorkMinutesPerDay),
                    PublicServiceBp = t.publicWanted <= 0 ? 10000 : (int)(t.publicMinutes * 10000 / t.publicWanted),
                    Firms = t.firms.Count, FirmsOpened = t.FirmsOpened, FirmsClosed = t.FirmsClosed,
                    AvgProductivityBp = t.firms.Count == 0 ? 10000 : (int)t.firms.Average(f => (double)f.ProductivityBp),
                };
                foreach (var good in goods)
                {
                    var mk = t.Market;
                    ts.Goods.Add(new GoodSnapshot
                    {
                        Good = good.Id, Retail = mk.Price(good, PriceKind.Retail), Wholesale = mk.Price(good, PriceKind.Wholesale), Bid = mk.Price(good, PriceKind.Bid),
                        Stock = mk.Stock[good.Index], Target = mk.target[good.Index], Sold = mk.soldToday[good.Index], Bought = mk.boughtToday[good.Index],
                    });
                }
                foreach (var h in t.households)
                {
                    ts.HouseholdCash += h.Cash; ts.NeedUnits += h.NeedUnitsToday; ts.UnmetUnits += h.UnmetUnitsToday;
                    ts.Households.Add(new HouseholdSnapshot
                    {
                        Id = h.Id, Name = h.Name, Population = h.Population, Workforce = h.Workforce, Cash = h.Cash, CashPerHead = h.CashPerHead,
                        Income = h.IncomeToday, Spent = h.SpentToday, Discretionary = h.DiscretionaryToday, NeedUnits = h.NeedUnitsToday, UnmetUnits = h.UnmetUnitsToday,
                        Births = h.Births, Deaths = h.Deaths, MigratedIn = h.MigratedIn, MigratedOut = h.MigratedOut, MovedUp = h.MovedUp, MovedDown = h.MovedDown,
                        Deposit = h.Deposit,
                    });
                }
                s.Towns.Add(ts);
                foreach (var f in t.firms)
                    s.Firms.Add(new FirmSnapshot
                    {
                        Id = f.Id, Town = t.Id, Recipe = f.Recipe.Id, Good = f.Recipe.MainOutput.Id, Batches = f.BatchesToday, Output = f.OutputToday,
                        Minutes = f.MinutesToday, Revenue = f.RevenueToday, Cost = f.CostToday, Cash = f.Cash.Balance, Unsold = f.Stock[f.Recipe.MainOutput.Index],
                        Name = f.Name, MaxWorkers = f.MaxWorkers, ProductivityBp = f.ProductivityBp, UtilisationBp = f.UtilisationBp, FoundedDay = f.FoundedDay,
                        Equipment = f.EquipmentUnits(capitalIdx), Debt = f.Debt,
                    });
            }
            foreach (var tr in traders)
            {
                long cargo = 0; for (int i = 0; i < goods.Count; i++) cargo += tr.Cargo[i];
                s.Traders.Add(new TraderSnapshot { Id = tr.Id, Location = tr.Location.Id, Destination = tr.Destination?.Id, DaysLeft = tr.DaysLeft, Cash = tr.Cash.Balance, CargoUnits = cargo });
            }
            return s;
        }
    }
}
