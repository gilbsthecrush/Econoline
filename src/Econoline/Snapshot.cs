using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>A plain, detached copy of the world's state at the end of a day, for reports, UIs and saves.</summary>
    public sealed class DaySnapshot
    {
        public int Day;
        public long TotalMoney, MoneyIssued, MoneyRetired;
        public bool MoneyConserved, GoodsConserved;
        public string ConservationError;
        /// <summary>Value of today's production at opening prices (real output).</summary>
        public long OutputValue;
        /// <summary>Value of today's production at today's prices (nominal output).</summary>
        public long OutputValueNominal;
        public long NationTreasury;
        public int TradeLegsToday;
        public int Population, Families, Firms, Workforce, Employed;
        /// <summary>Inequality of wealth per head across families, in bp (0 = equal, 10000 = one family has all).</summary>
        public int GiniBp;
        public List<TownSnapshot> Towns = new List<TownSnapshot>();
        public List<FirmSnapshot> FirmList = new List<FirmSnapshot>();
        public List<TraderSnapshot> Traders = new List<TraderSnapshot>();
        public List<NationSnapshot> Nations = new List<NationSnapshot>();
        public List<BankSnapshot> Banks = new List<BankSnapshot>();
        public Dictionary<string, long> Spoiled = new Dictionary<string, long>();
        public int TechnologyBp;
        public Dictionary<string, long> Produced = new Dictionary<string, long>();
        public Dictionary<string, long> Consumed = new Dictionary<string, long>();
        /// <summary>Goods destroyed by fighting today.</summary>
        public Dictionary<string, long> Destroyed = new Dictionary<string, long>();
        /// <summary>Wars going on today, as "attacker>defender".</summary>
        public List<string> Wars = new List<string>();
        /// <summary>Measures of the modules that are on (<see cref="World.Measures"/> with a module): a row for the world, then each nation, then each town.</summary>
        public double[][] Modules;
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
        public long Treasury, TariffsCollected, ExportLevies, PublicDebt;
        public int Population, TariffBp;
        public bool OpenBorders;
        // war
        public int Soldiers, ArmyTarget, MoraleBp, SupplyBp, DraftBp, Defaults;
        public string ArmyLocation, ArmyGoal, AtWarWith;
        public bool CutOff, InBattle;
        public long ArmyCash, Killed, Wounded, Deserted, CivilianWarDeaths, RefugeesOut, Bonds, MoneyPrinted, WarSpending, ReparationsPaid, ReparationsReceived;
    }

    public sealed class TownSnapshot
    {
        public string Id, Name, Nation;
        public int Population, Workforce, Employed, Unemployed, Vacancies, Families;
        public int UnemploymentBp, InflationBp, GiniBp, WeatherBp;
        public long Wage, Cpi, Treasury, HouseholdCash, Deposits, TaxToday, PublicPayroll, Benefits, TillCash;
        public int EmploymentBp, PublicServiceBp, PublicWorkers;
        public long NeedUnits, UnmetUnits;
        public int Firms, FirmsOpened, FirmsClosed, FirmsSold;
        public long Births, Deaths, BirthsToday, DeathsToday, HungerDeathsToday, MigratedIn, MigratedOut;
        public int AvgProductivityBp, MedianAge;
        // war
        public string OccupiedBy;
        public bool BattleToday, Besieged;
        public long RefugeesIn, RefugeesOut, CivilianWarDeaths, WarDamage;
        public int FirmsDestroyed;
        public List<GoodSnapshot> Goods = new List<GoodSnapshot>();
        /// <summary>Families grouped by class (the town's strata, assigned by wealth rank).</summary>
        public List<HouseholdSnapshot> Households = new List<HouseholdSnapshot>();
    }

    public sealed class GoodSnapshot
    {
        public string Good;
        /// <summary>Retail = average paid, Wholesale = producers' average ask, Bid = cheapest ask.</summary>
        public long Retail, Wholesale, Bid, Stock, Target, Sold, Bought, Unmet;
        public int Sellers;
    }

    public sealed class HouseholdSnapshot
    {
        public string Id, Name;
        public int Population, Workforce, Families, Employed;
        public long Cash, CashPerHead, Income, Spent, Discretionary, NeedUnits, UnmetUnits, Deposit, WealthPerHead;
        public long Births, Deaths, MigratedIn, MigratedOut, MovedUp, MovedDown;
    }

    public sealed class FirmSnapshot
    {
        public string Id, Town, Recipe, Good, Name, Kind, Owner;
        public long Batches, Output, Minutes, Revenue, Cost, Cash, Unsold, Price, Profit;
        public int Workers, Vacancies, ProductivityBp, UtilisationBp, FoundedDay, Owners, KnowHowBp;
        public long WageOffer, Equipment, Debt;
    }

    public sealed class TraderSnapshot
    {
        public string Id, Location, Destination;
        public int DaysLeft;
        public long Cash, CargoUnits;
        /// <summary>Transport fuel in the tank (0 when the world has no transport fuel).</summary>
        public long Fuel;
    }

    public sealed partial class World
    {
        /// <summary>Gini coefficient (bp) of wealth per head, over families weighted by size.</summary>
        public static int Gini(IEnumerable<(long perHead, int weight)> rows)
        {
            var list = rows.Where(r => r.weight > 0).ToArray(); Array.Sort(list, ByWealth);
            return SortedGini(list);
        }

        static int ByWealth((long perHead, int weight) a, (long perHead, int weight) b) { int c = a.perHead.CompareTo(b.perHead); return c != 0 ? c : a.weight.CompareTo(b.weight); }

        /// <summary>Joins two lists already in order of wealth.</summary>
        static (long perHead, int weight)[] Merged((long perHead, int weight)[] a, (long perHead, int weight)[] b)
        {
            var m = new (long perHead, int weight)[a.Length + b.Length];
            for (int i = 0, j = 0, k = 0; k < m.Length; k++) m[k] = j >= b.Length || (i < a.Length && ByWealth(a[i], b[j]) <= 0) ? a[i++] : b[j++];
            return m;
        }

        static int SortedGini((long perHead, int weight)[] list)
        {
            double total = 0, n = 0; foreach (var r in list) { total += (double)Math.Max(0, r.perHead) * r.weight; n += r.weight; }
            if (total <= 0 || n <= 0) return 0;
            double cum = 0, area = 0;
            foreach (var r in list) { double v = (double)Math.Max(0, r.perHead) * r.weight; area += (cum + v / 2) * r.weight; cum += v; }
            return (int)Math.Round((1 - 2 * area / (n * total)) * 10000);
        }

        /// <summary>Copies the current state into a <see cref="DaySnapshot"/>.</summary>
        public DaySnapshot Snapshot() => Snapshot(Ledger.Check() ?? GoodsLedger.Check());

        internal DaySnapshot Snapshot(string fault)
        {
            var s = new DaySnapshot { Day = Day, TotalMoney = fault == null ? Ledger.TotalIssued : Ledger.TotalMoney(), MoneyIssued = Ledger.TotalIssued, MoneyRetired = Ledger.TotalRetired, TechnologyBp = TechnologyBp };
            bool goodsFault = fault != null && (fault.StartsWith("Good ") || fault.StartsWith("Negative stock"));
            s.MoneyConserved = fault == null || goodsFault; s.GoodsConserved = fault == null || !goodsFault; s.ConservationError = fault;
            foreach (var n in nations)
            {
                s.NationTreasury += n.Treasury.Balance;
                s.Nations.Add(new NationSnapshot { Id = n.Id, Name = n.Name, Treasury = n.Treasury.Balance, Population = n.Population, TariffBp = n.TariffBp, OpenBorders = n.OpenBorders, TariffsCollected = n.TariffsCollected, ExportLevies = n.ExportLevies, PublicDebt = n.PublicDebt,
                    Soldiers = n.Army?.Size ?? 0, ArmyTarget = n.Army?.TargetSize ?? 0, MoraleBp = n.Army?.MoraleBp ?? 0, SupplyBp = n.Army?.SupplyBp ?? 0, DraftBp = n.DraftBp, Defaults = n.Defaults,
                    ArmyLocation = n.Army?.Location.Id, ArmyGoal = n.Army == null ? null : n.Army.Retreating ? "retreat" : n.Army.Goal, CutOff = n.Army?.CutOff ?? false, InBattle = n.Army?.InBattle ?? false,
                    AtWarWith = string.Join(" ", nations.Where(o => AtWar(n, o)).Select(o => o.Id)),
                    ArmyCash = n.Army?.Cash.Balance ?? 0, Killed = n.Army?.Killed ?? 0, Wounded = n.Army?.Wounded ?? 0, Deserted = n.Army?.Deserted ?? 0, CivilianWarDeaths = n.CivilianWarDeaths, RefugeesOut = n.RefugeesOut,
                    Bonds = n.BondsOutstanding, MoneyPrinted = n.MoneyPrinted, WarSpending = n.WarSpending, ReparationsPaid = n.ReparationsPaid, ReparationsReceived = n.ReparationsReceived });
            }
            foreach (var b in banks)
                s.Banks.Add(new BankSnapshot
                {
                    Nation = b.Nation.Id, Name = b.Name, Cash = b.Cash.Balance, Deposits = b.Deposits, Loans = b.LoansOutstanding, Equity = b.Equity, LentToday = b.lentToday,
                    WrittenOffToday = b.writtenOffToday, WrittenOff = b.WrittenOff, UnpaidWithdrawals = b.UnpaidWithdrawalsToday, PolicyRateBp = b.PolicyRateBp, Defaults = b.Defaults, LoanCount = b.loans.Count,
                });
            foreach (var good in goods)
            {
                s.Produced[good.Id] = producedToday[good.Index]; s.Destroyed[good.Id] = destroyedToday == null ? 0 : destroyedToday[good.Index]; s.Consumed[good.Id] = consumedToday[good.Index]; s.Spoiled[good.Id] = spoiledToday[good.Index];
                s.OutputValue += producedToday[good.Index] * good.BasePrice;
                long avg = 0; int c = 0; foreach (var t in towns) if (t.avgPrice[good.Index] > 0) { avg += t.avgPrice[good.Index]; c++; }
                s.OutputValueNominal += producedToday[good.Index] * (c > 0 ? avg / c : good.BasePrice);
            }
            for (int i = TradeLog.Count - 1; i >= 0 && TradeLog[i].Day == Day; i--) if (TradeLog[i].Action == "buy") s.TradeLegsToday++;
            var townParts = new TownSnapshot[towns.Count]; var firmParts = new List<FirmSnapshot>[towns.Count]; var wealth = new (long perHead, int weight)[towns.Count][];
            SideBySide(towns.Count, k =>
            {
                var t = towns[k]; var firmList = firmParts[k] = new List<FirmSnapshot>(t.firms.Count);
                var ts = townParts[k] = new TownSnapshot
                {
                    Id = t.Id, Name = t.Name, Nation = t.Nation?.Id, Population = t.Population, Workforce = t.Workforce, Employed = t.Employed, Unemployed = t.Unemployed,
                    Vacancies = t.OpenVacancies, Families = t.families.Count, UnemploymentBp = t.UnemploymentBp, InflationBp = t.InflationBp, WeatherBp = t.WeatherBp,
                    Wage = t.Wage, Cpi = t.Cpi, Treasury = t.Treasury.Balance, TaxToday = t.taxToday, PublicPayroll = t.publicPayToday, Benefits = t.benefitsToday,
                    TillCash = t.Market.Shop?.Cash.Balance ?? 0, EmploymentBp = t.Workforce <= 0 ? 0 : (int)((long)t.Employed * 10000 / t.Workforce),
                    PublicWorkers = t.Public.workers.Count, NeedUnits = t.needToday, UnmetUnits = t.unmetNeedToday, Firms = t.firms.Count, FirmsOpened = t.FirmsOpened, FirmsClosed = t.FirmsClosed, FirmsSold = t.FirmsSold,
                    Births = t.Births, Deaths = t.Deaths, BirthsToday = t.birthsToday, DeathsToday = t.deathsToday, HungerDeathsToday = t.hungerDeathsToday, MigratedIn = t.MigratedIn, MigratedOut = t.MigratedOut,
                    AvgProductivityBp = t.firms.Count == 0 ? 10000 : (int)t.firms.Average(f => (double)f.ProductivityBp),
                    OccupiedBy = t.OccupiedBy?.Id, BattleToday = t.BattleToday, Besieged = t.Besieged, RefugeesIn = t.RefugeesIn, RefugeesOut = t.RefugeesOut, CivilianWarDeaths = t.CivilianWarDeaths, WarDamage = t.WarDamage, FirmsDestroyed = t.FirmsDestroyed,
                };
                long pubWant = (long)t.PublicMinutesPerHead * t.Population / Math.Max(1, S.WorkMinutesPerDay);
                ts.PublicServiceBp = pubWant <= 0 ? 10000 : (int)Math.Min(10000, t.Public.workers.Count * 10000L / pubWant);
                foreach (var good in goods)
                {
                    long stock = 0, target = 0, sold = 0; int sellers = 0;
                    foreach (var f in t.sellers[good.Index]) { if (!f.Open) continue; sellers++; stock += f.Stock[good.Index]; target += f.salesEmaMilli[good.Index] * f.InventoryDays / 1000; sold += f.soldToday[good.Index]; }
                    ts.Goods.Add(new GoodSnapshot
                    {
                        Good = good.Id, Retail = t.Market.Price(good, PriceKind.Retail), Wholesale = t.Market.Price(good, PriceKind.Wholesale), Bid = t.Market.Price(good, PriceKind.Bid),
                        Stock = stock, Target = target, Sold = t.salesUnits[good.Index], Bought = producedToday[good.Index] == 0 ? 0 : 0, Unmet = t.unmetToday[good.Index], Sellers = sellers,
                    });
                }
                var ages = new List<int>();
                var town = new List<(long, int)>();
                var byClass = new Dictionary<string, HouseholdSnapshot>();
                foreach (var h in t.strata) byClass[h.Id] = new HouseholdSnapshot { Id = h.Id, Name = h.Name ?? h.Id };
                foreach (var f in t.families)
                {
                    if (f.members.Count == 0) continue;
                    ts.HouseholdCash += f.Cash; ts.Deposits += f.Deposit;
                    town.Add((f.Wealth / f.members.Count, f.members.Count));
                    if (!byClass.TryGetValue(f.Class ?? "", out var hs)) byClass[f.Class ?? ""] = hs = new HouseholdSnapshot { Id = f.Class ?? "", Name = f.Class ?? "" };
                    hs.Families++; hs.Population += f.members.Count; hs.Cash += f.Cash; hs.Deposit += f.Deposit; hs.Income += f.incomeToday; hs.Spent += f.spentToday;
                    hs.Discretionary += f.discretionaryToday; hs.NeedUnits += f.needUnitsToday; hs.UnmetUnits += f.unmetUnitsToday;
                    foreach (var p in f.members) { ages.Add(p.AgeYears); if (p.WantsWork && p.AgeYears >= S.AdultAge && p.AgeYears < S.RetirementAge) { hs.Workforce++; if (p.Employer != null) hs.Employed++; } }
                }
                foreach (var hs in byClass.Values)
                {
                    hs.CashPerHead = hs.Population <= 0 ? 0 : hs.Cash / hs.Population;
                    hs.WealthPerHead = hs.Population <= 0 ? 0 : (hs.Cash + hs.Deposit) / hs.Population;
                    ts.Households.Add(hs);
                }
                ages.Sort(); ts.MedianAge = ages.Count == 0 ? 0 : ages[ages.Count / 2];
                wealth[k] = town.ToArray(); Array.Sort(wealth[k], ByWealth); ts.GiniBp = SortedGini(wealth[k]);
                foreach (var f in t.firms)
                {
                    var g = f.Recipe?.MainOutput;
                    long unsold = 0; if (g != null) unsold = f.Stock[g.Index]; else for (int i = 0; i < goods.Count; i++) unsold += f.Stock[i];
                    firmList.Add(new FirmSnapshot
                    {
                        Id = f.Id, Town = t.Id, Recipe = f.Recipe?.Id ?? "shop", Good = g?.Id ?? "", Name = f.Name, Kind = f.Kind.ToString().ToLowerInvariant(), Owner = f.OwnerId,
                        Batches = f.BatchesToday, Output = f.OutputToday, Minutes = f.MinutesToday, Revenue = f.RevenueToday, Cost = f.CostToday, Cash = f.Cash.Balance, Unsold = unsold,
                        Price = g != null ? f.Price[g.Index] : 0, Profit = f.profitEma, Workers = f.workers.Count, Vacancies = f.Vacancies, ProductivityBp = f.ProductivityBp, UtilisationBp = f.UtilisationBp,
                        FoundedDay = f.FoundedDay, WageOffer = f.WageOffer, Equipment = f.EquipmentUnits(capitalIdx), Debt = f.Debt, Owners = f.partners.Count + 1, KnowHowBp = f.KnowHowBp,
                    });
                }
            });
            for (int k = 0; k < towns.Count; k++)
            {
                var t = towns[k]; s.Towns.Add(townParts[k]); s.FirmList.AddRange(firmParts[k]);
                s.Population += t.Population; s.Families += t.families.Count; s.Firms += t.firms.Count; s.Workforce += t.Workforce; s.Employed += t.Employed;
            }
            for (int step = 1; step < towns.Count; step *= 2) for (int k = 0; k + step < towns.Count; k += step * 2) wealth[k] = Merged(wealth[k], wealth[k + step]);
            s.GiniBp = towns.Count == 0 ? 0 : SortedGini(wealth[0]);
            s.Modules = ModuleValues();
            foreach (var w in wars) if (w.Active) s.Wars.Add(w.Attacker.Id + ">" + w.Defender.Id);
            foreach (var tr in traders)
            {
                long cargo = 0; for (int i = 0; i < goods.Count; i++) cargo += tr.Cargo[i];
                s.Traders.Add(new TraderSnapshot { Id = tr.Id, Location = tr.Location.Id, Destination = tr.Destination?.Id, DaysLeft = tr.DaysLeft, Cash = tr.Cash.Balance, CargoUnits = cargo, Fuel = fuelIdx >= 0 && tr.tank != null ? tr.tank[fuelIdx] : 0 });
            }
            return s;
        }
    }
}
