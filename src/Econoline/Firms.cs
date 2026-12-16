using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    // Firms: who sells what, production, the labour market, payroll, prices, staffing, dividends, investment,
    // founding and closing. Every threshold here is a comparison an owner would make (price against cost,
    // the value of a worker against the wage, expected return against the alternative), not a rule about counts.
    public sealed partial class World
    {
        void RebuildSellers(Town t)
        {
            for (int g = 0; g < goods.Count; g++) t.sellers[g].Clear();
            foreach (var f in t.firms)
            {
                if (!f.Open) continue;
                if (f.Kind == FirmKind.Producer) { foreach (var o in f.Recipe.Outputs) if (!t.sellers[o.Key.Index].Contains(f)) t.sellers[o.Key.Index].Add(f); }
                else if (f.Kind == FirmKind.Shop) for (int g = 0; g < goods.Count; g++) if (f.Stock[g] > 0 || f.costEma[g] > 0) t.sellers[g].Add(f);
            }
            // traders in town sell what is left of their cargo at their stalls
            foreach (var tr in traders) if (!tr.OnRoad && tr.Location == t) { tr.stall.Town = t; for (int g = 0; g < goods.Count; g++) if (tr.Cargo[g] > 0 && tr.stall.Price[g] > 0) t.sellers[g].Add(tr.stall); }
            t.sellersDirty = false;
        }

        /// <summary>A sale at the seller's price: cash to the seller, goods to the buyer.</summary>
        void Sale(Firm s, Good g, long n, long price, Account buyer, Stockpile into, string memo)
        {
            if (n <= 0) return;
            Ledger.Transfer(buyer, s.Cash, n * price, memo);
            GoodsLedger.Move(s.Stock, into, g.Index, n);
            s.soldToday[g.Index] += n; s.RevenueToday += n * price;
            s.Town.salesUnits[g.Index] += n; s.Town.salesValue[g.Index] += n * price;
        }

        static void AddCost(Firm f, Good g, long n, long cost)
        {
            if (n <= 0) return;
            long unit = cost / n;
            f.costEma[g.Index] = f.costEma[g.Index] <= 0 ? unit : Ema(f.costEma[g.Index], unit, 3000);
            if (f.Kind == FirmKind.Shop) { long least = f.costEma[g.Index] * 11000 / 10000; if (f.Price[g.Index] < least) f.Price[g.Index] = least; }
        }

        /// <summary>What a merchant will pay per unit: its own price less the margin it needs.</summary>
        long MerchantBid(Firm shop, Good g)
        {
            long p = Math.Max(shop.Price[g.Index], shop.Town.avgPrice[g.Index] > 0 ? shop.Town.avgPrice[g.Index] : g.BasePrice);
            return Math.Max(1, p * 10000 / (10000 + S.MerchantMarginBp));
        }

        /// <summary>A business buys from the cheapest sellers in town (businesses search the whole market).</summary>
        long BusinessBuy(Firm buyer, Account cash, Stockpile into, Town t, int g, long qty, long maxSpend, out long spent, int keepDays = 0)
        {
            spent = 0; long got = 0;
            var list = t.sellers[g];
            if (list.Count == 0) { t.unmetToday[g] += qty; return 0; }
            // keepDays > 0 (a trader buying to export): sellers only let go of stock beyond what their own customers need for that many days
            long Spare(Firm s) => s.Stock[g] - (keepDays > 0 ? s.salesEmaMilli[g] * Math.Min(keepDays, InvDays(s, g)) / 1000 : 0); // never more than the good keeps
            for (int round = 0; round < list.Count && got < qty; round++)
            {
                Firm best = null;
                // a business has its regular suppliers too: terms, delivery and habit are worth something to it, about half as much as to a family
                long least = long.MaxValue;
                foreach (var s in list) if (s != buyer && s.Open && Spare(s) > 0) { long c = buyer == null ? s.Price[g] : Trouble(buyer.slot, s, g, S.SellerPreferenceBp / 2); if (c < least) { least = c; best = s; } }
                if (best == null)
                {
                    // an order from a business that nobody can fill is a lost sale for the makers in town, just like a family's
                    if (keepDays == 0) { t.unmetToday[g] += qty - got; Missed(t, g, qty - got, buyer); }
                    break;
                }
                long p = best.Price[g];
                long n = Math.Min(qty - got, Spare(best)); if (p > 0) n = Math.Min(n, (maxSpend - spent) / p);
                if (n <= 0) break;
                Sale(best, goods[g], n, p, cash, into, "wholesale");
                spent += n * p; got += n;
            }
            return got;
        }

        void TaxIn(Town t, long amount)
        {
            t.taxToday += amount;
            if (t.OccupiedBy != null)
            {
                // an occupied town pays tribute to the occupier instead of its share to its own nation
                long tribute = Math.Min(t.Treasury.Balance, amount * W.TributeBp / 10000);
                if (tribute > 0) Ledger.Transfer(t.Treasury, t.OccupiedBy.Treasury, tribute, "tribute");
                return;
            }
            if (t.Nation != null && t.Nation.TaxShareBp > 0)
            {
                long share = Math.Min(t.Treasury.Balance, amount * t.Nation.TaxShareBp / 10000);
                if (share > 0) Ledger.Transfer(t.Treasury, t.Nation.Treasury, share, "national tax");
            }
        }

        void PayFamily(Account from, Family f, long amount, string memo)
        {
            if (amount <= 0) return;
            Ledger.Transfer(from, f.Wallet, amount, memo);
            f.incomeToday += amount;
        }

        /// <summary>Pays an owner profit income (dividends, trade profits), taxed at the owner's town income tax rate.</summary>
        void PayOwner(Account from, Family f, long amount, string memo)
        {
            if (amount <= 0) return;
            var t = f.Town;
            long tax = amount * t.IncomeTaxBp / 10000;
            if (tax > 0) { Ledger.Transfer(from, t.Treasury, tax, memo + " tax"); TaxIn(t, tax); }
            PayFamily(from, f, amount - tax, memo);
        }

        // ---------------------------------------------------------------- productivity

        static int Season(int day, int peak)
        {
            int d = Math.Abs(((day % 360) - peak + 540) % 360 - 180); // 0 at peak .. 180 opposite
            return 10000 - d * 20000 / 180;
        }

        /// <summary>Output multiplier for a recipe in a town today, in ppm (1,000,000 = normal).</summary>
        /// <summary>A new well, mine or mill still under construction: it pays its crew but produces nothing yet.</summary>
        /// <summary>A mine or well whose good keeps and that needs no inputs: it works at capacity while its stock fits in storage and lets the price clear the market, as extractive industries do (high fixed costs, low marginal cost).</summary>
        bool Commodity(Firm f) => f.Kind == FirmKind.Producer && f.Recipe?.Resource != null && f.Recipe.Inputs.Count == 0 && S.CommodityStorageDays > 0 && f.Recipe.MainOutput.SpoilPerDayBp < 300;

        bool Building(Firm f) => !f.prebuilt && f.Recipe != null && f.Recipe.BuildDays > 0 && f.FoundedDay > 0 && Day - f.FoundedDay < f.Recipe.BuildDays;

        long Multiplier(Town t, Recipe r, Firm f)
        {
            if (f != null && Building(f)) return 0;
            long m = techPpm * r.ProductivityBp / 10000;
            if (r.SeasonalityBp != 0) m = m * (10000 + (long)r.SeasonalityBp * Season(Day, r.PeakDay) / 10000) / 10000;
            if (r.YieldVarianceBp != 0) m = m * (10000 + (long)r.YieldVarianceBp * t.WeatherBp / 10000) / 10000;
            m = m * ShockBp(r, t) / 10000;
            if (r.Resource != null && r.Resource.Capacity > 0) m = m * Math.Max(0, t.resource[r.Id]) / r.Resource.Capacity;
            if (f != null && capitalIdx >= 0) m = m * f.ProductivityBp / 10000;
            if (KnowledgeOn) m = m * (f != null ? f.KnowHowBp : t.practice[r.slot]) / 10000;
            return Math.Max(0, m);
        }

        void UpdateEquipmentBoost(Firm f)
        {
            if (capitalIdx < 0 || f.Equipment == null) return;
            long need = (long)Math.Max(1, f.workers.Count) * S.CapitalPerWorker;
            long have = f.Equipment[capitalIdx];
            f.ProductivityBp = (int)(10000 + (long)S.CapitalBoostBp * Math.Min(need, have) / need);
        }

        /// <summary>Units of main output one average worker makes per day here (thousandths).</summary>
        long OutputPerWorkerMilli(Town t, Recipe r, Firm f)
            => (long)S.WorkMinutesPerDay * 1000 / r.Minutes * r.MainQty * Multiplier(t, r, f) / 1000000;

        // ---------------------------------------------------------------- opening state

        void OpeningHires(Town t)
        {
            var seekers = new List<Person>();
            foreach (var fam in t.families) foreach (var p in fam.members) if (p.WantsWork && p.Employer == null && p.army == null) seekers.Add(p);
            for (int i = seekers.Count - 1; i > 0; i--) { int j = rng.Range(0, i); var x = seekers[i]; seekers[i] = seekers[j]; seekers[j] = x; }
            int k = 0;
            t.Public.Vacancies = (int)PublicTarget(t, CountPeople(t));
            // with more posts than people, every employer opens equally short of staff: the last in line is not left with nobody
            long posts = t.Public.Vacancies, filled = 0, passed = 0; foreach (var f in t.firms) posts += f.Vacancies;
            foreach (var f in t.firms.Concat(new[] { t.Public }))
            {
                passed += f.Vacancies; long upTo = posts <= seekers.Count ? passed : passed * seekers.Count / posts;
                for (; filled < upTo; filled++) Hire(f, seekers[k++]);
                f.Vacancies = 0;
            }
        }

        static int CountPeople(Town t) { int n = 0; foreach (var f in t.families) n += f.members.Count; return n; }

        void PrimeFirm(Firm f)
        {
            var t = f.Town;
            f.slot = firmCounter++;
            long bill = 0; foreach (var w in f.workers) bill += DailyPay(f, w);
            f.wageBillEma = bill;
            if (f.Kind == FirmKind.Producer)
            {
                UpdateEquipmentBoost(f);
                var r = f.Recipe; var g = r.MainOutput;
                long skill = 0; foreach (var w in f.workers) skill += w.SkillBp;
                long capMilli = skill * S.WorkMinutesPerDay / 10000 * 1000 / r.Minutes * Multiplier(t, r, f) / 1000000;
                long outMilli = capMilli * r.MainQty;
                f.salesEmaMilli[g.Index] = outMilli; f.outputEmaMilli = outMilli;
                long inputCost = 0;
                foreach (var inp in r.Inputs) inputCost += (long)inp.Value * inp.Key.BasePrice * capMilli / 1000;
                f.inputCostEma = inputCost;
                f.costEma[g.Index] = outMilli <= 0 ? g.BasePrice / 2 : (bill + inputCost) * 1000 / outMilli;
                f.revenueEma = outMilli * f.Price[g.Index] / 1000;
                f.profitEma = f.revenueEma - bill - inputCost;
                GoodsLedger.Seed(f.Stock, g.Index, outMilli * f.InventoryDays / 2000);
                foreach (var inp in r.Inputs) GoodsLedger.Seed(f.Stock, inp.Key.Index, (long)inp.Value * capMilli * f.InventoryDays / 1000);
                foreach (var o in r.Outputs) if (o.Key != g) f.salesEmaMilli[o.Key.Index] = capMilli * o.Value;
            }
            else if (f.Kind == FirmKind.Shop)
            {
                for (int g = 0; g < goods.Count; g++)
                {
                    if (f.Stock[g] <= 0) continue;
                    f.salesEmaMilli[g] = f.Stock[g] * 1000 / Math.Max(1, f.InventoryDays * 2);
                    f.costEma[g] = MerchantBid(f, goods[g]);
                }
            }
        }

        // ---------------------------------------------------------------- labour market

        long PublicTarget(Town t, int population)
        {
            long want = (long)t.PublicMinutesPerHead * population / Math.Max(1, S.WorkMinutesPerDay);
            // posts are filled as far as taxes pay for them after benefits (less what the nation takes), with the treasury to draw on over
            // the next months; what staff pay back in tax does not count as a cost
            long dw = Math.Max(1, DailyWage(Math.Max(1, t.Public.WageOffer)) * (10000 - t.IncomeTaxBp) / 10000);
            if (Day == 0) return t.Treasury.Balance >= want * dw * 30 ? want : t.Treasury.Balance / (dw * 30); // the first taxes are still to come in
            long income = t.taxEma * (10000 - (t.Nation?.TaxShareBp ?? 0)) / 10000 - t.benefitsEma;
            return Math.Max(0, Math.Min(want, (Math.Max(0, income) * 60 + t.Treasury.Balance) / (dw * 60)));
        }

        void Hire(Firm f, Person p)
        {
            if (p.Employer != null) Quit(p);
            p.Employer = f; f.workers.Add(p); f.Vacancies = Math.Max(0, f.Vacancies - 1); f.hiresWeek++;
            p.UnemployedDays = 0; p.ReservationWage = f.WageOffer;
        }

        void Quit(Person p)
        {
            var f = p.Employer; if (f == null) return;
            f.workers.Remove(p); p.Employer = null; p.UnemployedDays = 0;
            if (KnowledgeOn && f.Recipe != null) { p.knows = f.Recipe; p.knowsBp = f.KnowHowBp; }
            p.ReservationWage = Math.Max(f.Town.MinWage, f.WageOffer);
        }

        void LabourMarket(Town t)
        {
            var pub = t.Public;
            pub.WageOffer = Math.Max(t.MinWage, t.Wage);
            long target = PublicTarget(t, t.Population);
            if (Day % 30 == 0) while (pub.workers.Count > target) Quit(pub.workers[pub.workers.Count - 1]);
            pub.Vacancies = (int)Math.Max(0, target - pub.workers.Count);

            var openings = new List<Firm>();
            foreach (var f in t.firms) if (f.Open && f.Vacancies > 0) openings.Add(f);
            if (pub.Vacancies > 0) openings.Add(pub);
            // nobody works for less than they get for staying at home: benefit, or the food they would grow and make themselves
            long atHome = 0; var sub = S.Subsistence;
            if (sub != null && sub.PerIdleAdultMilli > 0 && !string.IsNullOrEmpty(sub.Good)) { var g = Good(sub.Good); atHome = sub.PerIdleAdultMilli * (t.avgPrice[g.Index] > 0 ? t.avgPrice[g.Index] : g.BasePrice) / 1000; }
            long floorWage = Math.Max(t.MinWage, (t.UnemploymentBenefit + atHome) * 60 / Math.Max(1, S.WorkMinutesPerDay));
            foreach (var fam in t.families)
            {
                foreach (var p in fam.members)
                {
                    if (!p.WantsWork || p.AgeYears < S.AdultAge || p.army != null) continue;
                    if (p.Employer == null)
                    {
                        p.UnemployedDays++;
                        if ((Day + p.Id) % 7 == 0) p.ReservationWage = Math.Max(floorWage, p.ReservationWage - p.ReservationWage * fam.ReservationDecayBp / 10000);
                        if (openings.Count == 0) continue;
                        for (int a = 0; a < S.ApplicationsPerDay; a++)
                        {
                            var f = openings[rng.Range(0, openings.Count - 1)];
                            if (f.Vacancies <= 0) continue;
                            if (f.WageOffer >= p.ReservationWage) { Hire(f, p); break; }
                        }
                    }
                    else if (openings.Count > 0 && rng.Chance(fam.JobSearchBp / 7))
                    {
                        var f = openings[rng.Range(0, openings.Count - 1)];
                        // someone who works for themselves compares an offer with what the business brings in
                        long now = p.Employer.OwnAccount ? Math.Max(p.Employer.WageOffer, p.Employer.profitEma * 60 / Math.Max(1, S.WorkMinutesPerDay) * 10000 / Math.Max(1, p.SkillBp)) : p.Employer.WageOffer;
                        if (f != p.Employer && f.Vacancies > 0 && f.WageOffer > now * (10000 + S.SwitchCostBp) / 10000) Hire(f, p);
                    }
                }
                if (openings.Count > 0 && (Day & 1) == 0) openings.RemoveAll(o => o.Vacancies <= 0);
            }
        }

        // ---------------------------------------------------------------- production

        void Production(Town t)
        {
            foreach (var f in t.firms)
            {
                if (!f.Open || f.Kind != FirmKind.Producer) continue;
                var r = f.Recipe; var g = r.MainOutput;
                UpdateEquipmentBoost(f);
                long skill = 0; foreach (var w in f.workers) skill += w.SkillBp;
                long minutes = skill * S.WorkMinutesPerDay / 10000 * (10000 - f.researchBp) / 10000;
                long capMilli = minutes * 1000 / r.Minutes * Multiplier(t, r, f) / 1000000;
                f.capacityMilli = capMilli; f.MinutesToday = minutes;
                long demand = f.salesEmaMilli[g.Index];
                int invDays = InvDays(f, g.Index);
                long target = demand * (invDays + SeasonCover(r));
                long stockMilli = f.Stock[g.Index] * 1000;
                long wantUnitsMilli = demand + (target - stockMilli) / invDays;
                if (f.Stock[g.Index] == 0 && demand == 0) wantUnitsMilli = capMilli * r.MainQty / 2;
                long planMilli = Math.Min(capMilli, Math.Max(0, wantUnitsMilli / Math.Max(1, r.MainQty)));
                if (Commodity(f) && f.Stock[g.Index] * 1000 < capMilli * r.MainQty * S.CommodityStorageDays) planMilli = capMilli;
                // utilisation measures slack from weak demand only; a shortage of inputs is not a reason to cut prices
                f.UtilisationBp = (int)Ema(f.UtilisationBp, capMilli <= 0 ? 0 : Math.Min(10000, planMilli * 10000 / capMilli), 1000);
                if (r.Inputs.Count > 0)
                {
                    BuyInputs(f, planMilli);
                    foreach (var inp in r.Inputs) planMilli = Math.Min(planMilli, (f.Stock[inp.Key.Index] * 1000 + 999) / Math.Max(1, inp.Value) );
                }
                long total = planMilli + f.batchCarryMilli;
                long batches = total / 1000;
                if (r.Inputs.Count > 0) foreach (var inp in r.Inputs) batches = Math.Min(batches, f.Stock[inp.Key.Index] / Math.Max(1, inp.Value));
                f.batchCarryMilli = planMilli > 0 ? Math.Min(total - batches * 1000, 999) : f.batchCarryMilli;
                if (batches <= 0) continue;
                long inputCost = 0;
                foreach (var inp in r.Inputs)
                {
                    long q = batches * inp.Value;
                    ConsumeGoods(f.Stock, inp.Key.Index, q);
                    long unit = f.costEma[inp.Key.Index] > 0 ? f.costEma[inp.Key.Index] : inp.Key.BasePrice;
                    inputCost += q * unit;
                }
                f.inputUseToday = inputCost;
                foreach (var o in r.Outputs)
                {
                    long q = batches * o.Value;
                    ProduceGoods(f.Stock, o.Key.Index, q);
                }
                if (r.Resource != null && r.Resource.Capacity > 0) t.resource[r.Id] = Math.Max(0, t.resource[r.Id] - batches * r.MainQty);
                f.BatchesToday = batches; f.OutputToday = batches * r.MainQty;
            }
        }

        void BuyInputs(Firm f, long planMilli)
        {
            var t = f.Town;
            long reserve = f.wageBillEma * 7;
            foreach (var inp in f.Recipe.Inputs)
            {
                long perDay = planMilli * inp.Value / 1000 + 1;
                long have = f.Stock[inp.Key.Index];
                if (have >= perDay * Math.Max(2, f.InventoryDays) / 2) continue;
                long want = perDay * f.InventoryDays - have;
                long got = BusinessBuy(f, f.Cash, f.Stock, t, inp.Key.Index, want, Math.Max(0, f.Cash.Balance - reserve), out long spent);
                if (got > 0) { AddCost(f, inp.Key, got, spent); f.inputCostToday += spent; f.CostToday += spent; }
            }
        }

        // ---------------------------------------------------------------- wages, benefits, pensions

        /// <summary>Firms with the cash for it pay their staff. The rest wait for <see cref="ShortPayrolls"/>.</summary>
        void PayWages(Town t)
        {
            t.shortFirms.Clear();
            foreach (var f in t.firms)
            {
                if (!f.Open || f.workers.Count == 0) continue;
                long bill = 0; foreach (var w in f.workers) bill += DailyPay(f, w);
                if (f.Cash.Balance < bill) { t.shortFirms.Add(f); continue; }
                f.unpaidDays = 0;
                long paid = PaidShareBp(t); foreach (var w in f.workers) PayWage(f, w, paid);
            }
        }

        /// <summary>Firms short of cash ask the bank or their owner, pay what they can, or go under.</summary>
        void ShortPayrolls(Town t)
        {
            foreach (var f in t.shortFirms)
            {
                if (!f.Open || f.workers.Count == 0) continue;
                long bill = 0; foreach (var w in f.workers) bill += DailyPay(f, w);
                if (f.Cash.Balance < bill) FundShortfall(f, bill - f.Cash.Balance + bill * 5);
                long frac = 10000;
                if (f.Cash.Balance >= bill) f.unpaidDays = 0;
                else
                {
                    // pays what it can; unpaid workers start looking elsewhere; a firm that cannot pay for a month is finished
                    f.unpaidDays++;
                    frac = f.Cash.Balance * 10000 / bill;
                    if (f.unpaidDays > 30) { CloseFirm(f, "bankrupt", "could not pay its workers"); continue; }
                }
                foreach (var w in f.workers.ToArray())
                {
                    PayWage(f, w, frac);
                    if (frac < 10000 && rng.Chance((10000 - frac) / 20)) Quit(w);
                }
            }
        }

        /// <summary>The town pays its own staff, then benefits, pensions and family support.</summary>
        void PublicPay(Town t)
        {
            var pub = t.Public;
            long pbill = 0; foreach (var w in pub.workers) pbill += DailyPay(pub, w);
            while (pub.workers.Count > 0 && t.Treasury.Balance < pbill) { var w = pub.workers[pub.workers.Count - 1]; pbill -= DailyPay(pub, w); Quit(w); }
            foreach (var w in pub.workers.ToArray()) PayWage(pub, w);

            long index = t.IndexBenefits ? Math.Max(10000, t.Cpi) : 10000;
            long benefit = t.UnemploymentBenefit * index / 10000, pension = t.Pension * index / 10000, support = t.FamilySupport * index / 10000;
            if (benefit > 0 || pension > 0)
                foreach (var fam in t.families)
                    foreach (var p in fam.members)
                    {
                        long amt = 0;
                        if (pension > 0 && p.AgeYears >= S.RetirementAge) amt = pension;
                        else if (benefit > 0 && p.WantsWork && p.Employer == null && p.army == null && p.AgeYears >= S.AdultAge) amt = benefit;
                        if (amt <= 0 || t.Treasury.Balance < amt) continue;
                        PayFamily(t.Treasury, fam, amt, "benefit");
                        t.benefitsToday += amt;
                    }
            // means-tested support: a family with almost nothing left is topped up to a minimum income a head
            if (support > 0)
                foreach (var fam in t.families)
                {
                    if (fam.members.Count == 0 || fam.Wealth > fam.needSpendEma * 3 + support * fam.members.Count) continue;
                    long top = support * fam.members.Count - fam.incomeToday;
                    if (top <= 0 || t.Treasury.Balance < top) continue;
                    PayFamily(t.Treasury, fam, top, "family support");
                    t.benefitsToday += top;
                }
        }

        void PayWage(Firm f, Person w, long fracBp = 10000)
        {
            var t = f.Town;
            long gross = DailyPay(f, w) * fracBp / 10000; if (gross <= 0) return;
            long tax = gross * t.IncomeTaxBp / 10000;
            if (f.Kind == FirmKind.Public)
            {
                PayFamily(t.Treasury, w.Family, gross - tax, "public wage");
                t.publicPayToday += gross - tax;
                return;
            }
            PayFamily(f.Cash, w.Family, gross - tax, "wage");
            if (tax > 0) { Ledger.Transfer(f.Cash, t.Treasury, tax, "income tax"); TaxIn(t, tax); }
            f.wageBillToday += gross; f.CostToday += gross;
        }

        /// <summary>A firm short of cash asks its bank, then its owner. Either may say no.</summary>
        void FundShortfall(Firm f, long need)
        {
            if (need <= 0) return;
            if (f.profitEma > 0 && Lend(f, need, f.profitEma)) return;
            var o = f.Owner;
            if (o == null || f.profitEma < -f.wageBillEma / 2) return;
            long wealth = Ledger.Convert(o.Wealth, o.Wallet.Currency, f.Cash.Currency);
            if (wealth < need * 4 || !rng.Chance(10000 - o.RiskAversionBp / 2)) return;
            TakeFromFamily(o, f.Cash, need, "owner equity");
        }

        /// <summary>Pays from a family's cash, withdrawing from its deposit if needed. The amount, and what is returned as paid, are in the receiver's money.</summary>
        long TakeFromFamily(Family o, Account to, long amount, string memo)
        {
            int from = o.Wallet.Currency; amount = Ledger.Convert(amount, to.Currency, from);
            if (o.Cash < amount && o.Deposit > 0 && o.bank != null)
            {
                long w = Math.Min(o.Deposit, Math.Min(amount - o.Cash, o.bank.Cash.Balance));
                if (w > 0) { Ledger.Transfer(o.bank.Cash, o.Wallet, w, "withdrawal"); o.Deposit -= w; }
            }
            long pay = Math.Min(amount, o.Cash);
            if (pay <= 0) return 0;
            long before = to.Balance; Ledger.Transfer(o.Wallet, to, pay, memo);
            return from == to.Currency ? pay : to.Balance - before;
        }

        // ---------------------------------------------------------------- merchants restock

        void Restock(Town t)
        {
            foreach (var shop in t.firms)
            {
                if (!shop.Open || shop.Kind != FirmKind.Shop) continue;
                long reserve = shop.wageBillEma * 5;
                for (int g = 0; g < goods.Count; g++)
                {
                    long demand = shop.salesEmaMilli[g] / 1000;
                    long target = demand * shop.InventoryDays;
                    long have = shop.Stock[g];
                    Firm best = null;
                    foreach (var s in t.sellers[g]) if (s.Kind == FirmKind.Producer && s.Open && s.Stock[g] > 0 && (best == null || s.Price[g] < best.Price[g])) best = s;
                    if (best == null) continue;
                    long cost = best.Price[g];
                    long sellAt = shop.Price[g] > 0 ? shop.Price[g] : t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice;
                    if (cost * (10000 + S.MerchantMarginBp / 2) / 10000 > sellAt) continue;
                    long want = target > 0 ? Math.Max(0, target * 3 / 2 - have) : (have == 0 && cost * (10000 + S.MerchantMarginBp) / 10000 < sellAt ? 5 : 0);
                    if (want <= 0 || have * 2 > Math.Max(1, target)) { if (target > 0 && have * 2 > target) continue; }
                    long n = Math.Min(want, Math.Max(1, best.Stock[g] / 2));
                    n = Math.Min(n, Math.Max(0, shop.Cash.Balance - reserve) / Math.Max(1, cost));
                    if (n <= 0) continue;
                    if (shop.Price[g] <= 0) shop.Price[g] = sellAt;
                    Sale(best, goods[g], n, cost, shop.Cash, shop.Stock, "wholesale");
                    AddCost(shop, goods[g], n, n * cost); shop.inputCostToday += n * cost; shop.CostToday += n * cost;
                }
            }
        }

        // ---------------------------------------------------------------- daily, weekly and monthly decisions

        void FirmDecisions(Town t)
        {
            t.dueFirms.Clear();
            foreach (var f in t.firms)
            {
                if (!f.Open) continue;
                long profit = f.RevenueToday - f.wageBillToday - (f.Kind == FirmKind.Producer ? f.inputUseToday : f.inputCostToday) - f.interestToday;
                f.profitEma = Ema(f.profitEma, profit, 300);
                f.revenueEma = Ema(f.revenueEma, f.RevenueToday, 500);
                f.wageBillEma = Ema(f.wageBillEma, f.wageBillToday, 500);
                f.inputCostEma = Ema(f.inputCostEma, f.Kind == FirmKind.Producer ? f.inputUseToday : f.inputCostToday, 500);
                if (f.Kind == FirmKind.Producer)
                {
                    var g = f.Recipe.MainOutput;
                    f.outputEmaMilli = Ema(f.outputEmaMilli, f.OutputToday * 1000, 500);
                    if (f.OutputToday > 0) f.costEma[g.Index] = Ema(f.costEma[g.Index], (f.wageBillToday + f.inputUseToday) / f.OutputToday, 500);
                }
                f.inputUseToday = 0; f.inputCostToday = 0; f.interestToday = 0;
                for (int g = 0; g < goods.Count; g++)
                {
                    if (f.Price[g] <= 0) continue;
                    f.salesEmaMilli[g] = Ema(f.salesEmaMilli[g], (f.soldToday[g] + f.missedToday[g]) * 1000, 1000);
                    // prices are sticky: reviewed weekly (daily for goods that spoil fast, or when the firm is short of cash)
                    if ((Day + f.slot) % 7 == 0 || goods[g].SpoilPerDayBp >= 2000 || f.unpaidDays > 0) Reprice(f, g);
                }
                if ((Day + f.slot) % 7 == 0) Staffing(f);
                if ((Day + f.slot) % 30 == 0) t.dueFirms.Add(f);
            }
        }

        /// <summary>The monthly review (equipment, loans, dividends, whether to carry on) of the firms due today: it deals with banks and with owners in other towns.</summary>
        void MonthlyFirms(Town t) { foreach (var f in t.dueFirms) if (f.Open) MonthlyFirm(f); }

        /// <summary>Days of stock a firm aims for: its own habit, but never longer than the good keeps.</summary>
        int InvDays(Firm f, int g) { int sp = goods[g].SpoilPerDayBp; return Math.Max(1, sp <= 0 ? f.InventoryDays : Math.Min(f.InventoryDays, 10000 / (sp * 4))); }

        readonly System.Collections.Concurrent.ConcurrentDictionary<Recipe, int[]> seasonCover = new System.Collections.Concurrent.ConcurrentDictionary<Recipe, int[]>();

        /// <summary>
        /// Days of sales a grower holds back today for the lean season ahead: the most that a normal year's harvest from here on will
        /// fall short of level sales. Nothing for goods that do not keep or have no season.
        /// </summary>
        int SeasonCover(Recipe r)
        {
            if (r.SeasonalityBp == 0 || r.MainOutput.SpoilPerDayBp >= 100) return 0;
            if (!seasonCover.TryGetValue(r, out var days))
            {
                days = new int[360];
                for (int d = 0; d < 360; d++)
                {
                    long run = 0, most = 0;
                    for (int h = 1; h <= 360; h++) { run -= (long)r.SeasonalityBp * Season(d + h, r.PeakDay); most = Math.Max(most, run); }
                    days[d] = (int)(most / 100000000);
                }
                seasonCover[r] = days;
            }
            return days[Day % 360];
        }

        void Reprice(Firm f, int g)
        {
            if (Building(f)) return; // nothing to sell yet
            var t = f.Town;
            long demandMilli = f.salesEmaMilli[g];
            long target = Math.Max(1000, demandMilli * (InvDays(f, g) + (f.Kind == FirmKind.Producer && f.Recipe.MainOutput.Index == g ? SeasonCover(f.Recipe) : 0)));
            long stock = f.Stock[g] * 1000;
            if (Commodity(f) && f.Recipe.MainOutput.Index == g) target = Math.Max(target, f.capacityMilli * f.Recipe.MainQty * S.CommodityStorageDays / 2); // a commodity price clears stocks against storage, not against one seller's sales
            long p = f.Price[g];
            bool weekly = goods[g].SpoilPerDayBp < 2000 && f.unpaidDays == 0;
            long step = Math.Max(1, p * S.PriceStepBp * (weekly ? 3 : 1) / 10000 * (rng.Bp() + 1) / 10000);
            long cost = f.costEma[g];
            // the bigger the shortage (sales lost against sales made), the faster the price rises
            bool canMake = f.Kind != FirmKind.Producer || f.workers.Count > 0;
            // cost-plus ceiling: the normal cost of a unit (pay at the going offer, inputs at what they cost) plus the firm's top markup
            long normal = NormalUnitCost(f, g);
            long ceiling = normal <= 0 ? long.MaxValue : normal * (10000 + f.MarkupCeilingBp) / 10000;
            // a real shortage (buyers turned away, shelves short) lets the price run past the ceiling: scarcity is priced, not hidden
            // (a shop re-selling a good raises its price only while it still sells some at that price: nobody bidding means no rise)
            bool shortage = f.missedToday[g] > 0 && stock < target && (f.Kind != FirmKind.Shop || f.soldToday[g] > 0);
            if (canMake && shortage) p += step * (1 + Math.Min(3, f.missedToday[g] / Math.Max(1, f.soldToday[g])));
            // a maker with no staff that is asked for its good quotes up to its normal cost plus its top markup: enough to make hiring pay
            else if (f.Kind == FirmKind.Producer && shortage && p < ceiling) p = Math.Min(ceiling, p + step);
            // growers with a lean season ahead ration what they hold by price as soon as it falls behind what those months will need
            else if (canMake && p < ceiling && (stock * 2 < target || f.Kind == FirmKind.Producer && f.Recipe.MainOutput.Index == g && SeasonCover(f.Recipe) > 0 && stock * 10 < target * 8)) p = Math.Min(ceiling, p + step);
            // cost push: a firm losing money because a unit now costs more to make (dearer pay or inputs) passes the rise on, unless it is overstocked
            else if (canMake && f.profitEma < 0 && normal > 0 && p < normal * (10000 + f.MarkupFloorBp) / 10000 && stock <= target * 3 / 2) p = Math.Min(ceiling, p + step);
            else if (p > ceiling * 11 / 10) p -= step;
            else if (f.unpaidDays > 0 && stock > target / 2) p = Math.Max(Math.Max(1, cost / 2), p - 2 * step);
            else if (stock > target * 3 / 2 || (f.Kind == FirmKind.Producer && f.UtilisationBp < 8500 && stock >= target / 2) || (t.avgPrice[g] > 0 && p > t.avgPrice[g] * 11 / 10 && stock >= target / 2))
            {
                // overstocked, working below capacity, or dearer than the town: cut toward a margin over cost
                long floor = cost <= 0 ? 1 : cost * (10000 + f.MarkupFloorBp) / 10000;
                if (stock > target * 3) floor = Math.Max(1, cost / 2);
                if (goods[g].SpoilPerDayBp >= 2000) floor = Math.Max(1, cost / 2);
                long np = p - step;
                p = np >= floor ? np : Math.Min(p, Math.Max(np, floor));
            }
            if (t.priceFloor[g] > 0) p = Math.Max(p, t.priceFloor[g]);
            if (t.priceCap[g] > 0) p = Math.Min(p, t.priceCap[g]);
            f.Price[g] = Math.Max(1, p);
        }

        /// <summary>The pay in one unit when the firm's staff are fully used.</summary>
        long NormalPay(Firm f) { long opw = OutputPerWorkerMilli(f.Town, f.Recipe, f); return opw <= 0 ? 0 : DailyWage(f.WageOffer) * 1000 / opw; }

        /// <summary>What a unit costs to make at full use of the firm's staff: pay at its offer plus inputs (for a shop, what it paid).</summary>
        long NormalUnitCost(Firm f, int g)
        {
            if (f.Kind != FirmKind.Producer || f.Recipe == null || f.Recipe.MainOutput.Index != g) return f.costEma[g];
            var t = f.Town; var r = f.Recipe;
            long opw = OutputPerWorkerMilli(t, r, f); if (opw <= 0) return 0;
            long unit = NormalPay(f);
            long inputs = 0; foreach (var inp in r.Inputs) inputs += (long)inp.Value * (f.costEma[inp.Key.Index] > 0 ? f.costEma[inp.Key.Index] : t.avgPrice[inp.Key.Index] > 0 ? t.avgPrice[inp.Key.Index] : inp.Key.BasePrice);
            return unit + inputs / Math.Max(1, r.MainQty);
        }

        void Staffing(Firm f)
        {
            var t = f.Town;
            if (Building(f))
            {
                // while it is built, the firm hires its planned crew, replaces those who leave and lays nobody off; posts nobody
                // takes go up in pay, as long as the money lasts until the opening
                long days = f.Recipe.BuildDays - (Day - f.FoundedDay) + 30;
                if (f.lastVacancies > 0 && f.hiresWeek < f.lastVacancies)
                {
                    long bid = Math.Max(t.Wage, f.WageOffer + Math.Max(1, f.WageOffer * ((long)S.WageStepBp * (rng.Bp() + 1) / 10000) * 3 / 10000));
                    if (bid > f.WageOffer && DailyWage(bid) * f.builtCrew * days < f.Cash.Balance) f.WageOffer = bid;
                }
                f.Vacancies = f.lastVacancies = Math.Max(0, f.builtCrew - f.workers.Count); f.hiresWeek = 0; return;
            }
            int n = f.workers.Count;
            long avgSkill = 10000; if (n > 0) { long s = 0; foreach (var w in f.workers) s += w.SkillBp; avgSkill = s / n; }
            // someone working for themselves who thinks of taking on staff must reckon with the going wage
            long offer = f.OwnAccount ? Math.Max(f.WageOffer, Math.Max(t.MinWage, t.Wage)) : f.WageOffer;
            long wage = DailyWage(offer) * avgSkill / 10000;
            long desired; long mrpDaily = long.MaxValue;
            if (f.Kind == FirmKind.Producer)
            {
                var r = f.Recipe; var g = r.MainOutput;
                long opw = n > 0 && f.capacityMilli > 0 ? f.capacityMilli * r.MainQty / n : OutputPerWorkerMilli(t, r, f) * avgSkill / 10000;
                opw = Math.Max(1, opw);
                long demand = f.salesEmaMilli[g.Index];
                int invDays = InvDays(f, g.Index);
                // production smoothing: an inventory gap is closed over about a month, not in a few days
                long gap = (demand * (invDays + SeasonCover(r)) - f.Stock[g.Index] * 1000) / Math.Max(invDays, 30);
                long wantOut = Math.Max(0, demand + gap);
                desired = (wantOut + opw - 1) / opw;
                long storeMilli = opw * Math.Max(1, n) * S.CommodityStorageDays;
                bool commodity = Commodity(f);
                if (commodity) desired = f.Stock[g.Index] * 1000 < storeMilli ? Math.Max(n, Math.Max(1, f.builtCrew)) : n - Math.Max(1, n / 20); // keep every built well manned
                long inputPerUnit = 0;
                foreach (var inp in r.Inputs) inputPerUnit += (long)inp.Value * (f.costEma[inp.Key.Index] > 0 ? f.costEma[inp.Key.Index] : t.avgPrice[inp.Key.Index] > 0 ? t.avgPrice[inp.Key.Index] : inp.Key.BasePrice);
                inputPerUnit /= Math.Max(1, r.MainQty);
                long mrp = (f.Price[g.Index] - inputPerUnit) * opw / 1000;
                mrpDaily = mrp;
                if (mrp < wage) desired = Math.Min(desired, n - Math.Max(1, n / 20));
                // a fat margin on the last worker is a reason to grow: more output, then a lower price to sell it
                else if (mrp > wage * 13 / 10 && f.UtilisationBp > 9000 && f.Stock[g.Index] * 1000 < (commodity ? opw * Math.Max(1, n) * 7 : demand * invDays)) desired = Math.Max(desired, n + Math.Max(1, n / 10));
            }
            else
            {
                desired = Math.Max(1, (f.revenueEma + S.ShopSalesPerWorker - 1) / Math.Max(1, S.ShopSalesPerWorker));
                if (f.profitEma < 0) desired = Math.Min(desired, Math.Max(1, n - 1));
            }
            // a mine, well or plant can restaff the capacity it already has quickly, but more capacity must be built first: new wells
            // ordered now produce only after the build time, and a firm can have at most its own size again under construction.
            // Unused capacity falls into disrepair over a year or two.
            if (f.Kind == FirmKind.Producer && f.Recipe.BuildDays > 0 && !Building(f))
            {
                if (f.builtCrew == 0) f.builtCrew = Math.Max(1, n);
                while (f.newCapacity.Count > 0 && f.newCapacity.Peek()[0] <= Day) f.builtCrew += f.newCapacity.Dequeue()[1];
                if (n < f.builtCrew && (Day / 7) % 4 == 0) f.builtCrew -= (f.builtCrew - n) / 8; // idle plant decays (a few leavers are just vacancies)
                // shut-in wells in town (from firms that closed) are bought and reopened first: no drilling needed
                if (desired > f.builtCrew && t.mothballed.TryGetValue(f.Recipe.Id, out int shutIn) && shutIn > 0) { int take = (int)Math.Min(shutIn, desired - f.builtCrew); f.builtCrew += take; t.mothballed[f.Recipe.Id] = shutIn - take; }
                int ordered = 0; foreach (var c in f.newCapacity) ordered += c[1];
                if (desired > f.builtCrew + ordered && ordered < f.builtCrew && f.profitEma > 0)
                    f.newCapacity.Enqueue(new[] { Day + f.Recipe.BuildDays, (int)Math.Min(desired - f.builtCrew - ordered, Math.Max(1, f.builtCrew * 7 / f.Recipe.BuildDays)) });
                desired = Math.Min(desired, Math.Max(n, f.builtCrew));
            }
            desired = Math.Max(f.OwnAccount && n > 0 && f.profitEma >= 0 ? 1 : 0, desired); // they do not sack themselves while it pays
            int prevVac = f.lastVacancies, hires = f.hiresWeek;
            if (desired > n)
            {
                long bill = f.wageBillEma;
                // someone working alone takes on a first employee only with three months' pay for both of them in the till
                long afford = wage <= 0 ? 0 : f.OwnAccount ? f.Cash.Balance / (wage * 180) : (f.Cash.Balance - bill * 14) / (wage * 14);
                f.Vacancies = (int)Math.Max(0, Math.Min(Math.Min(desired - n, afford), Math.Max(3, n / 3 + 1)));
                if (f.OwnAccount && f.Vacancies > 0) { f.OwnAccount = false; f.WageOffer = offer; } // from now on an employer, on the same pay scale as the staff
            }
            else f.Vacancies = 0;
            if (desired < n)
            {
                // hiring and firing are costly, so firms close only part of the gap each week (labour hoarding), unless money is running out
                bool distress = f.Cash.Balance < f.wageBillEma * 14 || f.unpaidDays > 0;
                // part of a person left over is a chance of one more: a small firm with one hand too many keeps them for weeks, not days
                long share = (n - desired) * (distress ? 5000 : S.LayoffShareBp), fire = share / 10000 + (rng.Chance(share % 10000) ? 1 : 0);
                for (int i = 0; i < fire && f.workers.Count > 0; i++) Quit(f.workers[f.workers.Count - 1]);
            }
            if (f.OwnAccount) { f.lastVacancies = 0; f.hiresWeek = 0; return; } // no pay to set
            // wage offer: raise when vacancies went unfilled; trim when losing money in a slack labour market
            long stepBp = (long)S.WageStepBp * (rng.Bp() + 1) / 10000;
            // a firm bids more for staff only while another worker still earns it more than they cost (a shop: while it makes a profit)
            bool worthIt = f.Kind == FirmKind.Producer ? mrpDaily > DailyWage(f.WageOffer) * avgSkill / 10000 * (10000 + stepBp * 3) / 10000 : f.profitEma > 0;
            if (prevVac > 0 && hires < prevVac && worthIt) f.WageOffer += Math.Max(1, f.WageOffer * stepBp * (1 + 2L * (prevVac - hires) / prevVac) / 10000);
            // a loss-making firm trims pay in a slack market, or when it is running out of money
            else if (f.Vacancies == 0 && f.profitEma < 0 && (t.UnemploymentBp > 800 || f.unpaidDays > 0 || f.Cash.Balance < f.wageBillEma * 14)) f.WageOffer -= f.WageOffer * stepBp / 20000;
            // cost of living: a firm that can afford it keeps its pay in step with local prices (weekly share of yearly inflation);
            // workers bargain less hard when jobs are scarce
            if (t.InflationBp > 0 && f.profitEma >= 0) f.WageOffer += f.WageOffer * Math.Min(t.InflationBp, 5000) * S.WageIndexationBp / (t.UnemploymentBp > 1000 ? 2 : 1) / 52 / 100000000;
            // rent sharing: very profitable firms pay more to keep and attract staff
            else if (f.profitEma > f.wageBillEma / 4 && f.wageBillEma > 0 && t.UnemploymentBp < 1500) f.WageOffer += Math.Max(1, f.WageOffer * stepBp / 20000);
            // slack labour market: with many applicants and no pay rise needed, the offer to new staff drifts down (new hires' pay is
            // far more cyclical than incumbents'), faster the more unemployment
            if (t.UnemploymentBp > 1000 && (prevVac == 0 || hires >= prevVac)) f.WageOffer -= f.WageOffer * stepBp * Math.Min(4, t.UnemploymentBp / 1000) / 40000;
            f.WageOffer = Math.Max(Math.Max(1, t.MinWage), f.WageOffer);
            f.lastVacancies = f.Vacancies; f.hiresWeek = 0;
        }

        void MonthlyFirm(Firm f)
        {
            var t = f.Town;
            long dailyCost = f.wageBillEma + f.inputCostEma;
            long reserve = (long)S.FirmReserveDays * dailyCost;
            long due = 0;
            if (f.Loan != null) due = 30 * (f.Loan.Principal / Math.Max(1, f.Loan.DaysLeft) + f.Loan.Principal * f.Loan.RateBp / 3600000);

            // depreciation
            if (capitalIdx >= 0 && f.Equipment != null && f.Equipment[capitalIdx] > 0)
            {
                f.depCarry += f.Equipment[capitalIdx] * S.DepreciationPerYearBp / 12;
                long wear = Math.Min(f.Equipment[capitalIdx], f.depCarry / 10000); f.depCarry -= wear * 10000;
                ConsumeGoods(f.Equipment, capitalIdx, wear);
            }
            // invest in equipment when another unit pays for itself faster than the loan costs
            if (capitalIdx >= 0 && f.Kind == FirmKind.Producer && f.Recipe.MainOutput.Index != capitalIdx && f.workers.Count > 0 && f.profitEma > 0)
            {
                if (f.Equipment == null) f.Equipment = GoodsLedger.Open(f.Id + ":equipment");
                long need = (long)f.workers.Count * S.CapitalPerWorker - f.Equipment[capitalIdx];
                long price = t.Market.Price(goods[capitalIdx], PriceKind.Bid);
                if (need > 0 && price > 0)
                {
                    long gainPerUnitYear = f.revenueEma * S.CapitalBoostBp / 10000 / Math.Max(1, (long)f.workers.Count * S.CapitalPerWorker) * 360;
                    int rate = (BankOf(t)?.PolicyRateBp ?? 500) + S.LoanSpreadBp;
                    if (gainPerUnitYear * 10000 / price > rate + 1000)
                    {
                        long spend = need * price;
                        if (f.Cash.Balance - reserve / 2 < spend) Lend(f, spend - Math.Max(0, f.Cash.Balance - reserve / 2), f.profitEma);
                        long got = BusinessBuy(f, f.Cash, f.Equipment, t, capitalIdx, need, Math.Max(0, f.Cash.Balance - reserve / 3), out long spent);
                        f.investedTotal += spent;
                    }
                }
            }
            // pay down the loan early when cash is plentiful
            if (f.Loan != null && !Building(f) && f.Cash.Balance > reserve * 2 + due) // (construction money is for the construction)
            {
                long pay = Math.Min(f.Loan.Principal, (f.Cash.Balance - reserve * 2 - due) / 2);
                if (pay > 0) { Ledger.Retire(f.Cash, pay, "loan repaid"); f.Loan.Principal -= pay; if (f.Loan.Principal <= 0) EndLoan(f.Loan); }
            }
            // dividends to the owner
            if (f.profitEma > 0 && f.Cash.Balance > reserve + due)
            {
                long div = (f.Cash.Balance - reserve - due) / 2;
                if (div > 0)
                {
                    if (f.Owner != null && f.Owner.members.Count > 0) PayOwners(f.Cash, f.Owner, f.partners, div, "dividend", true);
                    else { Ledger.Transfer(f.Cash, t.Treasury, div, "public dividend"); t.taxToday += div; }
                    f.dividendsPaid += div;
                }
            }
            if (f.OwnAccount && f.workers.Count == 0) { CloseFirm(f, "closed", "its owner gave it up"); return; }
            // a business with nobody working for three months and no money to hire anyone is given up, finished or not
            if (f.Kind == FirmKind.Producer && f.workers.Count == 0 && f.Cash.Balance < DailyWage(f.WageOffer) * 30) f.idleDays += 30; else f.idleDays = 0;
            if (f.idleDays >= 30 && GoSolo(f)) return;
            if (f.idleDays >= 90) { CloseFirm(f, "closed", "no staff"); return; }
            if (Building(f)) { f.lossDays = 0; return; } // owners expected to lose money while it is built
            // owners close a business that keeps losing money once its cushion is gone, or that has no customers
            if (f.profitEma < 0) f.lossDays += 30; else f.lossDays = 0;
            if (f.lossDays >= 180 && f.Cash.Balance < reserve) { if (GoSolo(f)) return; CloseFirm(f, "closed", "losses"); return; }
            if (f.revenueEma == 0 && Day - f.FoundedDay > 90 + (f.Recipe?.BuildDays ?? 0) && f.Stock.Owner != null)
            {
                bool any = false; for (int g = 0; g < goods.Count; g++) if (f.Stock[g] > 0) any = true;
                if (!any || f.workers.Count == 0) CloseFirm(f, "closed", "no customers");
            }
        }

        // ---------------------------------------------------------------- credit

        /// <summary>Asks the bank for credit. The bank prices the risk from the firm's profits; new money is created if it says yes.</summary>
        bool Lend(Firm f, long amount, long expectedProfitPerDay)
        {
            var bank = BankOf(f.Town);
            if (bank == null || amount <= 0) return false;
            long deposits = bank.Deposits;
            if (bank.Cash.Balance < deposits * S.BankReserveRatioBp / 10000) return false;
            long equity = bank.Cash.Balance + bank.LoansOutstanding - deposits;
            if (bank.LoansOutstanding + amount > Math.Max(0, equity) * 12) return false;
            int months = Math.Max(1, S.LoanTermDays / 30);
            long existing = f.Debt;
            long monthly = (existing + amount) / months + (existing + amount) * (bank.PolicyRateBp + S.LoanSpreadBp) / 120000;
            long pBp = expectedProfitPerDay <= 0 ? 6000 : Clamp(monthly * 1500 / Math.Max(1, expectedProfitPerDay * 30), 50, 6000);
            bool startup = Day - f.FoundedDay < 90 && f.Loan == null;
            // a new business is priced from how the bank's past start-up loans turned out
            if (Day - f.FoundedDay < 90) pBp = Math.Max(pBp, (bank.startupsFailed * 10000 / Math.Max(1, bank.startupsLent)));
            if (pBp > 3500) return false;
            if (startup) bank.startupsLent += 100;
            int rate = (int)(bank.PolicyRateBp + S.LoanSpreadBp + pBp * S.RiskPremiumBp / 10000);
            Ledger.Issue(f.Cash, amount, "bank credit");
            if (f.Loan == null)
            {
                f.Loan = new Loan { Firm = f, Bank = bank, Principal = amount, Original = amount, RateBp = rate, DaysLeft = S.LoanTermDays, StartDay = Day };
                bank.loans.Add(f.Loan);
            }
            else
            {
                var l = f.Loan;
                l.RateBp = (int)((l.RateBp * l.Principal + (long)rate * amount) / Math.Max(1, l.Principal + amount));
                l.Principal += amount; l.Original = l.Principal; l.DaysLeft = S.LoanTermDays;
            }
            bank.LoansMade += amount; bank.lentToday += amount;
            return true;
        }

        void EndLoan(Loan l) { l.Bank.loans.Remove(l); if (l.Firm.Loan == l) l.Firm.Loan = null; }

        // ---------------------------------------------------------------- closing

        /// <summary>
        /// A failing producer whose line of business still pays at the town's prices and wages is sold as a going concern,
        /// as real insolvencies usually are: a local buyer pays for the assets, creditors take what that covers and write off the rest,
        /// and the business carries on with its staff under new ownership and with its debt gone.
        /// </summary>
        bool TrySell(Firm f, string why)
        {
            var t = f.Town; var r = f.Recipe;
            if (f.Kind != FirmKind.Producer || r == null || f.workers.Count == 0) return false;
            long dailyWage = DailyWage(Math.Max(t.MinWage, t.Wage));
            long opw = OutputPerWorkerMilli(t, r, null); if (opw <= 0) return false;
            long price = t.avgPrice[r.MainOutput.Index] > 0 ? t.avgPrice[r.MainOutput.Index] : r.MainOutput.BasePrice;
            long inputPerUnit = 0; foreach (var inp in r.Inputs) inputPerUnit += (long)inp.Value * (t.avgPrice[inp.Key.Index] > 0 ? t.avgPrice[inp.Key.Index] : inp.Key.BasePrice);
            inputPerUnit /= Math.Max(1, r.MainQty);
            long margin = (price - inputPerUnit) * opw / 1000 - dailyWage;
            if (margin <= 0) return false;
            // the business is worth its assets at fire-sale prices plus a few months of what it should earn
            long assets = 0;
            for (int g = 0; g < goods.Count; g++) assets += f.Stock[g] * (t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice) / 2;
            if (capitalIdx >= 0 && f.Equipment != null) assets += f.Equipment[capitalIdx] * t.Market.Price(goods[capitalIdx], PriceKind.Bid) / 2;
            int keep = f.workers.Count;
            long working = 30L * dailyWage * keep;
            long cost = assets + margin * keep * 60 + working;
            int policy = BankOf(t)?.PolicyRateBp ?? 0;
            Family buyer = null; long best = 0, returnBp = margin * keep * 360 * 10000 / Math.Max(1, cost);
            Family leader = null; long most = 0;
            foreach (var fam in t.families)
            {
                if (fam == f.Owner || fam.members.Count == 0) continue;
                long stake = fam.Wealth * (10000 - fam.RiskAversionBp / 2) / 20000;
                if (stake < cost && (!PartnersOn || stake <= most)) continue;
                long hurdle = Math.Max(0, policy - 100) + fam.RiskAversionBp * 4 / 10 + 500;
                if (returnBp < hurdle) continue;
                if (stake > most) { most = stake; leader = fam; }
                if (stake >= cost && stake > best) { best = stake; buyer = fam; }
            }
            var group = new List<(Family family, long amount)>(); var stakes = new List<Stake>();
            if (buyer == null && leader != null && most * 10000 >= cost * Q.LeadStakeBp) // nobody can pay for it alone: a few families may together
            {
                group = Gather(t, leader, cost - most, returnBp); if (most + Sum(group) >= cost) buyer = leader;
            }
            if (buyer == null) return false;
            long paid = TakeFromFamily(buyer, f.Cash, group.Count == 0 ? cost : most, "business purchase"); if (group.Count > 0) paid += JoinIn(group, f.Cash, paid, stakes, "partner's stake");
            if (paid < cost) { PayOwners(f.Cash, buyer, stakes, paid, "business purchase cancelled", false); return false; }
            string cause = WhyFailing(f);
            // the old creditors and owner are paid out of what the firm holds, leaving the working capital in the business
            long free = Math.Max(0, f.Cash.Balance - working);
            if (f.Loan != null)
            {
                var l = f.Loan; long pay = Math.Min(l.Principal, free);
                if (pay > 0) { Ledger.Retire(f.Cash, pay, "loan repaid on sale"); free -= pay; }
                long loss = l.Principal - pay;
                if (loss > 0) { l.Bank.WrittenOff += loss; l.Bank.writtenOffToday += loss; l.Bank.Defaults++; }
                l.Principal = 0; EndLoan(l);
            }
            if (free > 0 && f.Owner != null && f.Owner.members.Count > 0) PayOwners(f.Cash, f.Owner, f.partners, free, "sale proceeds", false);
            f.Owner = buyer; f.partners.Clear(); f.partners.AddRange(stakes);
            f.lossDays = 0; f.unpaidDays = 0; f.idleDays = 0; f.profitEma = 0;
            f.WageOffer = Math.Max(t.MinWage, t.Wage); f.OwnAccount = false;
            t.FirmsSold++;
            AddNews("sold", t, f.Name + " in " + t.Name + " was sold to the " + buyer.Surname + " family" + With(f.partners) + (f.partners.Count > 0 ? "," : "") + " instead of closing (" + why + ").", cause);
            return true;
        }

        /// <summary>
        /// The receiver of a closed business auctions its stock of a good that keeps: shops, makers of the good and firms that use it
        /// bid in turn. The lot goes for whatever the room will pay, so a good that keeps is not thrown away while anyone has a coin for it.
        /// </summary>
        long Auction(Firm f, int g, long units)
        {
            var t = f.Town; long sold = 0;
            var room = new List<Firm>();
            foreach (var x in t.firms) if (x != f && x.Open && x.Cash.Balance > x.wageBillEma * 14 && (x.Kind == FirmKind.Shop || x.Kind == FirmKind.Producer && (x.Recipe.MainOutput.Index == g || x.Recipe.Inputs.Any(i => i.Key.Index == g)))) room.Add(x);
            long fair = Math.Max(1, (t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice) / 2);
            for (int i = 0; i < room.Count && sold < units; i++)
            {
                var b = room[i];
                long share = (units - sold + room.Count - i - 1) / (room.Count - i);
                long purse = (b.Cash.Balance - b.wageBillEma * 14) / 3;
                long price = Math.Min(fair, purse / share);
                if (price <= 0) { price = 1; share = Math.Min(share, purse); }
                if (share <= 0) continue;
                Ledger.Transfer(b.Cash, f.Cash, share * price, "liquidation"); GoodsLedger.Move(f.Stock, b.Stock, g, share);
                if (b.costEma[g] <= 0) b.costEma[g] = price;
                if (b.Kind == FirmKind.Shop && b.Price[g] <= 0) { b.Price[g] = Math.Max(1, t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice); t.sellersDirty = true; }
                sold += share;
            }
            return sold;
        }

        void CloseFirm(Firm f, string kind, string why)
        {
            var t = f.Town;
            if (!f.Open) return;
            if (kind != "sold" && kind != "destroyed" && TrySell(f, why)) return;
            string cause = kind == "destroyed" ? null : WhyFailing(f);
            f.ClosedDay = Day; f.ClosedReason = why;
            if (kind != "destroyed" && f.Kind == FirmKind.Producer && f.Recipe != null && f.Recipe.BuildDays > 0 && !Building(f)) { t.mothballed.TryGetValue(f.Recipe.Id, out int m); t.mothballed[f.Recipe.Id] = m + Math.Max(f.builtCrew, f.workers.Count); } // the plant stays, shut in
            foreach (var w in f.workers.ToArray()) Quit(w);
            t.firms.Remove(f); t.sellersDirty = true;
            if (t.Market.Shop == f) t.Market.Shop = null;
            // stock goes to another merchant at a knock-down price, or to waste
            var buyer = t.firms.FirstOrDefault(x => x.Kind == FirmKind.Shop && x.Open);
            for (int g = 0; g < goods.Count; g++)
            {
                long u = f.Stock[g]; if (u <= 0) continue;
                if (goods[g].SpoilPerDayBp < 300) u -= Auction(f, g, u);
                if (u > 0 && buyer != null)
                {
                    long bid = Math.Max(1, MerchantBid(buyer, goods[g]) / 2);
                    long n = Math.Min(u, buyer.Cash.Balance / 3 / bid);
                    if (n > 0) { Ledger.Transfer(buyer.Cash, f.Cash, n * bid, "liquidation"); GoodsLedger.Move(f.Stock, buyer.Stock, g, n); AddCost(buyer, goods[g], n, n * bid); if (buyer.Price[g] <= 0) buyer.Price[g] = MerchantBid(buyer, goods[g]); u -= n; }
                }
                ConsumeGoods(f.Stock, g, u);
            }
            if (f.Equipment != null) for (int g = 0; g < goods.Count; g++) ConsumeGoods(f.Equipment, g, f.Equipment[g]);
            if (f.Loan != null)
            {
                var l = f.Loan;
                long pay = Math.Min(l.Principal, f.Cash.Balance);
                if (pay > 0) Ledger.Retire(f.Cash, pay, "loan repaid on closing");
                long loss = l.Principal - pay;
                if (loss > 0) { l.Bank.WrittenOff += loss; l.Bank.writtenOffToday += loss; l.Bank.Defaults++; if (Day - f.FoundedDay < 720 && f.FoundedDay > 0) l.Bank.startupsFailed += 100; kind = "bankrupt"; }
                l.Principal = 0; EndLoan(l);
            }
            if (f.Cash.Balance > 0)
            {
                if (f.Owner != null && f.Owner.members.Count > 0) PayOwners(f.Cash, f.Owner, f.partners, f.Cash.Balance, "liquidation", false);
                else Ledger.Transfer(f.Cash, t.Treasury, f.Cash.Balance, "liquidation");
            }
            Ledger.Close(f.Cash); f.Stock.Closed = true; if (f.Equipment != null) f.Equipment.Closed = true;
            closedFirms.Add(f); t.FirmsClosed++;
            AddNews(kind, t, f.Name + (kind == "bankrupt" ? " went bankrupt" : " closed") + " in " + t.Name + " (" + why + ").", cause);
        }

        // ---------------------------------------------------------------- founding

        string WhyFounded(Town t, Good g, int rivals)
        {
            if (t.unmetEmaMilli[g.Index] >= 1000) return "people in " + t.Name + " are going without " + Low(g);
            return rivals == 0 ? "nobody in town makes " + Low(g) + " yet" : "the " + Low(g) + " makers already here are doing well";
        }

        /// <summary>The line of business a would-be founder cannot help noticing: the one whose output the town most visibly goes without.</summary>
        Recipe Noticed(Town t, List<Recipe> cands)
        {
            Recipe best = null; long most = 0;
            foreach (var c in cands)
            {
                int g = c.MainOutput.Index;
                long v = t.unmetEmaMilli[g] / 1000 * (t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice);
                if (v > most) { most = v; best = c; }
            }
            return best ?? cands[rng.Range(0, cands.Count - 1)];
        }

        List<Recipe> Candidates(Town t)
        {
            var set = new HashSet<string>(t.canBuild);
            // know-how spreads across a nation, but a mine, well or fishery needs the deposit: those stay where the town can build them or already works them
            foreach (var tt in t.Nation != null ? t.Nation.towns : new List<Town> { t }) foreach (var f in tt.firms) if (f.Recipe != null && (f.Recipe.Resource == null || tt == t)) set.Add(f.Recipe.Id);
            return set.OrderBy(x => x, StringComparer.Ordinal).Where(recipes.ContainsKey).Select(x => recipes[x]).ToList();
        }

        void Founding(Town t)
        {
            var cands = Candidates(t); if (cands.Count == 0) return;
            long wageHour = Math.Max(t.MinWage, t.Wage * 105 / 100);
            long dailyWage = DailyWage(wageHour);
            int policy = BankOf(t)?.PolicyRateBp ?? 0;
            // founders hire from the people looking for work (less the jobs already on offer), and see each other's new businesses
            long free = t.Unemployed; foreach (var x in t.firms) if (x.Open) free -= x.Vacancies;
            free = Math.Max(free, t.Workforce / 50); // a few can always be tempted away from other jobs
            var claimed = new long[goods.Count];
            // wells and mines already being built will soon supply part of the shortage
            foreach (var x in t.firms) if (x.Open && x.Recipe != null && Building(x)) claimed[x.Recipe.MainOutput.Index] += (long)x.workers.Count * OutputPerWorkerMilli(t, x.Recipe, null);
            foreach (var fam in t.families.ToArray())
            {
                if (fam.members.Count == 0 || !rng.Chance(fam.EntrepreneurshipBp)) continue;
                if (free <= 0) break;
                // a would-be founder looks at a few lines of business and picks the one that seems to pay best
                Recipe r = null; long bestMargin = long.MinValue;
                for (int look = 0; look < 3; look++)
                {
                    var c = look == 0 ? Noticed(t, cands) : cands[rng.Range(0, cands.Count - 1)];
                    long cp = t.avgPrice[c.MainOutput.Index] > 0 ? t.avgPrice[c.MainOutput.Index] : c.MainOutput.BasePrice;
                    long ci = 0; foreach (var inp in c.Inputs) ci += (long)inp.Value * (t.avgPrice[inp.Key.Index] > 0 ? t.avgPrice[inp.Key.Index] : inp.Key.BasePrice);
                    long m = (cp - ci / Math.Max(1, c.MainQty)) * OutputPerWorkerMilli(t, c, null) / 1000 - dailyWage + t.unmetEmaMilli[c.MainOutput.Index] / 1000 * cp / 100;
                    if (m > bestMargin) { bestMargin = m; r = c; }
                }
                var g = r.MainOutput;
                long price = t.avgPrice[g.Index] > 0 ? t.avgPrice[g.Index] : g.BasePrice;
                long opw = OutputPerWorkerMilli(t, r, null);
                if (opw <= 0) continue;
                long inputPerUnit = 0;
                foreach (var inp in r.Inputs) inputPerUnit += (long)inp.Value * (t.avgPrice[inp.Key.Index] > 0 ? t.avgPrice[inp.Key.Index] : inp.Key.BasePrice);
                inputPerUnit /= Math.Max(1, r.MainQty);
                long marginPerWorker = (price - inputPerUnit) * opw / 1000 - dailyWage;
                if (marginPerWorker <= 0) continue;
                // founders look at how the businesses already in this line are doing here: entry follows their profits, or plain unmet demand
                long incProfit = 0, incWorkers = 0, spare = 0; int inc = 0;
                foreach (var x in t.firms) if (x.Open && x.Recipe == r)
                {
                    inc++; incProfit += x.profitEma; incWorkers += x.workers.Count;
                    if (x.UtilisationBp < 9000) spare += (long)x.workers.Count * opw * (9000 - x.UtilisationBp) / 10000; // staff with time on their hands would serve new customers first
                }
                long open = Math.Max(0, t.unmetEmaMilli[g.Index] - spare);
                if (inc > 0 && open < opw)
                {
                    if (incProfit <= 0) continue;
                    marginPerWorker = Math.Min(marginPerWorker, incProfit / Math.Max(1, incWorkers));
                }
                int sellers = t.sellers[g.Index].Count;
                long demandMilli = open + t.salesEmaMilli[g.Index] / (sellers + 1) - claimed[g.Index];
                // new firms start small and grow by hiring (US Census BDS: start-ups average about six employees)
                long workers = Clamp(Math.Min(demandMilli / opw, free), 0, S.StartupMaxWorkers);
                if (workers <= 0) continue;
                long equipPrice = capitalIdx >= 0 ? t.Market.Price(goods[capitalIdx], PriceKind.Retail) : 0;
                long perWorker = (S.StartupMonths * 30L + r.BuildDays) * dailyWage + equipPrice * S.CapitalPerWorker + inputPerUnit * opw / 1000 * 7;
                // most businesses start small: as many jobs as the founder can put 30% down on
                long canStake = fam.Wealth * (10000 - fam.RiskAversionBp / 2) / 20000;
                var partners = new List<(Family family, long amount)>();
                if (PartnersOn && canStake * 10 / 3 < workers * perWorker && canStake * 10000 >= perWorker * 3 / 10 * Q.LeadStakeBp) partners = Gather(t, fam, workers * perWorker * 3 / 10 - canStake, marginPerWorker * 360 * 10000 / Math.Max(1, perWorker));
                canStake += Sum(partners);
                workers = Math.Min(workers, canStake * 10 / 3 / Math.Max(1, perWorker));
                if (workers <= 0) continue;
                long startup = workers * perWorker;
                long profitYear = marginPerWorker * workers * 360;
                long returnBp = profitYear * 10000 / Math.Max(1, startup);
                long hurdle = Math.Max(0, policy - 100) + fam.RiskAversionBp * 4 / 10 + 500;
                if (returnBp < hurdle) continue;
                long equity = Math.Min(startup, fam.Wealth * (10000 - fam.RiskAversionBp / 2) / 20000);
                if (equity + Sum(partners) < startup * 3 / 10) continue;
                var f = NewFirm("f" + (firmCounter + 1) + "-" + r.Id, fam.Surname + " " + g.Name, t, r, FirmKind.Producer, fam);
                PrimeNewFirm(f, price, demandMilli, (int)workers);
                if (r.BuildDays > 0 && t.mothballed.TryGetValue(r.Id, out int shut) && shut > 0) { f.prebuilt = true; f.builtCrew = shut; t.mothballed[r.Id] = Math.Max(0, shut - (int)workers); } // reopening a shut plant needs no building
                long paid = TakeFromFamily(fam, f.Cash, equity, "founding equity");
                if (partners.Count > 0) paid += JoinIn(partners, f.Cash, paid, f.partners, "partner's stake");
                if (startup - paid > 0 && !Lend(f, startup - paid, marginPerWorker * workers))
                {
                    // the bank said no: start with what the founder's own money pays for, or give up
                    int afford = (int)(f.Cash.Balance / Math.Max(1, perWorker));
                    if (afford <= 0) { PayOwners(f.Cash, fam, f.partners, f.Cash.Balance, "founding abandoned", false); f.partners.Clear(); f.ClosedDay = Math.Max(1, Day); t.firms.Remove(f); t.sellersDirty = true; continue; }
                    f.Vacancies = Math.Min(f.Vacancies, afford); workers = f.Vacancies; if (r.BuildDays > 0 && !f.prebuilt) f.builtCrew = afford;
                }
                claimed[g.Index] += workers * opw; free -= workers;
                t.FirmsOpened++;
                AddNews("founded", t, "The " + fam.Surname + " family" + With(f.partners) + (f.partners.Count > 0 ? "," : "") + " started " + f.Name + " in " + t.Name + " (" + r.Id + ", " + f.Vacancies + (f.Vacancies == 1 ? " job)." : " jobs)."), WhyFounded(t, g, inc));
            }
        }

        /// <summary>
        /// Own-account work: when wage jobs are scarce, some unemployed adults start working for themselves in a line that has
        /// unmet or shared demand. They need only tools and a week of inputs, not months of wages, so this is the usual way out
        /// of a local slump (in the US about 2% of the unemployed move into self-employment each month).
        /// </summary>
        void SelfEmployment(Town t)
        {
            if (S.SelfEmploymentPerMonthBp <= 0) return;
            var cands = Candidates(t); if (cands.Count == 0) return;
            var claimed = new long[goods.Count];
            int meanEnt = Math.Max(1, S.Traits.EntrepreneurshipBp.Mean);
            foreach (var fam in t.families.ToArray())
            {
                if (fam.members.Count == 0) continue;
                foreach (var p in fam.members.ToArray())
                {
                    if (!p.WantsWork || p.Employer != null || p.AgeYears < S.AdultAge || p.AgeYears >= S.RetirementAge || p.UnemployedDays < 30) continue;
                    if (!rng.Chance((int)Math.Min(10000, (long)S.SelfEmploymentPerMonthBp * fam.EntrepreneurshipBp / meanEnt))) continue;
                    Recipe r = null; long best = 0, bestOpw = 0, bestInputs = 0, bestPrice = 0;
                    for (int look = 0; look < 3; look++)
                    {
                        var c = look == 0 ? Noticed(t, cands) : cands[rng.Range(0, cands.Count - 1)];
                        long opw = OutputPerWorkerMilli(t, c, null) * p.SkillBp / 10000; if (opw <= 0) continue;
                        // one person on their own account cannot sink a well or build a mill: that takes a construction crew and a loan
                        if (c.BuildDays > 0 && !(t.mothballed.TryGetValue(c.Id, out int shutIn) && shutIn > 0)) continue;
                        var g = c.MainOutput;
                        long demand = t.unmetEmaMilli[g.Index] + t.salesEmaMilli[g.Index] / (t.sellers[g.Index].Count + 1) - claimed[g.Index];
                        if (demand < opw) continue;
                        long price = t.avgPrice[g.Index] > 0 ? t.avgPrice[g.Index] : g.BasePrice;
                        long inputs = 0; foreach (var inp in c.Inputs) inputs += (long)inp.Value * (t.avgPrice[inp.Key.Index] > 0 ? t.avgPrice[inp.Key.Index] : inp.Key.BasePrice);
                        inputs /= Math.Max(1, c.MainQty);
                        // what a day's work would earn, against what the person gets for not working
                        long earn = (price - inputs) * opw / 1000;
                        if (earn > best) { best = earn; r = c; bestOpw = opw; bestInputs = inputs; bestPrice = price; }
                    }
                    if (r == null || best <= t.UnemploymentBenefit) continue;
                    long equip = capitalIdx >= 0 ? t.Market.Price(goods[capitalIdx], PriceKind.Retail) * S.CapitalPerWorker : 0;
                    long startup = equip + bestInputs * bestOpw / 1000 * 7 + DailyWage(t.MinWage) * 7;
                    if (fam.Wealth / 2 < startup) continue;
                    var f = NewFirm("f" + (firmCounter + 1) + "-" + r.Id, p.FirstName + " " + fam.Surname + ", " + r.MainOutput.Name, t, r, FirmKind.Producer, fam);
                    PrimeNewFirm(f, bestPrice, bestOpw, 1);
                    if (r.BuildDays > 0 && t.mothballed.TryGetValue(r.Id, out int shut1) && shut1 > 0) { f.prebuilt = true; f.builtCrew = shut1; t.mothballed[r.Id] = shut1 - 1; } // takes over a shut-in plant
                    f.OwnAccount = true; f.Vacancies = 0; f.WageOffer = Math.Max(1, t.MinWage); // the owner pays themself the least and keeps the rest as profit
                    TakeFromFamily(fam, f.Cash, startup, "own-account start");
                    int idle = p.UnemployedDays;
                    Hire(f, p);
                    claimed[r.MainOutput.Index] += bestOpw;
                    t.FirmsOpened++; t.SelfEmployedStarts++;
                    AddNews("founded", t, p.FirstName + " " + fam.Surname + " started " + f.Name + " in " + t.Name + " (" + r.Id + ", own account).", "out of work for " + Math.Max(1, idle / 30) + " months");
                }
            }
        }

        /// <summary>
        /// A small business that cannot carry its staff: an owner (or a grown child) without other work lets them go and runs it alone,
        /// as most real businesses are run. Only where one pair of hands can do it, and while it brings in more than not working.
        /// </summary>
        bool GoSolo(Firm f)
        {
            var t = f.Town; if (S.SelfEmploymentPerMonthBp <= 0 || f.OwnAccount || f.Kind != FirmKind.Producer || f.Recipe.BuildDays > 0 || f.Loan != null || f.workers.Count > 4) return false;
            var fam = f.Owner; if (fam == null || fam.Town != t) return false;
            Person p = null; foreach (var m in fam.members) if (m.WantsWork && (m.Employer == null || m.Employer == f) && m.army == null && m.AgeYears >= S.AdultAge && m.AgeYears < S.RetirementAge && (p == null || m.SkillBp > p.SkillBp)) p = m;
            if (p == null) return false;
            var r = f.Recipe; int g = r.MainOutput.Index; long opw = OutputPerWorkerMilli(t, r, f) * p.SkillBp / 10000, price = t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice;
            long inputs = NormalUnitCost(f, g) - NormalPay(f), sells = Math.Min(opw, t.unmetEmaMilli[g] + t.salesEmaMilli[g] / Math.Max(1, t.sellers[g].Count));
            if ((price - inputs) * sells / 1000 <= Math.Max(t.UnemploymentBenefit, DailyWage(t.MinWage))) return false;
            foreach (var w in f.workers.ToArray()) if (w != p) Quit(w);
            f.OwnAccount = true; f.WageOffer = Math.Max(1, t.MinWage); f.lossDays = 0; f.idleDays = 0; f.unpaidDays = 0;
            if (p.Employer != f) Hire(f, p);
            f.Vacancies = 0; f.lastVacancies = 0; f.Price[g] = Math.Max(1, price);
            return true;
        }

        void PrimeNewFirm(Firm f, long price, long demandMilli, int workers)
        {
            f.slot = firmCounter++;
            var g = f.Recipe.MainOutput;
            f.Price[g.Index] = Math.Max(1, price);
            f.salesEmaMilli[g.Index] = demandMilli;
            if (f.Recipe.BuildDays > 0) f.Vacancies = f.builtCrew = workers; // a mine or a mill is built for its full crew
            else f.Vacancies = (workers + 1) / 2; // others open with half the crew they plan for and take on the rest as orders come
            f.lastVacancies = 0;
            f.WageOffer = Math.Max(f.Town.MinWage, f.Town.Wage * 105 / 100);
            f.costEma[g.Index] = price * 8 / 10;
            if (capitalIdx >= 0) f.Equipment = GoodsLedger.Open(f.Id + ":equipment");
        }
    }
}
