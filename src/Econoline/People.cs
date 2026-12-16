using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    // People and families: generation from strata, buying and consuming, births, deaths, pairing, leaving home,
    // schooling, experience, inheritance and migration.
    public sealed partial class World
    {
        int[] deathPpmPerDay;   // by age in years
        int[] ageCdfPpm;        // stable age distribution for generating people

        void BuildMortality()
        {
            // Gompertz hazard h(a) = A e^(B a); A is solved so that life expectancy at birth matches the setting.
            const double B = 0.085;
            double infant = S.InfantMortalityBp / 10000.0, target = Math.Max(20, S.LifeExpectancyYears);
            double lo = 1e-7, hi = 1e-1;
            for (int it = 0; it < 80; it++)
            {
                double mid = Math.Sqrt(lo * hi);
                if (LifeExpectancy(mid, B, infant) > target) lo = mid; else hi = mid;
            }
            double A = Math.Sqrt(lo * hi);
            deathPpmPerDay = new int[131];
            ageCdfPpm = new int[101];
            double surv = 1, cum = 0; var w = new double[101];
            for (int a = 0; a <= 130; a++)
            {
                double q = a == 0 ? infant : 1 - Math.Exp(-A * Math.Exp(B * a));
                if (a >= 125) q = 1;
                deathPpmPerDay[a] = (int)Math.Min(1000000, Math.Round(q * 1e6 / 360));
                if (a <= 100) { w[a] = surv * Math.Pow(0.99, a); cum += w[a]; }
                surv *= 1 - q;
            }
            double run = 0;
            for (int a = 0; a <= 100; a++) { run += w[a]; ageCdfPpm[a] = (int)Math.Round(run / cum * 1e6); }
            ageCdfPpm[100] = 1000000;
        }

        static double LifeExpectancy(double A, double B, double infant)
        {
            double s = 1, e = 0;
            for (int a = 0; a < 130; a++) { double q = a == 0 ? infant : 1 - Math.Exp(-A * Math.Exp(B * a)); e += s * (1 - q / 2); s *= 1 - q; }
            return e;
        }

        int SampleAge(int minYears)
        {
            for (int tries = 0; tries < 50; tries++)
            {
                int u = (int)(rng.Next() % 1000000UL), a = 0;
                while (a < 100 && ageCdfPpm[a] <= u) a++;
                if (a >= minYears) return a * 360 + rng.Range(0, 359);
            }
            return minYears * 360;
        }

        Person NewPerson(int ageDays, int skill)
        {
            return new Person(++nextPersonId) { AgeDays = ageDays, Sex = rng.Range(0, 1) == 0 ? Sex.Female : Sex.Male, SkillBp = Math.Max(1000, skill) };
        }

        Family NewFamily(Town t, string origin, HouseholdDefinition h, Family like)
        {
            var id = "fam:" + (++familyCounter);
            var f = new Family(id, t, Ledger.Open(id, AccountKind.Household, t.currency), GoodsLedger.Open(id), goods.Count, Math.Max(1, S.KnownSellers)) { Number = familyCounter, Origin = origin, Class = origin };
            var tr = S.Traits;
            int Draw(TraitDefinition d, int parent) => like == null ? rng.Trait(d.Mean, d.SpreadBp) : (int)Math.Max(0, (parent + (long)rng.Trait(d.Mean, d.SpreadBp)) / 2);
            f.PatienceMonths = Math.Max(1, Draw(tr.PatienceMonths, like?.PatienceMonths ?? 0));
            f.RiskAversionBp = Math.Min(10000, Draw(tr.RiskAversionBp, like?.RiskAversionBp ?? 0));
            f.PriceSearchBp = Draw(tr.PriceSearchBp, like?.PriceSearchBp ?? 0);
            f.MobilityBp = Draw(tr.MobilityBp, like?.MobilityBp ?? 0);
            f.AdaptationBp = Math.Max(50, Math.Min(10000, Draw(tr.AdaptationBp, like?.AdaptationBp ?? 0)));
            f.EntrepreneurshipBp = Draw(tr.EntrepreneurshipBp, like?.EntrepreneurshipBp ?? 0);
            f.ReservationDecayBp = Draw(tr.ReservationDecayBp, like?.ReservationDecayBp ?? 0);
            f.JobSearchBp = Draw(tr.JobSearchBp, like?.JobSearchBp ?? 0);
            f.TasteBp = h?.TasteBp ?? like?.TasteBp ?? 10000;
            f.needDefs = h?.Needs ?? like?.needDefs ?? t.needDefs ?? new List<NeedDefinition>();
            f.wantDefs = h?.Wants ?? like?.wantDefs ?? t.wantDefs ?? new List<WantDefinition>();
            f.needCarryMilli = new long[f.needDefs.Count];
            f.bank = BankOf(t);
            t.families.Add(f);
            return f;
        }

        void Join(Family f, Person p) { p.Family = f; f.members.Add(p); }

        void GenerateStratum(Town t, HouseholdDefinition h)
        {
            int remaining = Math.Max(0, h.Population);
            var fams = new List<Family>();
            int eduYears = Math.Max(0, S.SchoolEndAge - S.SchoolStartAge);
            int Skill(int ageDays)
            {
                int s = rng.Trait(h.SkillBp, h.SkillSpreadBp);
                int age = ageDays / 360;
                if (age < S.SchoolEndAge) s -= S.EducationSkillPerYearBp * Math.Min(eduYears, S.SchoolEndAge - Math.Max(age, S.SchoolStartAge));
                return s;
            }
            while (remaining > 0)
            {
                var f = NewFamily(t, h.Id, h, null);
                fams.Add(f);
                int headAge = SampleAge(S.AdultAge);
                var head = NewPerson(headAge, Skill(headAge)); Join(f, head); remaining--;
                if (remaining > 0 && head.AgeYears < 80 && rng.Chance(5500))
                {
                    int pa = Math.Max(S.AdultAge * 360, headAge + rng.Range(-5 * 360, 5 * 360));
                    var partner = NewPerson(pa, Skill(pa)); partner.Sex = head.Sex == Sex.Female ? Sex.Male : Sex.Female;
                    partner.partner = head; head.partner = partner; Join(f, partner); remaining--;
                }
                int hy = head.AgeYears;
                if (hy >= 20 && hy <= 58)
                {
                    int u = rng.Bp(); int kids = u < 2800 ? 0 : u < 5300 ? 1 : u < 8000 ? 2 : u < 9500 ? 3 : 4;
                    int maxAge = Math.Min(S.AdultAge - 1, hy - 19);
                    for (int k = 0; k < kids && remaining > 0; k++)
                    {
                        int ca = rng.Range(0, maxAge * 360 + 359);
                        var c = NewPerson(ca, Skill(ca)); Join(f, c); remaining--;
                    }
                }
            }
            // who wants paid work
            int adults = 0;
            foreach (var f in fams) foreach (var p in f.members) if (p.AgeYears >= S.AdultAge && p.AgeYears < S.RetirementAge) adults++;
            int part = h.Workforce > 0 && adults > 0 ? (int)Math.Min(10000, (long)h.Workforce * 10000 / adults) : 7500;
            foreach (var f in fams) foreach (var p in f.members)
                {
                    p.WantsWork = p.AgeYears >= S.AdultAge && p.AgeYears < S.RetirementAge && rng.Chance(part);
                    p.ReservationWage = Math.Max(t.MinWage, t.OpeningWage * 9 / 10);
                    if (p.AgeYears >= S.SchoolEndAge) p.SchoolDays = eduYears * 360;
                    else if (p.AgeYears > S.SchoolStartAge) p.SchoolDays = (p.AgeYears - S.SchoolStartAge) * 360;
                }
            // cash, split unevenly
            var weights = new long[fams.Count]; long total = 0;
            for (int i = 0; i < fams.Count; i++)
            {
                long b = rng.Trait(10000, Math.Min(9500, h.CashSpreadBp)) + 500;
                weights[i] = b * b / 10000 * fams[i].members.Count; total += weights[i];
            }
            long left = h.Cash;
            for (int i = 0; i < fams.Count; i++)
            {
                long c = i == fams.Count - 1 ? left : total <= 0 ? 0 : (long)((decimal)h.Cash * weights[i] / total);
                c = Math.Min(c, left); left -= c;
                Ledger.Issue(fams[i].Wallet, c, "opening household cash");
            }
        }

        void PrimeFamily(Family f)
        {
            var t = f.Town;
            long income = 0;
            foreach (var p in f.members) if (p.Employer != null) income += DailyPay(p.Employer, p) * (10000 - t.IncomeTaxBp) / 10000;
            f.ExpectedIncome = income;
            long needCost = 0;
            for (int i = 0; i < f.needDefs.Count; i++)
            {
                var nd = f.needDefs[i]; var g = Good(nd.Good);
                long daily = WeightedHeads(f) * nd.PerHeadMilli / 1000;
                needCost += daily * g.BasePrice / 1000;
            }
            f.needSpendEma = needCost;
            for (int g = 0; g < goods.Count; g++) FillKnown(f, g);
        }

        /// <summary>Thousandths of an adult's consumption: children eat about 60%.</summary>
        long WeightedHeads(Family f)
        {
            long w = 0; foreach (var p in f.members) if (p.army == null) w += p.AgeYears < S.AdultAge ? 600 : 1000; return w; // soldiers eat with the army
        }

        void FillKnown(Family f, int g)
        {
            var list = f.Town.sellers[g]; var k = f.Known[g];
            for (int i = 0; i < k.Length; i++)
            {
                if (k[i] != null && k[i].Open && k[i].Town == f.Town) continue;
                k[i] = null;
                if (list.Count == 0) continue;
                for (int tries = 0; tries < 4 && k[i] == null; tries++)
                {
                    var c = list[rng.Range(0, list.Count - 1)];
                    if (Array.IndexOf(k, c) < 0) k[i] = c;
                }
            }
        }

        // ---------------------------------------------------------------- shopping

        /// <summary>Buys up to qty of g from the family's known sellers, cheapest first, within maxSpend (price plus sales tax).</summary>
        long FamilyBuy(Family f, int g, long qty, long maxSpend, out long spent)
        {
            spent = 0; if (qty <= 0 || maxSpend <= 0) return 0;
            var t = f.Town; var k = f.Known[g];
            if (rng.Chance(f.PriceSearchBp)) Discover(f, g, false);
            long bought = 0; bool noted = false; Firm[] firstOut = null;
            for (int round = 0; round <= k.Length && bought < qty; round++)
            {
                Firm best = null; int emptySlot = -1; long bestCost = 0;
                for (int i = 0; i < k.Length; i++)
                {
                    var s = k[i];
                    if (s == null || !s.Open || s.Town != t || s.Price[g] <= 0) { k[i] = null; emptySlot = i; continue; }
                    if (s.Stock[g] <= 0) continue;
                    long cost = Trouble(f, s, g);
                    if (best == null || cost < bestCost) { best = s; bestCost = cost; }
                }
                if (best == null)
                {
                    // everyone known is out: note the missed sale once, shared among them, then ask around for one other seller
                    if (!noted) { noted = true; firstOut = (Firm[])k.Clone(); }
                    if (!Discover(f, g, true)) break;
                    continue;
                }
                long p = best.Price[g], unit = p + p * t.SalesTaxBp / 10000;
                long n = Math.Min(qty - bought, best.Stock[g]);
                if (unit > 0) n = Math.Min(n, (maxSpend - spent) / unit);
                if (n <= 0) break;
                Sale(best, goods[g], n, p, f.Wallet, f.Pantry, "retail");
                long tax = n * (p * t.SalesTaxBp / 10000);
                if (tax > 0) { Ledger.Transfer(f.Wallet, t.Treasury, tax, "sales tax"); TaxIn(t, tax); }
                spent += n * p + tax; bought += n;
            }
            if (bought < qty && spent < maxSpend)
            {
                t.unmetToday[g] += qty - bought;
                // a sale was lost only if the family went without in the end: shared among the sellers it found empty
                if (firstOut != null) { int c = 0; foreach (var s in firstOut) if (s != null) c++; if (c > 0) foreach (var s in firstOut) if (s != null) s.missedToday[g] += (qty - bought + c - 1) / c; }
            }
            return bought;
        }

        /// <summary>Learns of another seller: replaces the dearest (or an empty) slot if the newcomer is cheaper.</summary>
        bool Discover(Family f, int g, bool needStock)
        {
            var list = f.Town.sellers[g]; if (list.Count == 0) return false;
            var k = f.Known[g];
            for (int tries = 0; tries < (needStock ? 8 : 3); tries++)
            {
                var c = list[rng.Range(0, list.Count - 1)];
                if (!c.Open || Array.IndexOf(k, c) >= 0 || (needStock && c.Stock[g] <= 0)) continue;
                int worst = -1; long worstScore = -1;
                for (int i = 0; i < k.Length; i++)
                {
                    long score = k[i] == null || !k[i].Open || k[i].Town != f.Town ? long.MaxValue : k[i].Stock[g] <= 0 ? long.MaxValue / 2 : Trouble(f, k[i], g);
                    if (score > worstScore) { worstScore = score; worst = i; }
                }
                if (worst >= 0 && (worstScore > Trouble(f, c, g) || needStock)) { k[worst] = c; return true; }
            }
            return false;
        }

        /// <summary>
        /// What buying from a seller costs a family, trouble included: the price, plus how far out of its way the shop is and how little it
        /// likes the place. Each family sees each seller differently, so a seller a coin cheaper does not win the whole town.
        /// </summary>
        long Trouble(Family f, Firm s, int g) => Trouble(f.Number, s, g, S.SellerPreferenceBp);

        long Trouble(int buyer, Firm s, int g, int pickyBp)
        {
            if (pickyBp <= 0) return s.Price[g];
            uint h = (uint)(buyer * 73856093) ^ (uint)(s.slot * 19349663); h = (h ^ (h >> 15)) * 2246822519u; h ^= h >> 13;
            return s.Price[g] * 64 * (10000 + h % (uint)pickyBp) / 10000;
        }

        long KnownPrice(Family f, int g)
        {
            long best = 0;
            foreach (var s in f.Known[g]) if (s != null && s.Open && s.Town == f.Town && s.Stock[g] > 0 && (best == 0 || s.Price[g] < best)) best = s.Price[g];
            return best;
        }

        void Households(Town t)
        {
            int n = t.families.Count; if (n == 0) return;
            long avgIncomePerHead = 0; { long inc = 0, heads = 0; foreach (var f in t.families) { inc += f.ExpectedIncome; heads += f.members.Count; } avgIncomePerHead = heads == 0 ? 0 : inc / heads; }
            int start = rng.Range(0, n - 1);
            for (int j = 0; j < n; j++)
            {
                var f = t.families[(start + j) % n];
                if (f.members.Count == 0) continue;
                long heads = WeightedHeads(f), needSpent = 0, needUnits = 0, unmet = 0;
                HomeProduction(f);

                // 1. needs: keep a few days in the pantry, buying the cheapest way to fill each need, then eat
                for (int i = 0; i < f.needDefs.Count; i++)
                {
                    var nd = f.needDefs[i];
                    f.needCarryMilli[i] += heads * nd.PerHeadMilli / 1000;
                    long today = f.needCarryMilli[i] / 1000; f.needCarryMilli[i] -= today * 1000;
                    if (today <= 0) continue;
                    var main = Good(nd.Good);
                    int chosen = main.Index; long chosenMilli = 1000, bestCost = long.MaxValue;
                    void Consider(Good g, long milli) { long p = KnownPrice(f, g.Index); if (p > 0 && p * milli / 1000 < bestCost) { bestCost = p * milli / 1000; chosen = g.Index; chosenMilli = milli; } }
                    Consider(main, 1000);
                    if (nd.Substitutes != null) foreach (var sd in nd.Substitutes) Consider(Good(sd.Good), Math.Max(1, sd.UnitsMilli));
                    long wantUnits = (today * 3 * chosenMilli + 999) / 1000 - f.Pantry[chosen];
                    if (t.rationMilli[chosen] > 0) wantUnits = Math.Min(wantUnits, Math.Max(1, (long)f.members.Count * t.rationMilli[chosen] / 1000));
                    if (wantUnits > 0)
                    {
                        long got = FamilyBuy(f, chosen, wantUnits, f.Cash, out long sp); needSpent += sp;
                        // the first choice ran out: a hungry family looks for anything else that fills the need
                        long shortMilli = (wantUnits - got) * 1000000 / Math.Max(1, chosenMilli); // need units x1000
                        void Fallback(int alt, long milli)
                        {
                            if (shortMilli <= 0 || alt == chosen) return;
                            long q = (shortMilli * milli + 999999) / 1000000 - f.Pantry[alt]; if (q <= 0) return;
                            long b = FamilyBuy(f, alt, q, f.Cash, out long sp2); needSpent += sp2;
                            shortMilli -= b * 1000000 / Math.Max(1, milli);
                        }
                        Fallback(main.Index, 1000);
                        if (nd.Substitutes != null) foreach (var sd in nd.Substitutes) Fallback(Good(sd.Good).Index, Math.Max(1, sd.UnitsMilli));
                    }
                    // eat: the chosen good first, then the main good and substitutes
                    long left = today;
                    left = Eat(f, chosen, chosenMilli, left);
                    if (left > 0 && chosen != main.Index) left = Eat(f, main.Index, 1000, left);
                    if (left > 0 && nd.Substitutes != null) foreach (var sd in nd.Substitutes) if (left > 0 && Good(sd.Good).Index != chosen) left = Eat(f, Good(sd.Good).Index, Math.Max(1, sd.UnitsMilli), left);
                    needUnits += today; unmet += left;
                }
                f.needUnitsToday = needUnits; f.unmetUnitsToday = unmet;
                t.needToday += needUnits; t.unmetNeedToday += unmet;
                int hungerToday = needUnits <= 0 ? 0 : (int)(unmet * 10000 / needUnits);
                foreach (var p in f.members) p.HungerBp = (int)Ema(p.HungerBp, hungerToday, 1000);
                f.needSpendEma = Ema(f.needSpendEma, needSpent, 1000);

                // 2. comforts: spend part of income above needs, and run savings toward their target
                if (f.nest > f.Wealth) f.nest = f.Wealth; // what was set aside has gone on living costs
                long E = Math.Max(0, f.ExpectedIncome - f.outgoings), wealth = f.Wealth - f.nest;
                // spend most of income above needs; a family below its savings target spends less of it (down to half), one above it spends down the excess
                long target = E * 30 * f.PatienceMonths;
                long cover = target <= 0 ? 10000 : Clamp(wealth * 10000 / target, 0, 10000);
                long budget = Math.Max(0, E - f.needSpendEma) * S.SpendSurplusBp / 10000 * (5000 + cover / 2) / 10000;
                if (wealth > target) budget += (wealth - target) * S.WealthAdjustPerMonthBp / 10000 / 30;
                budget = Clamp(budget * f.TasteBp / 10000, 0, Math.Max(0, f.Cash - f.needSpendEma * 3 - f.outgoings * 30));
                if (f.savingForHome) { long aside = budget * H.HomeSavingBp / 10000; budget -= aside; f.nest += aside; }
                f.discretionaryToday = 0;
                if (budget > 0 && f.wantDefs.Count > 0)
                {
                    long perHead = E / Math.Max(1, f.members.Count);
                    long rich = avgIncomePerHead <= 0 ? 10000 : Clamp(perHead * 10000 / avgIncomePerHead, 0, 50000);
                    long wsum = 0; var ws = new long[f.wantDefs.Count];
                    for (int i = 0; i < ws.Length; i++) { var wd = f.wantDefs[i]; ws[i] = Math.Max(0, (long)wd.Weight * (10000 + wd.LuxuryBp * (rich - 10000) / 10000)); wsum += ws[i]; }
                    for (int i = 0; i < ws.Length && wsum > 0; i++)
                    {
                        int g = Good(f.wantDefs[i].Good).Index;
                        f.wantCarry[g] += budget * ws[i] / wsum;
                        long p = KnownPrice(f, g);
                        if (p <= 0) { if (rng.Chance(2000)) Discover(f, g, true); f.wantCarry[g] = Math.Min(f.wantCarry[g], goods[g].BasePrice * 5); continue; }
                        long unit = p + p * t.SalesTaxBp / 10000;
                        long q = f.wantCarry[g] / Math.Max(1, unit);
                        if (t.rationMilli[g] > 0) q = Math.Min(q, (long)f.members.Count * t.rationMilli[g] / 1000); // rationing caps every purchase
                        if (q <= 0) continue;
                        long got = FamilyBuy(f, g, q, Math.Min(f.wantCarry[g], f.Cash), out long sp);
                        f.wantCarry[g] = Math.Min(Math.Max(0, f.wantCarry[g] - sp), unit * 5);
                        f.discretionaryToday += sp;
                        if (got > 0) ConsumeGoods(f.Pantry, g, Math.Min(got, f.Pantry[g]));
                    }
                }
                f.spentToday += needSpent + f.discretionaryToday;
            }
        }

        /// <summary>Adults without a job make some of the staple at home, while the pantry is short of a few days' worth.</summary>
        void HomeProduction(Family f)
        {
            var sub = Definition.Settings.Subsistence; if (sub == null || sub.PerIdleAdultMilli <= 0 || string.IsNullOrEmpty(sub.Good)) return;
            int g = Good(sub.Good).Index; int idle = 0;
            foreach (var p in f.members) if (p.WantsWork && p.Employer == null && p.army == null) idle++;
            if (idle == 0 || f.Pantry[g] >= 3L * f.members.Count) return;
            f.homeCarryMilli += (long)idle * sub.PerIdleAdultMilli * (10000 + f.Town.WeatherBp / 4) / 10000; // a good or bad season moves it by up to a quarter
            long q = f.homeCarryMilli / 1000; if (q <= 0) return;
            f.homeCarryMilli -= q * 1000;
            ProduceGoods(f.Pantry, g, q);
        }

        long Eat(Family f, int g, long milliPerNeed, long needLeft)
        {
            long have = f.Pantry[g]; if (have <= 0 || needLeft <= 0) return needLeft;
            long unitsFor = (needLeft * milliPerNeed + 999) / 1000;
            long use = Math.Min(have, unitsFor);
            ConsumeGoods(f.Pantry, g, use);
            long covered = use * 1000 / milliPerNeed;
            return Math.Max(0, needLeft - covered);
        }

        void ConsumeGoods(Stockpile p, int g, long n) { if (n <= 0) return; GoodsLedger.Consume(p, g, n); if (Lane.Current == null) consumedToday[g] += n; } // a town's own tally is added up when all towns are done
        void ProduceGoods(Stockpile p, int g, long n) { GoodsLedger.Produce(p, g, n); if (Lane.Current == null) producedToday[g] += n; }

        // ---------------------------------------------------------------- life and death

        void AgeOnly(Town t) { foreach (var f in t.families) foreach (var p in f.members) p.AgeDays++; }

        /// <summary>A day older: school, skills, and who dies or gives birth today. The births and deaths themselves follow in <see cref="BirthsAndDeaths"/>.</summary>
        void Ageing(Town t)
        {
            t.dying.Clear(); t.bearing.Clear();
            int adultDays = S.AdultAge * 360, retireDays = S.RetirementAge * 360;
            int birthPpm = (int)((long)S.FertilityX100 * 1000000 / (100L * 27 * 360));
            int famine = S.FamineMortalityPerYearBp * 100 / 360; // ppm per day at 100% hunger
            int epidemic = Day <= t.epidemicUntil ? t.epidemicBp * 100 / 360 : 0;
            foreach (var f in t.families)
            {
                foreach (var p in f.members)
                {
                    p.AgeDays++;
                    if (p.AgeDays == adultDays)
                    {
                        p.WantsWork = rng.Chance(7800); p.ReservationWage = Math.Max(t.MinWage, t.Wage * 9 / 10);
                        if (KnowledgeOn && p.WantsWork && StudiesOn(p, t)) { p.WantsWork = false; p.studyMonths = K.CollegeYears * 12; }
                    }
                    if (p.AgeDays == retireDays) { p.WantsWork = false; if (p.Employer != null) Quit(p); }
                    int ay = p.AgeYears;
                    if (ay >= S.SchoolStartAge && ay < S.SchoolEndAge)
                    {
                        bool attend = true;
                        if (t.SchoolFee > 0) { if (f.Cash >= t.SchoolFee) { Ledger.Transfer(f.Wallet, t.Treasury, t.SchoolFee, "school fee"); t.taxToday += 0; } else attend = false; }
                        if (attend) { p.SchoolDays++; if (p.SchoolDays % 30 == 0) p.SkillBp += SchoolMonth(t); }
                    }
                    else if ((Day + p.Id) % 30 == 0 && ay >= S.AdultAge)
                    {
                        if (p.studyMonths > 0) Study(p, t);
                        else if (p.Employer != null) p.SkillBp += p.SkillBp * S.SkillGrowthPerYearBp / 10000 / 12;
                        else if (KnowledgeOn && p.WantsWork && Retrain(p, t)) { }
                        else if (p.WantsWork && p.UnemployedDays > 30) p.SkillBp = Math.Max(2000, p.SkillBp - p.SkillBp * S.SkillDecayPerYearBp / 10000 / 12);
                    }
                    long ppm = deathPpmPerDay[Math.Min(130, ay)] + (long)famine * p.HungerBp / 10000 * p.HungerBp / 10000 + epidemic * (ay > 60 || ay < 5 ? 3 : 1);
                    if (HousingOn && f.Home == null) ppm += deathPpmPerDay[Math.Min(130, ay)] * (long)(H.HomelessMortalityX100 - 100) / 100;
                    if (rng.ChancePpm(ppm)) { t.dying.Add(p); continue; }
                    if (p.Sex == Sex.Female && ay >= 18 && ay <= 45)
                    {
                        long bp = p.partner != null && p.partner.army == null ? birthPpm : birthPpm / 7; // a partner away at war counts as absent
                        bp = bp * (10000 - p.HungerBp) / 10000;
                        if (rng.ChancePpm(bp)) t.bearing.Add(p);
                    }
                }
            }
        }

        void BirthsAndDeaths(Town t)
        {
            foreach (var p in t.bearing) Birth(p);
            foreach (var p in t.dying) { if (p.HungerBp > 3000) t.hungerDeathsToday++; Die(p); }
            if (Day % 30 == 0) { Separations(t); Pairing(t); LeavingHome(t); }
        }

        void Birth(Person mother)
        {
            var f = mother.Family;
            int parentSkill = mother.partner != null ? (mother.SkillBp + mother.partner.SkillBp) / 2 : mother.SkillBp;
            int eduYears = Math.Max(0, S.SchoolEndAge - S.SchoolStartAge);
            int innate = rng.Trait((10000 + parentSkill) / 2, 2500) - S.EducationSkillPerYearBp * eduYears;
            var c = NewPerson(0, innate);
            Join(f, c);
            f.Town.birthsToday++; f.Town.Births++;
        }

        void Die(Person p)
        {
            var f = p.Family; var t = f.Town;
            p.Alive = false;
            if (p.army != null) { p.army.soldiers.Remove(p); p.army = null; }
            if (p.Employer != null) Quit(p);
            if (p.partner != null) { p.partner.partner = null; p.partner = null; }
            f.members.Remove(p);
            t.deathsToday++; t.Deaths++;
            if (f.members.Count == 0) Dissolve(f, f.Kin != null && f.Kin.members.Count > 0 ? f.Kin : null);
        }

        /// <summary>Ends a family: its cash, deposit, goods and businesses pass to the heir, or to the town if there is none.</summary>
        void Dissolve(Family f, Family heir)
        {
            var t = f.Town;
            if (heir == f) heir = null;
            if (HousingOn) EstateHomes(f, heir);
            if (f.Cash > 0) { if (heir != null) Ledger.Transfer(f.Wallet, heir.Wallet, f.Cash, "inheritance"); else { long c = f.Cash; Ledger.Transfer(f.Wallet, t.Treasury, c, "estate"); } }
            if (f.Deposit > 0 && f.bank != null)
            {
                if (heir != null && heir.bank == f.bank) { heir.Deposit += f.Deposit; f.bank.List(heir); }
                else
                {
                    long pay = Math.Min(f.Deposit, f.bank.Cash.Balance);
                    if (pay > 0) Ledger.Transfer(f.bank.Cash, heir != null ? heir.Wallet : t.Treasury, pay, heir != null ? "inheritance" : "estate");
                }
                f.Deposit = 0;
            }
            if (f.listedAt != null) { f.listedAt.depositors.Remove(f); f.listedAt = null; }
            if (f.Bonds > 0 && f.bondNation != null)
            {
                if (heir != null && (heir.Bonds == 0 || heir.bondNation == f.bondNation)) { heir.Bonds += f.Bonds; heir.bondNation = f.bondNation; if (!f.bondNation.bondHolders.Contains(heir)) f.bondNation.bondHolders.Add(heir); }
                else f.bondNation.BondsOutstanding -= f.Bonds; // no heir: the claim lapses
                f.bondNation.bondHolders.Remove(f); f.Bonds = 0;
            }
            for (int g = 0; g < goods.Count; g++)
            {
                long u = f.Pantry[g]; if (u <= 0) continue;
                if (heir != null) GoodsLedger.Move(f.Pantry, heir.Pantry, g, u); else ConsumeGoods(f.Pantry, g, u);
            }
            foreach (var tt in towns) foreach (var firm in tt.firms) if (firm.Owner == f || firm.partners.Count > 0) firm.Owner = PassOn(f, heir, firm.Owner, firm.partners);
            foreach (var b in banks) if (b.Owner == f || b.partners.Count > 0) b.Owner = PassOn(f, heir, b.Owner, b.partners);
            foreach (var tr in traders) if (tr.Owner == f || tr.partners.Count > 0) { tr.Owner = PassOn(f, heir, tr.Owner, tr.partners); if (tr.stall != null && PartnersOn) tr.stall.Owner = tr.Owner; }
            foreach (var p in f.members.ToArray()) { if (heir != null) { f.members.Remove(p); Join(heir, p); } }
            t.families.Remove(f);
            Ledger.Close(f.Wallet); f.Pantry.Closed = true;
        }

        void MoveMember(Person p, Family to)
        {
            var from = p.Family; from.members.Remove(p); Join(to, p);
            if (from.members.Count == 0) Dissolve(from, to);
        }

        void Pairing(Town t)
        {
            var singles = new List<Person>();
            foreach (var f in t.families) foreach (var p in f.members) if (p.partner == null && p.army == null && p.AgeYears >= S.AdultAge && p.AgeYears <= 60) singles.Add(p);
            var men = singles.Where(p => p.Sex == Sex.Male).ToList();
            if (men.Count == 0) return;
            foreach (var w in singles)
            {
                if (w.Sex != Sex.Female || w.partner != null || !rng.Chance(S.PairingPerYearBp / 12)) continue;
                for (int tries = 0; tries < 5; tries++)
                {
                    var m = men[rng.Range(0, men.Count - 1)];
                    if (m.partner != null || !m.Alive || Math.Abs(m.AgeYears - w.AgeYears) > 8 || m.Family == w.Family) continue;
                    Pair(w, m); break;
                }
            }
        }

        static int Adults(Family f, int adultAge) { int n = 0; foreach (var p in f.members) if (p.AgeYears >= adultAge) n++; return n; }

        void Pair(Person a, Person b)
        {
            a.partner = b; b.partner = a;
            var fa = a.Family; var fb = b.Family;
            int na = Adults(fa, S.AdultAge), nb = Adults(fb, S.AdultAge);
            if (na == 1) { foreach (var p in fa.members.ToArray()) MoveMember(p, fb); }
            else if (nb == 1) { foreach (var p in fb.members.ToArray()) MoveMember(p, fa); }
            else if (HousingOn && FindHome(fa.Town, (DailyOf(a) + DailyOf(b)) * 30, (fa.Cash + fb.Cash) / 4, 4000) == null) MoveMember(a, fb); // nowhere they can afford: they move in with one set of relatives
            else
            {
                // both live with other adults: they set up home together, each bringing a share of their family's cash
                var nf = NewFamily(fa.Town, fa.Origin, null, fa);
                nf.Kin = fa;
                long ca = fa.Cash / Math.Max(1, fa.members.Count), cb = fb.Cash / Math.Max(1, fb.members.Count);
                if (ca > 0) Ledger.Transfer(fa.Wallet, nf.Wallet, ca, "household");
                if (cb > 0) Ledger.Transfer(fb.Wallet, nf.Wallet, cb, "household");
                MoveMember(a, nf); MoveMember(b, nf);
                nf.ExpectedIncome = (fa.ExpectedIncome + fb.ExpectedIncome) / 3;
                if (HousingOn) MoveIn(nf, 5000);
                for (int g = 0; g < goods.Count; g++) FillKnown(nf, g);
            }
        }

        /// <summary>Couples who part: one of them sets up a home of their own with half the family's cash; the children stay where they are.</summary>
        void Separations(Town t)
        {
            if (S.SeparationPerYearBp <= 0) return;
            foreach (var f in t.families.ToArray())
                foreach (var p in f.members.ToArray())
                {
                    var o = p.partner; if (o == null || o.Id < p.Id || o.Family != f || p.army != null || o.army != null || !rng.ChancePpm(S.SeparationPerYearBp * 100L / 12)) continue;
                    var goes = p.Employer == null && o.Employer != null ? o : p.Employer != null && o.Employer == null ? p : rng.Range(0, 1) == 0 ? p : o; // whoever can pay for a place of their own
                    if (HousingOn && FindHome(t, DailyOf(goes) * 30, f.Cash / 2, 5000) == null) continue; // they cannot afford to live apart
                    p.partner = null; o.partner = null;
                    var nf = NewFamily(t, f.Origin, null, f); nf.Kin = f;
                    if (f.Cash / 2 > 0) Ledger.Transfer(f.Wallet, nf.Wallet, f.Cash / 2, "household");
                    MoveMember(goes, nf); nf.ExpectedIncome = DailyOf(goes);
                    if (HousingOn) MoveIn(nf, 5000);
                    for (int g = 0; g < goods.Count; g++) FillKnown(nf, g);
                }
        }

        long DailyOf(Person p) => p.Employer == null ? 0 : DailyPay(p.Employer, p) * (10000 - p.Family.Town.IncomeTaxBp) / 10000;

        void LeavingHome(Town t)
        {
            foreach (var f in t.families.ToArray())
            {
                if (f.members.Count < 2) continue;
                int oldest = 0; foreach (var p in f.members) oldest = Math.Max(oldest, p.AgeYears);
                foreach (var p in f.members.ToArray())
                {
                    if (p.partner != null || p.Employer == null || p.AgeYears < S.AdultAge || oldest - p.AgeYears < 16) continue;
                    if (!rng.Chance(S.LeaveHomePerYearBp / 12)) continue;
                    if (HousingOn && FindHome(t, DailyOf(p) * 30, f.Cash / (f.members.Count + 1), 4000) == null) continue; // no place they can afford yet: they stay with their parents
                    var nf = NewFamily(t, f.Origin, null, f);
                    nf.Kin = f;
                    long share = f.Cash / (f.members.Count + 1);
                    if (share > 0) Ledger.Transfer(f.Wallet, nf.Wallet, share, "household");
                    MoveMember(p, nf);
                    nf.ExpectedIncome = DailyPay(p.Employer, p) * (10000 - t.IncomeTaxBp) / 10000;
                    if (HousingOn) MoveIn(nf, 5000);
                    for (int g = 0; g < goods.Count; g++) FillKnown(nf, g);
                }
            }
        }

        // ---------------------------------------------------------------- migration

        void Migration()
        {
            foreach (var t in towns.ToArray())
            {
                foreach (var f in t.families.ToArray())
                {
                    if (f.members.Count == 0 || Day - f.movedOnDay < 180) continue;
                    // a few percent of families think about moving in a year; most stay put unless the gain is large
                    if (!rng.Chance(Math.Min(10000, f.MobilityBp / 50))) continue;
                    int workers = 0; foreach (var p in f.members) if (p.WantsWork) workers++;
                    if (workers == 0) continue;
                    long here = ExpectedWorkerIncome(t);
                    Town best = null; long bestGain = 0;
                    foreach (var r in routes)
                    {
                        var o = r.Other(t); if (o == null || r.Closed(Day) || !BordersAllow(t, o)) continue;
                        if (CurrenciesOn && !FreeToCross(f, o)) continue;
                        if (HousingOn && o.toLet.Count <= o.seekers) continue; // nowhere to live there
                        long gainPerDay = (ExpectedWorkerIncome(o) - here) * workers;
                        long cost = (long)r.DistanceKm * S.MovingCostPerKm * f.members.Count + here * 30 * workers;
                        long yearGain = gainPerDay * 360 * (10000 - f.RiskAversionBp / 2) / 10000;
                        if (yearGain > cost && gainPerDay * 5 > here * workers && yearGain - cost > bestGain) { bestGain = yearGain - cost; best = o; }
                    }
                    if (best != null) MoveFamily(f, best);
                }
            }
        }

        bool BordersAllow(Town a, Town b) => a.Nation == b.Nation || ((a.Nation?.OpenBorders ?? true) && (b.Nation?.OpenBorders ?? true));

        // real income a worker can expect: after tax, weighted by the chance of a job, in local prices, and less where people go hungry
        long ExpectedWorkerIncome(Town t)
        {
            long nominal = DailyWage(t.Wage) * (10000 - t.IncomeTaxBp) / 10000 * (10000 - t.UnemploymentBp) / 10000 + t.UnemploymentBenefit * t.UnemploymentBp / 10000;
            long hungry = t.needToday > 0 ? Clamp(t.unmetNeedToday * 10000 / t.needToday, 0, 10000) : 0;
            return nominal * 10000 / Math.Max(1000, (long)t.Cpi) * (10000 - hungry) / 10000;
        }

        void MoveFamily(Family f, Town dest)
        {
            var from = f.Town;
            foreach (var p in f.members) { if (p.Employer != null) Quit(p); p.ReservationWage = Math.Max(dest.MinWage, dest.Wage * 9 / 10); }
            if (CurrenciesOn) CrossCurrency(f, dest);
            from.families.Remove(f); dest.families.Add(f); f.Town = dest; f.movedOnDay = Day;
            from.MigratedOut += f.members.Count; dest.MigratedIn += f.members.Count;
            if (f.bank == null) f.bank = BankOf(dest);
            for (int g = 0; g < goods.Count; g++) { Array.Clear(f.Known[g], 0, f.Known[g].Length); FillKnown(f, g); }
            if (HousingOn) Resettle(f);
        }

        // ---------------------------------------------------------------- statistics

        void StartDay(Town t)
        {
            t.spendEma = Ema(t.spendEma, t.publicPayToday + t.benefitsToday, 300); t.taxEma = Ema(t.taxEma, t.taxToday, 300); t.benefitsEma = Ema(t.benefitsEma, t.benefitsToday, 300);
            t.needMonth += t.needToday; t.unmetMonth += t.unmetNeedToday;
            t.taxToday = 0; t.publicPayToday = 0; t.benefitsToday = 0; t.birthsToday = 0; t.deathsToday = 0; t.hungerDeathsToday = 0; t.needToday = 0; t.unmetNeedToday = 0;
            Array.Clear(t.unmetToday, 0, t.unmetToday.Length); Array.Clear(t.salesUnits, 0, t.salesUnits.Length); Array.Clear(t.salesValue, 0, t.salesValue.Length);
            foreach (var f in t.firms) StartFirmDay(f);
            StartFirmDay(t.Public);
            foreach (var f in t.families) { f.incomeToday = 0; f.spentToday = 0; }
        }

        static void StartFirmDay(Firm f)
        {
            Array.Clear(f.soldToday, 0, f.soldToday.Length); Array.Clear(f.missedToday, 0, f.missedToday.Length);
            f.RevenueToday = 0; f.CostToday = 0; f.BatchesToday = 0; f.OutputToday = 0; f.MinutesToday = 0; f.wageBillToday = 0;
        }

        void RefreshStats(Town t)
        {
            int pop = 0, wf = 0, emp = 0;
            foreach (var f in t.families) foreach (var p in f.members)
                {
                    pop++;
                    if (p.army != null) continue; // soldiers are not in the civilian workforce
                    if (p.WantsWork && p.AgeYears >= S.AdultAge && p.AgeYears < S.RetirementAge) { wf++; if (p.Employer != null) emp++; }
                    else if (p.Employer != null) emp++;
                }
            t.Population = pop; t.Workforce = wf; t.Employed = Math.Min(emp, wf);
            long wsum = 0, wn = 0; int vac = 0;
            foreach (var f in t.firms)
            {
                vac += f.Vacancies; if (f.OwnAccount) continue; // lives on the profit, so its "wage" says nothing about pay
                wsum += f.WageOffer * Math.Max(1, f.workers.Count); wn += Math.Max(1, f.workers.Count);
            }
            vac += t.Public.Vacancies;
            if (wn > 0) t.Wage = wsum / wn;
            t.OpenVacancies = vac;
            long cpiNum = 0, cpiDen = 0;
            for (int g = 0; g < goods.Count; g++)
            {
                bool bidOnly = false;
                if (t.salesUnits[g] > 0) t.avgPrice[g] = t.avgPrice[g] <= 0 ? t.salesValue[g] / t.salesUnits[g] : Ema(t.avgPrice[g], t.salesValue[g] / t.salesUnits[g], 3000);
                else
                {
                    // goods on offer but nothing sold: the going price is the cheapest offer, not the average asking price
                    long cheapest = long.MaxValue; int n = 0; foreach (var f in t.sellers[g]) if (f.Open) { if (f.Stock[g] > 0) { cheapest = Math.Min(cheapest, f.Price[g]); n++; } }
                    if (n > 0) t.avgPrice[g] = t.avgPrice[g] <= 0 ? cheapest : Ema(t.avgPrice[g], cheapest, 1000);
                    // no one sells it here at all and people go without: what they would offer climbs, which is the signal traders and new firms act on.
                    // A bid is limited by what people can pay: no more than a day's pay for one unit.
                    else // shelves are empty everywhere (an open shop with nothing to sell is not a seller)
                    {
                        bidOnly = true;
                        long b = t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice;
                        if (t.unmetToday[g] > 0 && b < DailyWage(t.Wage)) t.avgPrice[g] = b + Math.Max(1, b * S.PriceStepBp / 10000);
                    }
                }
                if (!bidOnly || t.paidPrice[g] <= 0) t.paidPrice[g] = t.avgPrice[g];
                t.unmetEmaMilli[g] = Ema(t.unmetEmaMilli[g], t.unmetToday[g] * 1000, 700);
                t.salesEmaMilli[g] = Ema(t.salesEmaMilli[g], t.salesUnits[g] * 1000, 700);
                long price = t.paidPrice[g] > 0 ? t.paidPrice[g] : goods[g].BasePrice; // the CPI counts prices people paid, not the scarcity bid
                cpiNum += t.basketMilli[g] * price / Math.Max(1, goods[g].BasePrice); cpiDen += t.basketMilli[g];
            }
            // rent counts in the cost of living by its share of spending, like any other price
            if (HousingOn && cpiDen > 0) { long w = cpiDen * H.RentShareBp / Math.Max(1, 10000 - H.RentShareBp); cpiNum += w * t.rentIndex / 10000; cpiDen += w; }
            if (cpiDen > 0) t.Cpi = cpiNum * 10000 / cpiDen;
            foreach (var f in t.families) f.ExpectedIncome = Ema(f.ExpectedIncome, f.incomeToday, f.AdaptationBp);
        }

        void BasketWeights(Town t)
        {
            long needsValue = 0;
            foreach (var nd in t.needDefs ?? new List<NeedDefinition>()) { var g = Good(nd.Good); long v = (long)nd.PerHeadMilli * g.BasePrice / 1000; t.basketMilli[g.Index] += v; needsValue += v; }
            var wd = t.wantDefs ?? new List<WantDefinition>(); long wsum = wd.Sum(w => (long)Math.Max(0, w.Weight));
            foreach (var w in wd) if (wsum > 0) t.basketMilli[Good(w.Good).Index] += Math.Max(1, needsValue) * Math.Max(0, w.Weight) / wsum;
        }

        void MonthlyStats(Town t)
        {
            int m = (Day / 30) % 12;
            long yearAgo = t.cpiByMonth[m];
            t.InflationBp = yearAgo <= 0 ? 0 : (int)((t.Cpi - yearAgo) * 10000 / yearAgo);
            t.cpiByMonth[m] = t.Cpi;
            RememberMonth(t);
            AssignClasses(t);
        }

        /// <summary>Labels families by wealth per head using the town's strata as class names and population shares (poorest first).</summary>
        void AssignClasses(Town t)
        {
            if (t.strata.Count == 0) return;
            var order = t.strata.OrderBy(h => h.Population <= 0 ? 0 : h.Cash / h.Population).ToList();
            long total = order.Sum(h => (long)Math.Max(0, h.Population));
            var fams = t.families.Where(f => f.members.Count > 0).OrderBy(f => f.Wealth / f.members.Count).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
            int people = fams.Sum(f => f.members.Count);
            long seen = 0; int k = 0; long bound = total <= 0 ? 0 : (long)order[0].Population * people / total;
            foreach (var f in fams)
            {
                while (k < order.Count - 1 && seen >= bound) { k++; bound += total <= 0 ? 0 : (long)order[k].Population * people / total; }
                f.Class = order[k].Id; f.lastClassRank = k;
                seen += f.members.Count;
            }
        }
    }
}
