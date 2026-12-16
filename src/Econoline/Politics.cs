using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>What a family can be worried about, in the order the engine uses.</summary>
    public enum Issue { Jobs, Prices, Food, Housing, Taxes, Peace }

    /// <summary>A political party: how much it cares about each issue decides what it does in office and who votes for it.</summary>
    public sealed class Party
    {
        internal Party(PartyDefinition d, int index)
        {
            Id = d.Id; Name = d.Name ?? d.Id; Index = index; Protection = d.Protection;
            weight = new[] { d.Jobs, d.Prices, d.Food, d.Housing, d.Taxes, d.Peace };
        }
        public string Id { get; }
        public string Name { get; }
        internal readonly int Index;
        internal readonly int[] weight;
        public int WeightOf(Issue i) => weight[(int)i];
        /// <summary>How readily it shuts out foreign goods (0..10).</summary>
        public int Protection { get; }
        /// <summary>Would rather tax and spend than cut (its care for the poor against its care for taxpayers).</summary>
        internal bool Spends => weight[(int)Issue.Food] >= weight[(int)Issue.Taxes];
        public override string ToString() => Name;
    }

    /// <summary>The result of one election.</summary>
    public sealed class Election
    {
        public int Day { get; internal set; }
        public Nation Nation { get; internal set; }
        public Party Winner { get; internal set; }
        /// <summary>The party in office before.</summary>
        public Party Before { get; internal set; }
        /// <summary>Called early because the government had lost the country's support.</summary>
        public bool Early { get; internal set; }
        /// <summary>Votes for each party, in the order of <see cref="World.Parties"/>.</summary>
        public int[] Votes { get; internal set; }
        public int VotesCast => Votes.Sum();
    }

    // Politics: families judge the government by what has happened to them, vote, and strike when they have had enough; governments react
    // to what their voters worry about, within what their party stands for and the public purse allows.
    public sealed partial class World
    {
        PoliticsSettingsDefinition P => S.Politics;
        /// <summary>Whether the politics module is on (<c>settings.politics</c>).</summary>
        public bool PoliticsOn => S.Politics != null && S.Politics.Enabled && nations.Count > 0;
        readonly List<Party> parties = new List<Party>();
        public IReadOnlyList<Party> Parties => parties;
        readonly List<Election> elections = new List<Election>();
        /// <summary>Every election held so far.</summary>
        public IReadOnlyList<Election> Elections => elections;
        /// <summary>Set while a government decides for itself: the reason, for the news.</summary>
        string deciding;
        /// <summary>No news: the same decision, carried out in the nation's other towns.</summary>
        bool quiet;

        static readonly string[] Worry = { "jobs", "prices", "feeding the family", "housing", "taxes", "the war" };

        void InitPolitics()
        {
            if (!PoliticsOn) return;
            var ps = P.Parties != null && P.Parties.Count > 0 ? P.Parties : PoliticsSettingsDefinition.UsualParties();
            for (int i = 0; i < ps.Count; i++) parties.Add(new Party(ps[i], i));
            foreach (var t in towns) if (t.Nation != null) foreach (var f in t.families) NewVoter(f);
            foreach (var n in nations)
            {
                n.nextElection = Math.Max(1, P.FirstElectionDay); n.ApprovalBp = P.OpeningApprovalBp;
                // without a party named in the file, the one the country would elect today is in office
                int elected = Best(Poll(n, false)); n.Government = parties.Find(x => x.Id == n.def.Party) ?? parties[elected];
                foreach (var t in n.towns) t.approvalBp = P.OpeningApprovalBp;
            }
        }

        void NewVoter(Family f)
        {
            f.approvalBp = f.Town.approvalBp > 0 ? f.Town.approvalBp : P.OpeningApprovalBp;
            f.realIncome = Math.Max(1, f.ExpectedIncome * 10000 / Math.Max(1, f.Town.Cpi));
            f.leaning = f.Town.Nation?.Government?.Index ?? -1;
        }

        static int Best(int[] votes) { int b = 0; for (int i = 1; i < votes.Length; i++) if (votes[i] > votes[b]) b = i; return b; }

        /// <summary>Once a month: families take stock, governments act, and elections and strikes happen when they are due.</summary>
        void PoliticsMonth()
        {
            EachTown(TakeStock);
            foreach (var n in nations)
            {
                if (n.towns.Count == 0) continue;
                Count(n);
                n.lowMonths = n.ApprovalBp < P.FallApprovalBp ? n.lowMonths + 1 : 0;
                bool early = P.FallMonths > 0 && n.lowMonths >= P.FallMonths && Day - n.termStart >= 360;
                if (Day >= n.nextElection || early) HoldElection(n, early);
                foreach (var t in n.towns)
                    if (t.approvalBp < P.StrikeApprovalBp && Day > t.strikeUntil + 60 && t.OccupiedBy == null && rng.Chance(P.StrikeChanceBp)) Strike(n, t);
                if (P.Reacts && !n.PlayerRun) Govern(n);
            }
        }

        /// <summary>Each family compares its life with what it was used to (lanes: touches only its own town).</summary>
        void TakeStock(Town t)
        {
            Array.Clear(t.worried, 0, t.worried.Length); t.voters = 0;
            var n = t.Nation; if (n == null) { t.approvalBp = 0; return; }
            bool atWar = AtWar(n); int warDays = 0;
            if (atWar) foreach (var w in wars) if (w.Active && w.Involves(n)) warDays = Math.Max(warDays, Day - w.StartDay);
            long sum = 0; var worry = new int[6];
            foreach (var f in t.families)
            {
                if (f.members.Count == 0) continue;
                if (f.approvalBp < 0) NewVoter(f);
                int adults = 0; foreach (var p in f.members) if (p.AgeYears >= P.VotingAge) adults++;
                if (adults == 0) continue;
                int lost = Worries(f, t, atWar, warDays, worry), top = 0, grievance = lost;
                for (int i = 0; i < 6; i++) { grievance += worry[i]; if (worry[i] > worry[top]) top = i; }
                if (worry[top] >= 8) t.worried[top] += adults; // below that nothing really troubles them
                t.voters += adults;
                // people forgive their own party more, and rally round the flag for the first months of a war
                long target = P.ContentApprovalBp - grievance * 60L + (f.leaning == n.Government.Index ? 1000 : -700) + (atWar && warDays < 120 ? 800 : 0);
                f.approvalBp += (int)((Clamp(target, 0, 10000) - f.approvalBp) * P.MemoryBp / 10000); // opinion is a share: between none and all
                sum += (long)f.approvalBp * adults;
                long real = Math.Max(1, f.ExpectedIncome * 10000 / Math.Max(1, t.Cpi));
                f.realIncome = Math.Max(1, f.realIncome + (real - f.realIncome) / 12); // what a family is used to follows what it gets, over a year or so
            }
            if (t.voters > 0) t.approvalBp = (int)(sum / t.voters);
        }

        /// <summary>
        /// How much each issue weighs on a family (0 to about 60 each). Returns what a change in its real income adds: people mind a loss
        /// about twice as much as they enjoy a gain of the same size.
        /// </summary>
        int Worries(Family f, Town t, bool atWar, int warDays, int[] w)
        {
            int jobless = 0, hunger = 0; bool soldier = false;
            foreach (var p in f.members) { if (p.WantsWork && p.Employer == null && !p.Soldier) jobless++; hunger += p.HungerBp; soldier |= p.Soldier; }
            w[0] = Math.Min(60, jobless * 40) + Math.Max(0, Math.Min(20, (t.UnemploymentBp - 600) / 60));
            w[1] = Math.Max(0, Math.Min(60, (t.InflationBp - 250) * 3 / 100));
            w[2] = Math.Min(60, hunger / f.members.Count * 2 / 100);
            w[3] = !HousingOn ? 0 : f.Home == null ? 60 : Math.Max(0, Math.Min(40, (int)(f.outgoings * 100 / Math.Max(1, f.ExpectedIncome)) - 30)) + (Day - f.evictedDay < 360 ? 20 : 0);
            w[4] = Math.Max(0, (t.IncomeTaxBp + t.SalesTaxBp * 6 / 10 + (f.owned.Count > 0 ? t.propertyTaxBp * 5 : 0) - 2800) / 60);
            w[5] = t.Besieged || t.BattleToday ? 60 : atWar ? Math.Min(35, warDays / 30 * 2) + (soldier ? 15 : 0) : 0;
            long real = f.ExpectedIncome * 10000 / Math.Max(1, t.Cpi), change = (real - f.realIncome) * 100 / Math.Max(1, f.realIncome);
            return change < 0 ? (int)Math.Min(40, -change * 2) : -(int)Math.Min(15, change);
        }

        /// <summary>Adds the towns up for the nation.</summary>
        static void Count(Nation n)
        {
            long a = 0; n.voters = 0; Array.Clear(n.worried, 0, 6);
            foreach (var t in n.towns) { a += (long)t.approvalBp * t.voters; n.voters += t.voters; for (int i = 0; i < 6; i++) n.worried[i] += t.worried[i]; }
            if (n.voters > 0) n.ApprovalBp = (int)(a / n.voters);
        }

        // ---------------------------------------------------------------- elections and strikes

        /// <summary>Votes for each party if people voted today. A family weighs what it worries about, its position, its habit and how the government has done.</summary>
        int[] Poll(Nation n, bool real)
        {
            var votes = new int[parties.Count]; var worry = new int[6]; bool atWar = AtWar(n);
            foreach (var t in n.towns)
            {
                var order = t.families.Where(f => f.members.Count > 0).OrderBy(f => f.ExpectedIncome / f.members.Count).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
                for (int k = 0; k < order.Count; k++)
                {
                    var f = order[k]; Worries(f, t, atWar, 60, worry);
                    int rank = order.Count < 2 ? 0 : k * 200 / (order.Count - 1) - 100, best = 0; long top = long.MinValue; // -100 the poorest, 100 the richest
                    for (int i = 0; i < parties.Count; i++)
                    {
                        var p = parties[i]; long u = 0; int all = 0;
                        for (int x = 0; x < 6; x++) { u += worry[x] * 10 * p.weight[x]; all += p.weight[x]; }
                        u = u / Math.Max(1, all) * 6; // a party that cares about everything equally stands out on nothing
                        u += rank * (p.weight[(int)Issue.Taxes] - p.weight[(int)Issue.Food]) / 2;
                        if (f.leaning == i) u += 150;
                        if (n.Government == p) u += (f.approvalBp - 5500) / 5; // voters punish more than they reward
                        u += rng.Range(-300, 300);
                        if (u > top) { top = u; best = i; }
                    }
                    if (f.leaning < 0) f.leaning = best;
                    int cast = 0; foreach (var m in f.members) if (m.AgeYears >= P.VotingAge && rng.Chance(P.TurnoutBp)) cast++;
                    votes[best] += cast;
                    if (real && cast > 0 && best != f.leaning && rng.Chance(5000)) f.leaning = best; // habits change slowly
                }
            }
            return votes;
        }

        void HoldElection(Nation n, bool early)
        {
            var votes = Poll(n, true); var before = n.Government; int cast = Math.Max(1, votes.Sum());
            var won = parties[Best(votes)]; if (votes[won.Index] == votes[before.Index]) won = before;
            if (won != before) n.tried.Clear(); // the next government has to find out for itself
            n.Government = won; n.termStart = Day; n.nextElection = Day + P.TermDays; n.lowMonths = 0;
            elections.Add(new Election { Day = Day, Nation = n, Winner = won, Before = before, Early = early, Votes = votes });
            int top = TopWorry(n.worried);
            string what = n.worried[top] * 10 < n.voters ? "people had little to complain about" : Near((long)n.worried[top] * 10000 / Math.Max(1, n.voters)) + " of voters worried most about " + Worry[top];
            Say(n, null, "election", won + (won == before ? " stays in office in " : " wins the election in ") + n.Name + (early ? ", held early," : "") + " with " + Near((long)votes[won.Index] * 10000 / cast) + " of the vote" + (won == before ? "." : ", ousting " + before + "."),
                what + "; " + Near(n.ApprovalBp) + " approved of the government");
            if (won != before) foreach (var t in n.towns) foreach (var f in t.families) if (f.approvalBp >= 0) f.approvalBp = (f.approvalBp + P.OpeningApprovalBp) / 2; // a new government gets a hearing
        }

        static int TopWorry(int[] w) { int top = 0; for (int i = 1; i < w.Length; i++) if (w[i] > w[top]) top = i; return top; }

        void Strike(Nation n, Town t)
        {
            int days = rng.Range(3, 12), share = rng.Range(1500, 5000);
            t.strikeUntil = Day + days; t.strikeBp = share; t.strikes++;
            shocks.Add(new YieldShock { Town = t, Bp = 10000 - share, UntilDay = Day + days });
            Remember(days, "the strike in " + t.Name + " (day " + Day + ")", t, null, "supply");
            Say(n, t, "strike", "Workers in " + t.Name + " walk out: " + Near(share) + " of them are on strike for " + days + " days.", "only " + Near(t.approvalBp) + " there approve of the government, and most are worried about " + Worry[TopWorry(t.worried)]);
        }

        /// <summary>What share of the day private workers in town are paid for: strikers are not.</summary>
        long PaidShareBp(Town t) => Day <= t.strikeUntil ? 10000 - t.strikeBp : 10000;

        // ---------------------------------------------------------------- what governments do

        /// <summary>One decision a month at most: the purse first, then whatever worries voters most, weighed by what the party stands for.</summary>
        void Govern(Nation n)
        {
            // the budget is drawn up on what the services promised cost, not on what is paid out while posts stand empty for want of money
            var g = n.Government; long purse = 0, spend = 1, income = 0; foreach (var t in n.towns) { purse += t.Treasury.Balance; spend += Promised(t); income += t.taxEma; }
            if (n.capped >= 0 && LiftCap(n)) return;
            if (Answer(n)) return;
            // months of spending that would be left a year from now if nothing changed: a full purse is no reason to give money away when it is draining
            long months = (purse - n.PublicDebt + Math.Min(0, income - spend) * 360) / (spend * 30);
            // states borrow through lean times; they tighten when the debt has grown too large for the party's taste, or the money has run out
            long jobless = 0, force = 0; foreach (var t in n.towns) { jobless += (long)t.UnemploymentBp * t.Population; force += t.Population; }
            bool slump = jobless > (long)S.BorrowAboveUnemploymentBp * force;
            long owed = n.PublicDebt / (spend * 30); bool broke = purse * 3 < spend * 30, draining = income * 10 < spend * 9 && purse < spend * 90 && !slump; // a deficit in a slump is what the borrowing is for
            if (Day >= 180 && (owed >= (g.Spends ? 24 : 12) || broke || draining) && Balance(n, g, owed >= 12 ? "the state owes " + owed + " months of spending" : broke ? "the towns have hardly any money left" : "taxes cover only " + Near(income * 10000 / spend) + " of what the towns spend")) return;

            // an unpopular government, or one that faces the voters soon, listens to worries that are not its own
            int listens = 1 + (n.nextElection - Day < 360 ? 2 : 0) + (n.ApprovalBp < 3500 ? 2 : 0);
            var order = new List<(int score, int issue)>();
            for (int i = 0; i < 6; i++) { int share = n.voters == 0 ? 0 : n.worried[i] * 100 / n.voters; if (share >= 8) order.Add((share * (g.weight[i] + listens), i)); }
            foreach (var x in order.OrderByDescending(x => x.score).ThenBy(x => x.issue))
            {
                tackling = x.issue * 1000 + n.worried[x.issue] * 100 / n.voters;
                bool done = Tackle(n, g, (Issue)x.issue, months, Near((long)n.worried[x.issue] * 10000 / n.voters) + " of voters worry most about " + Worry[x.issue]); tackling = -1;
                if (done) return;
            }

            // price controls go once prices are calm again
            if (n.capped >= 0 && n.InflationNow() < 300)
            {
                int g0 = n.capped; n.capped = -1;
                if (Order(n, new EventDefinition { Type = "priceCap", Nation = n.Id, Good = goods[g0].Id, Amount = 0 }, "prices have calmed down")) return;
                n.capped = g0;
            }

            // money to spare: back to taxpayers or into services, as the party prefers
            if (Day >= 360 && months >= 8)
            {
                string why = "the towns hold " + months + " months of spending";
                if (!g.Spends) CutTax(n, 100, why);
                else if (!Adjust(n, "pension", t => t.Pension, 10, why)) Adjust(n, "publicService", t => t.PublicMinutesPerHead, 10, why);
            }
        }

        /// <summary>What a town's services and payments cost a day with every post filled, after the tax its own staff pay back.</summary>
        long Promised(Town t) => (long)t.PublicMinutesPerHead * t.Population / Math.Max(1, S.WorkMinutesPerDay) * DailyWage(Math.Max(1, t.Public.WageOffer)) * (10000 - t.IncomeTaxBp) / 10000 + t.benefitsEma;

        bool Tackle(Nation n, Party g, Issue issue, long months, string why)
        {
            // it spends from its purse, or borrows if its debt is small and the bank has money to lend
            long month = 1, income = 0; foreach (var t in n.towns) { month += Promised(t) * 30; income += t.taxEma * 30; }
            // (governments commonly borrow up to about a tenth of what they spend, a deficit of some 3% of output)
            bool canSpend = months >= 2 || n.Bank != null && income * 10 >= month * 9 && n.PublicDebt < month * 6 && n.Bank.Cash.Balance - n.Bank.Deposits * S.BankReserveRatioBp / 10000 > month; var first = n.towns[0];
            switch (issue)
            {
                case Issue.Jobs:
                    if (g.Protection >= 6 && nations.Count > 1 && n.TariffBp < 4000 && Order(n, new EventDefinition { Type = "tariff", Nation = n.Id, Bp = n.TariffBp + 500 }, why)) return true;
                    if (!canSpend) return false;
                    return g.Spends ? Adjust(n, "publicService", t => t.PublicMinutesPerHead, 15, why) || Adjust(n, "benefit", t => t.UnemploymentBenefit, 10, why) : CutTax(n, 200, why);
                case Issue.Prices:
                    if (n.TariffBp > 0 && g.Protection < 6 && Order(n, new EventDefinition { Type = "tariff", Nation = n.Id, Bp = n.TariffBp < 200 ? 0 : n.TariffBp / 2 }, why)) return true;
                    if (n.Bank != null && !S.AutomaticRate && Order(n, new EventDefinition { Type = "interestRate", Nation = n.Id, Bp = n.Bank.PolicyRateBp + 100 }, why)) return true;
                    if (canSpend && first.SalesTaxBp > 0 && Order(n, new EventDefinition { Type = "tax", Nation = n.Id, SalesTaxBp = Math.Max(0, first.SalesTaxBp - 200) }, why)) return true;
                    if (g.Spends && n.InflationNow() > 300 && Adjust(n, "minWage", t => t.MinWage, (int)(n.InflationNow() / 100), why)) return true;
                    return n.InflationNow() >= 1000 && (g.Spends || n.ApprovalBp < 3000) && CapPrices(n, why);
                case Issue.Food:
                    if (!n.OpenBorders && !AtWar(n) && Order(n, new EventDefinition { Type = "borders", Nation = n.Id, Amount = 1 }, why)) return true;
                    if (n.TariffBp > 0 && Order(n, new EventDefinition { Type = "tariff", Nation = n.Id, Bp = n.TariffBp < 200 ? 0 : n.TariffBp / 2 }, why)) return true;
                    return canSpend && Adjust(n, "familySupport", t => t.FamilySupport, 15, why);
                case Issue.Housing:
                    if (g.weight[(int)Issue.Housing] >= 6 && first.rentCapBp < 0 && Order(n, new EventDefinition { Type = "rentCap", Nation = n.Id, Amount = 300 }, why)) return true;
                    if (g.weight[(int)Issue.Housing] < 4 && first.rentCapBp >= 0 && Order(n, new EventDefinition { Type = "rentCap", Nation = n.Id, Amount = -1 }, why)) return true;
                    return months >= 4 && Order(n, new EventDefinition { Type = "buildHomes", Nation = n.Id, Amount = Math.Max(1, n.towns.Sum(t => t.homes.Count) / 200 / n.towns.Count) }, why);
                case Issue.Taxes: return months >= 4 && CutTax(n, 100, why);
                case Issue.Peace: return SeekPeace(n, why);
            }
            return false;
        }

        /// <summary>A capped good that has gone from the shops: the government backs down within weeks, as governments do when the queues form.</summary>
        bool LiftCap(Nation n)
        {
            int g = n.capped; long missing = 0, sold = 0; foreach (var t in n.towns) { missing += t.unmetEmaMilli[g]; sold += t.salesEmaMilli[g]; }
            if (missing * 5 < sold + missing) return false; // a fifth of what people want to buy cannot be had
            n.decided.Remove("priceCap"); n.capped = -1;
            return Order(n, new EventDefinition { Type = "priceCap", Nation = n.Id, Good = goods[g].Id, Amount = 0 }, Near(missing * 10000 / (sold + missing)) + " of the " + Low(goods[g]) + " people want cannot be had at the capped price");
        }

        /// <summary>Freezes the price of the everyday good that has gone up most. Popular, and if it bites, sellers make less of it.</summary>
        bool CapPrices(Nation n, string why)
        {
            if (n.capped >= 0) return false;
            var t = n.towns.OrderByDescending(x => x.Population).ThenBy(x => x.Id, StringComparer.Ordinal).First(); int worst = -1; long most = 0;
            foreach (var nd in t.needDefs ?? new List<NeedDefinition>())
            {
                int g = Good(nd.Good).Index; long rise = (t.paidPrice[g] - t.priceByMonth[YearAgoSlot][g]) * t.basketMilli[g] / Math.Max(1, goods[g].BasePrice);
                if (t.priceCap[g] == 0 && rise > most) { most = rise; worst = g; }
            }
            if (worst < 0 || !Order(n, new EventDefinition { Type = "priceCap", Nation = n.Id, Good = goods[worst].Id, Amount = t.paidPrice[worst] }, why)) return false;
            n.capped = worst; return true;
        }

        /// <summary>Restores the books with spending cuts or higher taxes, as the party prefers; the other way if that road is closed for now.</summary>
        bool Balance(Nation n, Party g, string why)
        {
            bool Cut() => Adjust(n, "publicService", t => t.PublicMinutesPerHead, -10, why) || Adjust(n, "benefit", t => t.UnemploymentBenefit, -10, why) || Adjust(n, "pension", t => t.Pension, -5, why);
            bool Tax()
            {
                var t = n.towns[0];
                if (HousingOn && g.weight[(int)Issue.Housing] >= 5 && t.propertyTaxBp < 150 && Order(n, new EventDefinition { Type = "propertyTax", Nation = n.Id, Bp = t.propertyTaxBp + 25 }, why)) return true;
                return t.IncomeTaxBp <= 8900 && Order(n, new EventDefinition { Type = "tax", Nation = n.Id, IncomeTaxBp = t.IncomeTaxBp + 100 }, why);
            }
            return g.Spends ? Tax() || Cut() : Cut() || Tax();
        }

        bool CutTax(Nation n, int bp, string why)
        {
            var t = n.towns[0]; return t.IncomeTaxBp > 0 && Order(n, new EventDefinition { Type = "tax", Nation = n.Id, IncomeTaxBp = Math.Max(0, t.IncomeTaxBp - bp) }, why);
        }

        /// <summary>Moves a payment or service by a percentage in every town of the nation, from what each has now.</summary>
        bool Adjust(Nation n, string type, Func<Town, long> now, int percent, string why)
        {
            if (!Free(n, type)) return false;
            bool any = false;
            foreach (var t in n.towns)
            {
                long v = now(t), by = v * percent / 100; if (v <= 0) continue;
                long next = v + (by != 0 ? by : Math.Sign(percent)); if (next <= 0) continue;
                deciding = why; quiet = true; // one line of news for the whole nation, below
                try { ApplyEvent(new EventDefinition { Type = type, Town = t.Id, Amount = next, Label = n.Government.Name }); } finally { deciding = null; quiet = false; }
                any = true;
            }
            if (!any) return false;
            Tried(n, type);
            string what = type == "publicService" ? "public services" : type == "benefit" ? "unemployment benefit" : type == "pension" ? "pensions" : type == "minWage" ? "the minimum wage" : "family support";
            deciding = why; Logged(type, n.Government.Name, (percent > 0 ? "raises " : "cuts ") + what + " by " + Math.Abs(percent) + "% in " + n.Name, null, nation: n); deciding = null;
            return true;
        }

        /// <summary>The worry being dealt with and the share of voters who have it (issue x 1000 + percent), or -1.</summary>
        int tackling = -1;

        /// <summary>
        /// Whether a government may use a policy now: not so soon after the last change, and not again for a worry that has not eased since
        /// it was last tried (within two years; a new government starts afresh).
        /// </summary>
        bool Free(Nation n, string type)
        {
            if (n.decided.TryGetValue(type, out int day) && Day - day < P.PolicyDays) return false;
            if (tackling < 0) return true;
            return !n.tried.TryGetValue(type, out var last) || last.worry / 1000 != tackling / 1000 || Day - last.day > 720 || tackling < last.worry;
        }

        void Tried(Nation n, string type) { if (tackling >= 0) n.tried[type] = (tackling, Day); }

        bool Order(Nation n, EventDefinition e, string why)
        {
            if (!Free(n, e.Type)) return false;
            e.Label = n.Government.Name; deciding = why;
            try { ApplyEvent(e); } finally { deciding = null; }
            n.decided[e.Type] = Day; Tried(n, e.Type);
            return true;
        }

        /// <summary>Notes when a policy last changed, whoever changed it: no government touches the same one again for a while.</summary>
        void NotePolicy(EventDefinition e, Town town, Nation nation)
        {
            foreach (var n in nations)
            {
                if (nation != null ? n != nation : town != null && town.Nation != n) continue;
                n.decided[e.Type] = Day;
                if (e.Type != "tariff") continue;
                int rise = e.Bp - n.lastTariffBp; n.lastTariffBp = e.Bp;
                if (rise > 0) foreach (var o in nations) if (o != n) { o.snubbedBy = n; o.snubRise = rise; o.snubDay = Day; }
            }
        }

        /// <summary>A higher tariff abroad is answered in kind, at half the size, by a government that minds.</summary>
        bool Answer(Nation n)
        {
            var by = n.snubbedBy; if (by == null) return false;
            n.snubbedBy = null;
            if (Day - n.snubDay > 90 || n.Government.Protection < 3 || n.TariffBp >= by.TariffBp || !routes.Any(r => (r.A.Nation == n && r.B.Nation == by) || (r.A.Nation == by && r.B.Nation == n))) return false;
            return Order(n, new EventDefinition { Type = "tariff", Nation = n.Id, Bp = Math.Min(by.TariffBp, n.TariffBp + n.snubRise / 2) }, "it answers " + by.Name + "'s higher tariff");
        }

        /// <summary>A tired country asks for terms: an enemy that holds one of its towns keeps it; otherwise the other side must want to stop too.</summary>
        bool SeekPeace(Nation n, string why)
        {
            if (n.ApprovalBp >= 4000) return false;
            foreach (var w in wars)
            {
                if (!w.Active || !w.Involves(n) || Day - w.StartDay < 180) continue;
                var foe = w.Attacker == n ? w.Defender : w.Attacker; var lost = towns.Find(t => t.Nation == n && t.OccupiedBy == foe);
                if (lost == null && (foe.PlayerRun || foe.ApprovalBp >= 4500)) continue; // a player decides alone
                return Order(n, new EventDefinition { Type = "peace", From = n.Id, To = foe.Id, Town = lost?.Id }, why);
            }
            return false;
        }

        void HashPolitics(System.Text.StringBuilder sb)
        {
            foreach (var n in nations)
            {
                sb.Append(n.Government?.Index).Append('.').Append(n.ApprovalBp).Append('.').Append(n.nextElection).Append('.').Append(n.lowMonths).Append(n.PlayerRun).Append(n.capped).Append(n.snubbedBy?.Id);
                foreach (var kv in n.tried.OrderBy(x => x.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append(kv.Value.worry).Append('.').Append(kv.Value.day);
                foreach (var kv in n.decided.OrderBy(x => x.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append(kv.Value);
            }
            foreach (var t in towns)
            {
                sb.Append(t.strikeUntil).Append('.').Append(t.strikeBp);
                foreach (var f in t.families) sb.Append(f.approvalBp).Append('.').Append(f.leaning).Append('.').Append(f.realIncome).Append(',');
            }
        }
    }
}
