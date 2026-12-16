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
                    Ledger.ChangeInto(tr.Cash, tr.Location.currency);
                }
                bool loaded = false; for (int g = 0; g < goods.Count; g++) if (tr.Cargo[g] > 0) loaded = true;
                if (loaded) SellCargo(tr); else PlanTrip(tr);
                long capital = Ledger.Convert(tr.openingCash, tr.Home.currency, tr.Cash.Currency);
                if (Day % 30 == 0 && tr.Cash.Balance > capital * 3 / 2)
                {
                    long div = (tr.Cash.Balance - capital) / 2;
                    if (tr.Owner != null && tr.Owner.members.Count > 0) PayOwners(tr.Cash, tr.Owner, tr.partners, div, "trade profit", true);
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
                // the merchant asks the going price: the shortage premium guided the trip, but charging it on top of a price that already
                // reflects the shortage would ratchet the price up with every cargo
                long retail = t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice;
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
                    // a buyer stocks up on a good that keeps when a cargo is offered well below the usual import price (wholesale inventory investment)
                    long usualAsk = Math.Max(1, retail * 10000 / (10000 + S.MerchantMarginBp)), deal = price * 10000 / usualAsk;
                    long bulk = goods[g].SpoilPerDayBp >= 300 ? 1 : deal <= 7000 ? 4 : deal <= 8500 ? 2 : 1;
                    long room = Math.Max(10, b.salesEmaMilli[g] * b.InventoryDays * 2 * bulk / 1000 - b.Stock[g]);
                    if (!resell) room = Math.Max(10, b.outputEmaMilli * b.InventoryDays / 1000 * bulk);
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
        // ---- transport fuel: carriers burn it by the km and must buy it before they leave
        long FuelUnits(Trader tr, long qty, int km) => fuelIdx < 0 ? 0 : ((qty + tr.Capacity / 4) * km * S.TransportFuelPer100UnitKmMilli / 10000 * tr.FuelUseBp + 99999) / 100000;
        /// <summary>Fuel cost per unit of cargo on a route, at the cheapest local price (a quarter load of overhead included).</summary>
        long FuelCostPerUnit(Town t, int km, int fuelUseBp)
        {
            if (fuelIdx < 0) return 0;
            long p = long.MaxValue; foreach (var s in t.sellers[fuelIdx]) if (s.Open && s.Stock[fuelIdx] > 0) p = Math.Min(p, s.Price[fuelIdx]);
            if (p == long.MaxValue) p = ShortagePrice(t, fuelIdx) * 2; // none on sale: what it would take to find some
            return p * km * S.TransportFuelPer100UnitKmMilli * 5 / 4 * fuelUseBp / 10000 / 100000;
        }
        /// <summary>Crew wages per unit carried: a bigger, faster vehicle moves more unit-km a day for the same crew (the setting is for a 3,000-unit cart at 40 km a day).</summary>
        long HaulPerUnit(int km, long wageHour, long capacity, int speed) => (long)S.HaulMinutesPer100UnitKm * km * wageHour * 120000 / (6000L * Math.Max(1, capacity * speed));
        /// <summary>Fills the tank for a trip (and the way back, if it can) and returns the most cargo the fuel aboard can carry.</summary>
        long Refuel(Trader tr, Town here, Town dest, int km, long qty, bool roundTrip)
        {
            if (fuelIdx < 0) return qty;
            if (tr.tank == null) tr.tank = GoodsLedger.Open(tr.Id + ":tank");
            // hauliers keep enough in the tank to get back and to reach the next depot (about 500 km fully loaded), so one dry town does not strand them
            // nobody sets out for a town with no fuel on sale without enough in the tank to come back from it
            long back = DryBack(tr, dest, km);
            long need = FuelUnits(tr, qty, km) + Math.Max(Math.Max(roundTrip ? FuelUnits(tr, 0, km) : 0, back), FuelUnits(tr, tr.Capacity, 500)) - tr.tank[fuelIdx];
            if (need > 0) BusinessBuy(null, tr.Cash, tr.tank, here, fuelIdx, need, tr.Cash.Balance / 3, out _);
            long have = tr.tank[fuelIdx];
            if (have >= FuelUnits(tr, qty, km) + back) return qty;
            if (have <= back) return 0;
            long most = (have - back) * 100000 / Math.Max(1, (long)km * S.TransportFuelPer100UnitKmMilli * tr.FuelUseBp / 10000) - tr.Capacity / 4;
            return Math.Max(0, Math.Min(qty, most));
        }
        /// <summary>A merchant puts at most half its cash into one load and keeps the rest as working capital (fuel, pay, the next load), so one slow sale does not ruin it.</summary>
        long CargoBudget(Trader tr) => tr.Cash.Balance / 2;
        long DryBack(Trader tr, Town dest, int km)
        {
            if (dest == null) return 0;
            foreach (var s in dest.sellers[fuelIdx]) if (s.Open && s.Stock[fuelIdx] > 0) return 0;
            return FuelUnits(tr, 0, km);
        }
        bool DriveEmpty(Trader tr, Town here, Town dest, int km)
        {
            if (fuelIdx < 0) return true;
            Refuel(tr, here, dest, km, 0, false);
            if (tr.tank[fuelIdx] < FuelUnits(tr, 0, km) + DryBack(tr, dest, km)) return false;
            Burn(tr, 0, km); return true;
        }
        /// <summary>An order from out of town that could not be filled counts as a missed sale for the local makers of the good: their sales signal includes export demand.</summary>
        void Missed(Town t, int g, long n, Firm buyer = null)
        {
            int c = 0; foreach (var s in t.sellers[g]) if (s != buyer && s.Open && s.Kind == FirmKind.Producer && s.Recipe.MainOutput.Index == g) c++;
            if (c == 0) return;
            foreach (var s in t.sellers[g]) if (s != buyer && s.Open && s.Kind == FirmKind.Producer && s.Recipe.MainOutput.Index == g) s.missedToday[g] += (n + c - 1) / c;
        }
        void Burn(Trader tr, long qty, int km) { if (fuelIdx < 0 || tr.tank == null) return; ConsumeGoods(tr.tank, fuelIdx, Math.Min(tr.tank[fuelIdx], FuelUnits(tr, qty, km))); }

        long ShortagePrice(Town t, int g)
        {
            long retail = t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice;
            long unmet = t.unmetEmaMilli[g], sold = t.salesEmaMilli[g];
            return unmet <= 0 ? retail : retail + retail * unmet / (unmet + sold) / 2;
        }

        /// <summary>The best trip a carrier could make from town t right now: profit per day on the road, for an empty carrier of the standard size.</summary>
        long BestTripPerDay(Town here, long capacity, int speed, long cash, bool sea = false, int fuelUseBp = 10000)
        {
            long best = 0; long wageHour = Math.Max(1, here.Wage);
            foreach (var r in routes)
            {
                var dest = r.Other(here);
                if (dest == null || r.Sea != sea || r.Closed(Day) || !BordersAllow(here, dest)) continue;
                int days = (r.DistanceKm + speed - 1) / speed;
                bool foreign = here.Nation != dest.Nation && dest.Nation != null;
                for (int g = 0; g < goods.Count; g++)
                {
                    long buy = long.MaxValue, avail = 0;
                    foreach (var s in here.sellers[g]) { long spare = s.Stock[g] - s.salesEmaMilli[g] * Math.Min(3, InvDays(s, g)) / 1000; if (s.Open && spare > 0) { buy = Math.Min(buy, s.Price[g]); avail += spare; } }
                    if (buy == long.MaxValue) continue;
                    if (foreign && here.Nation != null) buy = Math.Max(buy, here.Nation.ExportPrice(g));
                    long sell = At(ShortagePrice(dest, g), dest, here) * 10000 / (10000 + S.MerchantMarginBp);
                    if (foreign) sell = sell * (10000 - Math.Min(9000, dest.Nation.TariffBp)) / 10000;
                    if (r.Blockaded(Day)) sell = sell * (10000 - r.SeizeBp) / 10000; // running a blockade: expect to lose some cargoes
                    long haul = HaulPerUnit(r.DistanceKm, wageHour, capacity, speed) + FuelCostPerUnit(here, r.DistanceKm, fuelUseBp);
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
                if (tr.idle < 90 && tr.Cash.Balance * 4 >= Ledger.Convert(tr.openingCash, tr.Home.currency, tr.Cash.Currency)) continue;
                if (tr.Cash.Balance > 0) { if (tr.Owner != null && tr.Owner.members.Count > 0) PayOwners(tr.Cash, tr.Owner, tr.partners, tr.Cash.Balance, "carrier wound up", true); else Ledger.Transfer(tr.Cash, tr.Home.Treasury, tr.Cash.Balance, "carrier wound up"); }
                traders.Remove(tr); Ledger.Close(tr.Cash); tr.Cargo.Closed = true; if (tr.tank != null) tr.tank.Closed = true; tr.Location.sellersDirty = true; CarriersClosed++;
            }
            foreach (var t in towns)
            {
                StartCarrier(t, S.CarrierCapacity, S.CarrierSpeedKmPerDay, false, 10000);
                if (S.ShipCapacity > 0 && routes.Any(r => r.Sea && r.Other(t) != null)) StartCarrier(t, S.ShipCapacity, S.ShipSpeedKmPerDay, true, S.ShipFuelUseBp);
            }
        }

        void StartCarrier(Town t, int capacity, int speed, bool sea, int fuelUseBp)
        {
            {
                long cash = (long)capacity * Math.Max(1, t.Wage) / 2;
                long perDay = BestTripPerDay(t, capacity, speed, cash, sea, fuelUseBp);
                // worth it when a trip pays clearly more than the owner could earn working for wages, and pays back its capital within a year
                if (perDay < DailyWage(t.Wage) * 2 * capacity / Math.Max(1, S.CarrierCapacity) || perDay * 360 < cash) return;
                Family owner = null; long bestStake = 0;
                foreach (var fam in t.families) { if (fam.members.Count == 0) continue; long stake = fam.Wealth * (10000 - fam.RiskAversionBp / 2) / 20000; if (stake >= cash && stake > bestStake && rng.Chance(fam.EntrepreneurshipBp * 20)) { bestStake = stake; owner = fam; } }
                var group = new List<(Family family, long amount)>(); long own = cash;
                if (owner == null && PartnersOn)
                {
                    // a lorry or a ship has always been something to own in shares
                    foreach (var fam in t.families) { if (fam.members.Count == 0) continue; long stake = fam.Wealth * (10000 - fam.RiskAversionBp / 2) / 20000; if (stake * 10000 >= cash * Q.LeadStakeBp && stake > bestStake && rng.Chance(fam.EntrepreneurshipBp * 20)) { bestStake = stake; owner = fam; } }
                    if (owner != null) { group = Gather(t, owner, cash - bestStake, perDay * 360 * 10000 / Math.Max(1, cash)); own = bestStake; if (bestStake + Sum(group) < cash) owner = null; }
                }
                if (owner == null) return;
                string id = (sea ? "ship" : "carrier") + (++carrierCounter) + "-" + t.Id;
                var tr = new Trader(id, t.Name + (sea ? " shipping line " : " carrier ") + carrierCounter, t, Ledger.Open("trader:" + id, AccountKind.Trader, t.currency), GoodsLedger.Open("trader:" + id), capacity, speed, owner) { Sea = sea, FuelUseBp = fuelUseBp };
                tr.stall = new Firm("stall:" + id, tr.Name + " stall", t, null, FirmKind.Shop, tr.Cash, tr.Cargo, goods.Count) { Owner = owner }; tr.unitCost = new long[goods.Count];
                tr.openingCash = TakeFromFamily(owner, tr.Cash, own, "carrier start");
                if (group.Count > 0) tr.openingCash += JoinIn(group, tr.Cash, tr.openingCash, tr.partners, "partner's stake");
                traders.Add(tr); CarriersOpened++;
                AddNews("founded", t, "The " + owner.Surname + " family" + With(tr.partners) + (tr.partners.Count > 0 ? "," : "") + " started " + tr.Name + " in " + t.Name + " (haulage).");
            }
        }

        void PlanTrip(Trader tr)
        {
            var here = tr.Location;
            Route bestRoute = null; int bestGood = -1; long bestProfit = 0, bestQty = 0, bestWant = 0;
            long wageHour = Math.Max(1, here.Wage);
            foreach (var r in routes)
            {
                var dest = r.Other(here);
                if (dest == null || r.Sea != tr.Sea || r.Closed(Day) || !BordersAllow(here, dest)) continue;
                int days = (r.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay;
                bool foreign = here.Nation != dest.Nation && dest.Nation != null;
                for (int g = 0; g < goods.Count; g++)
                {
                    long buy = long.MaxValue, avail = 0;
                    foreach (var s in here.sellers[g]) { long spare = s.Stock[g] - s.salesEmaMilli[g] * Math.Min(3, InvDays(s, g)) / 1000; if (s.Open && spare > 0) { buy = Math.Min(buy, s.Price[g]); avail += spare; } }
                    if (buy == long.MaxValue) continue;
                    if (foreign && here.Nation != null) buy = Math.Max(buy, here.Nation.ExportPrice(g)); // an exporting state may set the price abroad
                    long destRetail = At(ShortagePrice(dest, g), dest, here); // word of a shortage travels: buyers there will pay more than the last going price
                    long sell = destRetail * 10000 / (10000 + S.MerchantMarginBp);
                    if (foreign) sell = sell * (10000 - Math.Min(9000, dest.Nation.TariffBp)) / 10000;
                    if (r.Blockaded(Day)) sell = sell * (10000 - r.SeizeBp) / 10000; // running a blockade: expect to lose some cargoes
                    long haul = HaulPerUnit(r.DistanceKm, wageHour, tr.Capacity, tr.SpeedKmPerDay) + FuelCostPerUnit(here, r.DistanceKm, tr.FuelUseBp);
                    long rot = buy * Math.Min(10000, (long)goods[g].SpoilPerDayBp * days) / 10000;
                    long margin = sell - buy - haul - rot;
                    if (margin <= 0 || margin * 10000 / Math.Max(1, buy) < S.MerchantMarginBp / 2) continue;
                    long demand = (dest.salesEmaMilli[g] + dest.unmetEmaMilli[g]) * 10 / 1000;
                    // selling well below the going price there wins more custom than the last few days' sales show: expect up to four times as much
                    long ourRetail = Math.Max(1, (buy + haul) * (10000 + S.MerchantMarginBp) / 10000);
                    if (destRetail > ourRetail) demand = demand * Math.Min(40000, destRetail * 10000 / ourRetail) / 10000;
                    long coming = 0; foreach (var o in traders) if (o != tr && (o.Destination == dest || (o.Location == dest && o.Destination == null))) coming += o.Cargo[g]; // cargo on its way out of dest is not supply for it
                    demand -= coming;
                    if (demand <= 0) continue;
                    long want = Math.Min(Math.Min(tr.Capacity, Math.Max(5, demand)), CargoBudget(tr) / Math.Max(1, buy));
                    long qty = Math.Min(Math.Min(tr.Capacity, avail / 2), CargoBudget(tr) / Math.Max(1, buy));
                    qty = Math.Min(qty, Math.Max(5, demand));
                    long profit = margin * qty;
                    if (qty > 0 && profit > bestProfit) { bestProfit = profit; bestRoute = r; bestGood = g; bestQty = qty; bestWant = want; }
                }
            }
            if (bestRoute == null)
            {
                // nothing worth carrying from here: travel empty to a town where a good is cheap enough to pay for both legs back
                Route empty = null; long emptyBest = 0;
                foreach (var r in routes)
                {
                    var src = r.Other(here);
                    if (src == null || r.Sea != tr.Sea || r.Closed(Day) || !BordersAllow(here, src)) continue;
                    int days = 2 * ((r.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
                    for (int g = 0; g < goods.Count; g++)
                    {
                        long buy = long.MaxValue, avail = 0;
                        foreach (var s in src.sellers[g]) { long spare = s.Stock[g] - s.salesEmaMilli[g] * Math.Min(3, InvDays(s, g)) / 1000; if (s.Open && spare > 0) { buy = Math.Min(buy, s.Price[g]); avail += spare; } }
                        // nothing in stock there: price the trip at what the makers ask, and if it would pay, place an order with them instead
                        bool none = buy == long.MaxValue;
                        if (none) foreach (var s in src.sellers[g]) if (s.Open && s.Kind == FirmKind.Producer && s.Recipe.MainOutput.Index == g && s.Price[g] > 0) buy = Math.Min(buy, s.Price[g]);
                        if (buy == long.MaxValue) continue;
                        if (src.Nation != null && here.Nation != src.Nation) buy = Math.Max(buy, src.Nation.ExportPrice(g));
                        buy = At(buy, src, here);
                        long sell = ShortagePrice(here, g) * 10000 / (10000 + S.MerchantMarginBp);
                        long haul = 2 * (HaulPerUnit(r.DistanceKm, wageHour, tr.Capacity, tr.SpeedKmPerDay) + FuelCostPerUnit(here, r.DistanceKm, tr.FuelUseBp));
                        long rot = buy * Math.Min(10000, (long)goods[g].SpoilPerDayBp * days / 2) / 10000;
                        long margin = sell - buy - haul - rot;
                        if (margin <= 0 || margin * 10000 / Math.Max(1, buy) < S.MerchantMarginBp) continue;
                        if (none) { Missed(src, g, Math.Min(tr.Capacity, Math.Max(5, (here.salesEmaMilli[g] + here.unmetEmaMilli[g]) * 10 / 1000))); continue; }
                        long qty = Math.Min(Math.Min(tr.Capacity, avail / 2), CargoBudget(tr) / Math.Max(1, buy));
                        qty = Math.Min(qty, Math.Max(5, (here.salesEmaMilli[g] + here.unmetEmaMilli[g]) * 10 / 1000));
                        if (qty * margin / days > emptyBest) { emptyBest = qty * margin / days; empty = r; }
                    }
                }
                if (empty != null && DriveEmpty(tr, here, empty.Other(here), empty.DistanceKm)) { here.sellersDirty = true; tr.Destination = empty.Other(here); tr.DaysLeft = Math.Max(1, (empty.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay); tr.idle = 0; return; }
                tr.idle++;
                if (here != tr.Home && tr.idle > 10)
                {
                    var home = routes.FirstOrDefault(r => r.Other(here) == tr.Home && r.Sea == tr.Sea && !r.Closed(Day));
                    if (home != null && DriveEmpty(tr, here, tr.Home, home.DistanceKm)) { here.sellersDirty = true; tr.Destination = tr.Home; tr.DaysLeft = (home.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay; tr.idle = 0; }
                }
                return;
            }
            bestQty = Refuel(tr, here, bestRoute.Other(here), bestRoute.DistanceKm, bestQty, true); // no fuel, no trip
            if (bestQty <= 0) { tr.idle++; return; }
            long got = BusinessBuy(null, tr.Cash, tr.Cargo, here, bestGood, bestQty, CargoBudget(tr), out long spent, 3);
            if (got <= 0) return;
            Burn(tr, got, bestRoute.DistanceKm);
            if (bestWant > got) Missed(here, bestGood, bestWant - got); // the makers hear that buyers from elsewhere wanted more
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
            RunBlockade(tr, bestRoute);
        }
    }
}
