using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    // Traders: merchants who buy where goods are cheap and carry them to where merchants will pay more.
    public sealed partial class World
    {
        void Trade()
        {
            foreach (var tr in traders)
            {
                if (tr.OnRoad)
                {
                    tr.DaysLeft--;
                    if (tr.DaysLeft > 0) continue;
                    tr.Location = tr.Destination; tr.Destination = null; tr.stuckDays = 0; tr.askPrice = 0; tr.Location.sellersDirty = true;
                }
                bool loaded = false; for (int g = 0; g < goods.Count; g++) if (tr.Cargo[g] > 0) loaded = true;
                if (loaded) SellCargo(tr); else PlanTrip(tr);
                if (Day % 30 == 0 && tr.Cash.Balance > tr.openingCash * 3 / 2)
                {
                    long div = (tr.Cash.Balance - tr.openingCash) / 2;
                    if (tr.Owner != null && tr.Owner.members.Count > 0) PayOwner(tr.Cash, tr.Owner, div, "trade profit");
                    else Ledger.Transfer(tr.Cash, tr.Home.Treasury, div, "trade profit");
                }
            }
        }

        void SellCargo(Trader tr)
        {
            var t = tr.Location;
            bool foreign = tr.loadedIn != null && tr.loadedIn.Nation != t.Nation && t.Nation != null;
            for (int g = 0; g < goods.Count; g++)
            {
                long have = tr.Cargo[g]; if (have <= 0) continue;
                long retail = ShortagePrice(t, g);
                if (tr.askPrice <= 0)
                {
                    // a merchant arriving in town prices against the cheapest seller already there, not just the town average
                    long rival = long.MaxValue; foreach (var f in t.sellers[g]) if (f.Open && f.Stock[g] > 0 && f.Price[g] > 0) rival = Math.Min(rival, f.Price[g]);
                    long target = rival == long.MaxValue ? retail : Math.Min(retail, rival * 99 / 100);
                    tr.askPrice = Math.Max(1, target * 10000 / (10000 + S.MerchantMarginBp));
                }
                var buyers = t.firms.Where(f => f.Open && f.Kind == FirmKind.Shop).ToList();
                foreach (var f in t.firms) if (f.Open && f.Kind == FirmKind.Producer && (f.Recipe.Inputs.Any(i => i.Key.Index == g) || f.Recipe.MainOutput.Index == g)) buyers.Add(f);
                foreach (var b in buyers)
                {
                    if (have <= 0) break;
                    bool resell = b.Kind == FirmKind.Shop || b.Recipe.MainOutput.Index == g; // a maker of the good restocks wholesale, like a shop
                    long bid = b.Kind == FirmKind.Shop ? MerchantBid(b, goods[g]) : resell ? Math.Max(1, b.Price[g] * 10000 / (10000 + S.MerchantMarginBp)) : (b.costEma[g] > 0 ? b.costEma[g] * 11 / 10 : retail);
                    if (bid < tr.askPrice && tr.stuckDays < 30) continue;
                    long price = tr.stuckDays < 30 ? tr.askPrice : Math.Min(tr.askPrice, bid);
                    long room = Math.Max(10, b.salesEmaMilli[g] * b.InventoryDays * 2 / 1000 - b.Stock[g]);
                    if (!resell) room = Math.Max(10, b.outputEmaMilli * b.InventoryDays / 1000);
                    long n = Math.Min(Math.Min(have, room), Math.Max(0, b.Cash.Balance - b.wageBillEma * 3) / Math.Max(1, price));
                    if (n <= 0) continue;
                    Ledger.Transfer(b.Cash, tr.Cash, n * price, "import");
                    GoodsLedger.Move(tr.Cargo, b.Stock, g, n);
                    AddCost(b, goods[g], n, n * price);
                    if (b.Kind == FirmKind.Shop && b.Price[g] <= 0) b.Price[g] = Math.Max(retail, price * (10000 + S.MerchantMarginBp) / 10000);
                    t.salesUnits[g] += 0;
                    long tariff = foreign && t.Nation.TariffBp > 0 ? Math.Min(tr.Cash.Balance, n * price * t.Nation.TariffBp / 10000) : 0;
                    if (tariff > 0) { Ledger.Transfer(tr.Cash, t.Nation.Treasury, tariff, "tariff"); t.Nation.TariffsCollected += tariff; }
                    TradeLog.Add(new TradeEvent { Day = Day, Trader = tr.Id, Action = "sell", Town = t.Id, Good = goods[g].Id, Quantity = n, UnitPrice = price, Total = n * price });
                    have -= n;
                }
                // what no merchant took goes on the trader's own stall, at about the town's retail price (falling while it does not sell)
                if (have > 0) { long sp = Math.Max(1, tr.askPrice * (10000 + S.MerchantMarginBp) / 10000); if (tr.stall.Price[g] != sp) { if (tr.stall.Price[g] <= 0) t.sellersDirty = true; tr.stall.Price[g] = sp; } }
                if (have > 0)
                {
                    tr.stuckDays++;
                    tr.askPrice = Math.Max(1, tr.askPrice - tr.askPrice * 300 / 10000);
                    if (tr.stuckDays > 60) { ConsumeGoods(tr.Cargo, g, have); tr.stuckDays = 0; }
                }
            }
        }

        /// <summary>What a merchant expects to get for good g in town t: the going price, plus up to half again while buyers there go without.</summary>
        long ShortagePrice(Town t, int g)
        {
            long retail = t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice;
            long unmet = t.unmetEmaMilli[g], sold = t.salesEmaMilli[g];
            return unmet <= 0 ? retail : retail + retail * unmet / (unmet + sold) / 2;
        }

        /// <summary>The best trip a carrier could make from town t right now: profit per day on the road, for an empty carrier of the standard size.</summary>
        long BestTripPerDay(Town here, long capacity, int speed, long cash)
        {
            long best = 0; long wageHour = Math.Max(1, here.Wage);
            foreach (var r in routes)
            {
                var dest = r.Other(here);
                if (dest == null || r.ClosedUntilDay >= Day || !BordersAllow(here, dest)) continue;
                int days = (r.DistanceKm + speed - 1) / speed;
                bool foreign = here.Nation != dest.Nation && dest.Nation != null;
                for (int g = 0; g < goods.Count; g++)
                {
                    long buy = long.MaxValue, avail = 0;
                    foreach (var s in here.sellers[g]) { long spare = s.Stock[g] - s.salesEmaMilli[g] * 3 / 1000; if (s.Open && spare > 0) { buy = Math.Min(buy, s.Price[g]); avail += spare; } }
                    if (buy == long.MaxValue) continue;
                    if (foreign && here.Nation != null) buy = Math.Max(buy, here.Nation.ExportPrice(g));
                    long sell = ShortagePrice(dest, g) * 10000 / (10000 + S.MerchantMarginBp);
                    if (foreign) sell = sell * (10000 - Math.Min(9000, dest.Nation.TariffBp)) / 10000;
                    long haul = (long)S.HaulMinutesPer100UnitKm * r.DistanceKm * wageHour / 6000;
                    long rot = buy * Math.Min(10000, (long)goods[g].SpoilPerDayBp * days) / 10000;
                    long margin = sell - buy - haul - rot;
                    if (margin <= 0) continue;
                    long demand = (dest.salesEmaMilli[g] + dest.unmetEmaMilli[g]) * 10 / 1000;
                    foreach (var o in traders) if (o.Destination == dest || o.Location == dest || (o.Location == here && !o.OnRoad)) demand -= o.Capacity / 2;
                    long qty = Math.Min(Math.Min(capacity, avail / 2), Math.Min(demand, cash / Math.Max(1, buy)));
                    if (qty > 0) best = Math.Max(best, margin * qty / (2 * days));
                }
            }
            return best;
        }

        /// <summary>
        /// Haulage is a business like any other: when freight from a town pays well and the carriers there cannot take it all,
        /// a family puts up the money for a new carrier; a carrier that sits idle for months or runs through its capital is wound up.
        /// </summary>
        void CarrierEntryAndExit()
        {
            if (S.CarrierCapacity <= 0) return;
            foreach (var tr in traders.ToArray())
            {
                bool loaded = false; for (int g = 0; g < goods.Count; g++) if (tr.Cargo[g] > 0) loaded = true;
                if (loaded || tr.OnRoad) continue;
                if (tr.idle < 90 && tr.Cash.Balance * 4 >= tr.openingCash) continue;
                if (tr.Cash.Balance > 0) { if (tr.Owner != null && tr.Owner.members.Count > 0) PayOwner(tr.Cash, tr.Owner, tr.Cash.Balance, "carrier wound up"); else Ledger.Transfer(tr.Cash, tr.Home.Treasury, tr.Cash.Balance, "carrier wound up"); }
                traders.Remove(tr); tr.Location.sellersDirty = true; CarriersClosed++;
            }
            foreach (var t in towns)
            {
                long cash = S.CarrierCapacity * Math.Max(1, t.Wage) / 2;
                long perDay = BestTripPerDay(t, S.CarrierCapacity, S.CarrierSpeedKmPerDay, cash);
                // worth it when a trip pays clearly more than the owner could earn working for wages, and pays back its capital within a year
                if (perDay < DailyWage(t.Wage) * 2 || perDay * 360 < cash) continue;
                Family owner = null; long bestStake = 0;
                foreach (var fam in t.families) { if (fam.members.Count == 0) continue; long stake = fam.Wealth * (10000 - fam.RiskAversionBp / 2) / 20000; if (stake >= cash && stake > bestStake && rng.Chance(fam.EntrepreneurshipBp * 20)) { bestStake = stake; owner = fam; } }
                if (owner == null) continue;
                string id = "carrier" + (++carrierCounter) + "-" + t.Id;
                var tr = new Trader(id, t.Name + " carrier " + carrierCounter, t, Ledger.Open("trader:" + id, AccountKind.Trader), GoodsLedger.Open("trader:" + id), S.CarrierCapacity, S.CarrierSpeedKmPerDay, owner);
                tr.stall = new Firm("stall:" + id, tr.Name + " stall", t, null, FirmKind.Shop, tr.Cash, tr.Cargo, goods.Count) { Owner = owner }; tr.unitCost = new long[goods.Count];
                tr.openingCash = TakeFromFamily(owner, tr.Cash, cash, "carrier start");
                traders.Add(tr); CarriersOpened++;
                AddNews("founded", t, owner.Id + " started " + tr.Name + " in " + t.Name + " (haulage).");
            }
        }

        void PlanTrip(Trader tr)
        {
            var here = tr.Location;
            Route bestRoute = null; int bestGood = -1; long bestProfit = 0, bestQty = 0;
            long wageHour = Math.Max(1, here.Wage);
            foreach (var r in routes)
            {
                var dest = r.Other(here);
                if (dest == null || r.ClosedUntilDay >= Day || !BordersAllow(here, dest)) continue;
                int days = (r.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay;
                bool foreign = here.Nation != dest.Nation && dest.Nation != null;
                for (int g = 0; g < goods.Count; g++)
                {
                    long buy = long.MaxValue, avail = 0;
                    foreach (var s in here.sellers[g]) { long spare = s.Stock[g] - s.salesEmaMilli[g] * 3 / 1000; if (s.Open && spare > 0) { buy = Math.Min(buy, s.Price[g]); avail += spare; } }
                    if (buy == long.MaxValue) continue;
                    if (foreign && here.Nation != null) buy = Math.Max(buy, here.Nation.ExportPrice(g)); // an exporting state may set the price abroad
                    long destRetail = ShortagePrice(dest, g); // word of a shortage travels: buyers there will pay more than the last going price
                    long sell = destRetail * 10000 / (10000 + S.MerchantMarginBp);
                    if (foreign) sell = sell * (10000 - Math.Min(9000, dest.Nation.TariffBp)) / 10000;
                    long haul = (long)S.HaulMinutesPer100UnitKm * r.DistanceKm * wageHour / 6000;
                    long rot = buy * Math.Min(10000, (long)goods[g].SpoilPerDayBp * days) / 10000;
                    long margin = sell - buy - haul - rot;
                    if (margin <= 0 || margin * 10000 / Math.Max(1, buy) < S.MerchantMarginBp / 2) continue;
                    long demand = (dest.salesEmaMilli[g] + dest.unmetEmaMilli[g]) * 10 / 1000;
                    long coming = 0; foreach (var o in traders) if (o != tr && (o.Destination == dest || o.Location == dest)) coming += o.Cargo[g];
                    demand -= coming;
                    if (demand <= 0) continue;
                    long qty = Math.Min(Math.Min(tr.Capacity, avail / 2), tr.Cash.Balance / Math.Max(1, buy));
                    qty = Math.Min(qty, Math.Max(5, demand));
                    long profit = margin * qty;
                    if (qty > 0 && profit > bestProfit) { bestProfit = profit; bestRoute = r; bestGood = g; bestQty = qty; }
                }
            }
            if (bestRoute == null)
            {
                // nothing worth carrying from here: travel empty to a town where a good is cheap enough to pay for both legs back
                Route empty = null; long emptyBest = 0;
                foreach (var r in routes)
                {
                    var src = r.Other(here);
                    if (src == null || r.ClosedUntilDay >= Day || !BordersAllow(here, src)) continue;
                    int days = 2 * ((r.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
                    for (int g = 0; g < goods.Count; g++)
                    {
                        long buy = long.MaxValue, avail = 0;
                        foreach (var s in src.sellers[g]) { long spare = s.Stock[g] - s.salesEmaMilli[g] * 3 / 1000; if (s.Open && spare > 0) { buy = Math.Min(buy, s.Price[g]); avail += spare; } }
                        if (buy == long.MaxValue) continue;
                        long sell = ShortagePrice(here, g) * 10000 / (10000 + S.MerchantMarginBp);
                        long haul = 2L * S.HaulMinutesPer100UnitKm * r.DistanceKm * wageHour / 6000;
                        long rot = buy * Math.Min(10000, (long)goods[g].SpoilPerDayBp * days / 2) / 10000;
                        long margin = sell - buy - haul - rot;
                        if (margin <= 0 || margin * 10000 / Math.Max(1, buy) < S.MerchantMarginBp) continue;
                        long qty = Math.Min(Math.Min(tr.Capacity, avail / 2), tr.Cash.Balance / Math.Max(1, buy));
                        qty = Math.Min(qty, Math.Max(5, (here.salesEmaMilli[g] + here.unmetEmaMilli[g]) * 10 / 1000));
                        if (qty * margin / days > emptyBest) { emptyBest = qty * margin / days; empty = r; }
                    }
                }
                if (empty != null) { tr.Destination = empty.Other(here); tr.DaysLeft = Math.Max(1, (empty.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay); tr.idle = 0; return; }
                tr.idle++;
                if (here != tr.Home && tr.idle > 10)
                {
                    var home = routes.FirstOrDefault(r => r.Other(here) == tr.Home && r.ClosedUntilDay < Day);
                    if (home != null) { tr.Destination = tr.Home; tr.DaysLeft = (home.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay; tr.idle = 0; }
                }
                return;
            }
            long got = BusinessBuy(null, tr.Cash, tr.Cargo, here, bestGood, bestQty, tr.Cash.Balance, out long spent, 3);
            if (got <= 0) return;
            var to = bestRoute.Other(here);
            if (to.Nation != here.Nation && to.Nation != null && here.Nation != null)
            {
                long levy = Math.Min(tr.Cash.Balance, got * here.Nation.ExportPrice(bestGood) - spent);
                if (levy > 0) { Ledger.Transfer(tr.Cash, here.Nation.Treasury, levy, "export levy"); here.Nation.ExportLevies += levy; spent += levy; }
            }
            TradeLog.Add(new TradeEvent { Day = Day, Trader = tr.Id, Action = "buy", Town = here.Id, Destination = to.Id, Good = goods[bestGood].Id, Quantity = got, UnitPrice = spent / got, Total = spent });
            tr.loadedIn = here; tr.Destination = to; tr.idle = 0; tr.askPrice = 0;
            tr.unitCost[bestGood] = spent / got; Array.Clear(tr.stall.Price, 0, tr.stall.Price.Length); here.sellersDirty = true;
            tr.DaysLeft = Math.Max(1, (bestRoute.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
        }
    }
}
