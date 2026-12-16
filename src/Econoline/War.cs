using System;
using System.Collections.Generic;
using System.Linq;

namespace Econoline
{
    /// <summary>
    /// A nation's army: an ordinary agent with a cash account, a depot at home, supplies in the field and soldiers
    /// drafted from the workforce. It is paid from the treasury and buys its food, fuel and arms in the nation's markets,
    /// so war reaches the economy only through real channels: fewer workers, a big new buyer, destruction and debt.
    /// </summary>
    public sealed class Army
    {
        internal Army(string id, string name, Nation nation, Town home, Account cash, Stockpile depot, Stockpile field, int goods)
        { Id = id; Name = name; Nation = nation; Home = home; Location = home; Cash = cash; Depot = depot; Field = field; rationCarry = new long[goods]; }
        public string Id { get; }
        public string Name { get; }
        public Nation Nation { get; }
        /// <summary>Where the army is based and buys its supplies around.</summary>
        public Town Home { get; internal set; }
        public Account Cash { get; }
        /// <summary>Supplies bought and waiting at home.</summary>
        public Stockpile Depot { get; }
        /// <summary>Supplies and arms with the soldiers.</summary>
        public Stockpile Field { get; }
        public Town Location { get; internal set; }
        /// <summary>Where the army is marching to (null: it stays, or goes home).</summary>
        public Town Target { get; internal set; }
        /// <summary>raid, siege, conquer, defend or hold.</summary>
        public string Goal { get; internal set; }
        /// <summary>The town this army is ordered to take in the war, and how.</summary>
        public Town Objective { get; internal set; }
        public string ObjectiveGoal { get; internal set; }
        internal Town next;
        public int DaysLeft { get; internal set; }
        public bool Marching => next != null;
        internal readonly List<Person> soldiers = new List<Person>();
        public IReadOnlyList<Person> Soldiers => soldiers;
        public int Size => soldiers.Count;
        /// <summary>Soldiers the nation wants under arms now.</summary>
        public int TargetSize { get; internal set; }
        public int MoraleBp { get; internal set; } = 10000;
        /// <summary>Share of rations met lately (bp).</summary>
        public int SupplyBp { get; internal set; } = 10000;
        public bool InBattle { get; internal set; }
        public bool Retreating { get; internal set; }
        /// <summary>The supply line home is cut.</summary>
        public bool CutOff { get; internal set; }
        public long Drafted { get; internal set; }
        public long Killed { get; internal set; }
        public long Wounded { get; internal set; }
        public long Deserted { get; internal set; }
        public long PaidTotal { get; internal set; }
        public long SuppliesBought { get; internal set; }
        internal readonly long[] rationCarry;
        internal int campaignSize, nextOffensiveDay, payShortDays;
        internal long spendEma;
        public override string ToString() => Id + " (" + Size + ")";
    }

    /// <summary>A war between two nations, from a declaration to a peace.</summary>
    public sealed class War
    {
        public Nation Attacker { get; internal set; }
        public Nation Defender { get; internal set; }
        public int StartDay { get; internal set; }
        /// <summary>Day of the peace (0 while the war goes on).</summary>
        public int EndDay { get; internal set; }
        public string Goal { get; internal set; }
        public Town Target { get; internal set; }
        public bool Active => EndDay == 0;
        public bool Involves(Nation n) => Attacker == n || Defender == n;
    }

    /// <summary>Money one nation owes another under a peace treaty, paid daily from its treasury.</summary>
    public sealed class Reparation
    {
        public Nation From { get; internal set; }
        public Nation To { get; internal set; }
        public long PerDay { get; internal set; }
        public long Left { get; internal set; }
    }

    // War: armies, the draft, soldiers' pay, military procurement, war finance, campaigns, battles, sieges,
    // occupation, refugees, blockades, peace terms and debt default. A self-contained module: it does nothing
    // until a nation has an army (from its definition, a mobilize or war event, or the API below), and it can be
    // switched off with settings.war.enabled. It works with any world's goods: rations default to the world's needs
    // and arms to its capital good.
    public sealed partial class World
    {
        readonly List<Army> armies = new List<Army>();
        readonly List<War> wars = new List<War>();
        long[] rationMilli;
        int equipIdx = -1;
        long[] destroyedToday;
        /// <summary>Every army raised so far.</summary>
        public IReadOnlyList<Army> Armies => armies;
        /// <summary>Every war declared so far (ended ones too).</summary>
        public IReadOnlyList<War> Wars => wars;
        /// <summary>Goods destroyed by fighting today.</summary>
        public long DestroyedToday(Good g) => destroyedToday[g.Index];
        WarSettingsDefinition W => S.War ?? (S.War = new WarSettingsDefinition());

        // ---------------------------------------------------------------- public API (the same as the events)

        /// <summary>Sets the share of the workforce a nation wants under arms (bp); raises an army if it has none.</summary>
        public void Mobilise(string nation, int draftBp) => ApplyEvent(new EventDefinition { Type = "mobilize", Nation = nation, Bp = draftBp });
        /// <summary>Declares war. <paramref name="goal"/> is raid, siege or conquer; with no town the attacker goes for the nearest enemy town.</summary>
        public void DeclareWar(string attacker, string defender, string town = null, string goal = "siege") => ApplyEvent(new EventDefinition { Type = "war", From = attacker, To = defender, Town = town, Goal = goal });
        /// <summary>Ends a war. The loser (<paramref name="from"/>) pays <paramref name="reparations"/> over <paramref name="days"/> and cedes <paramref name="cededTown"/> to the winner.</summary>
        public void MakePeace(string from, string to, long reparations = 0, int days = 360, string cededTown = null) => ApplyEvent(new EventDefinition { Type = "peace", From = from, To = to, Amount = reparations, Days = days, Town = cededTown });
        /// <summary>Whether two nations are at war today.</summary>
        public bool AtWar(Nation a, Nation b) => a != null && b != null && a != b && wars.Any(w => w.Active && ((w.Attacker == a && w.Defender == b) || (w.Attacker == b && w.Defender == a)));
        /// <summary>Whether a nation is at war with anyone today.</summary>
        public bool AtWar(Nation n) => n != null && wars.Any(w => w.Active && w.Involves(n));

        // ---------------------------------------------------------------- set-up

        void InitWar()
        {
            destroyedToday = new long[goods.Count];
            rationMilli = new long[goods.Count];
            if (W.Rations != null && W.Rations.Count > 0) foreach (var r in W.Rations) rationMilli[Good(r.Good).Index] += r.PerSoldierMilli;
            else foreach (var nd in Definition.Needs ?? new List<NeedDefinition>()) rationMilli[Good(nd.Good).Index] += (long)nd.PerHeadMilli * W.RationBp / 10000;
            equipIdx = !string.IsNullOrEmpty(W.EquipmentGood) ? Good(W.EquipmentGood).Index : capitalIdx;
            if (!W.Enabled) return;
            foreach (var n in nations)
            {
                if (n.def.Army == null || n.towns.Count == 0) continue;
                var a = RaiseArmy(n);
                Ledger.Issue(a.Cash, n.def.Army.Cash, "opening army cash");
                n.DraftBp = n.peaceDraftBp = n.def.Army.SoldiersBp;
                // the standing army is in post on day 0, armed and supplied
                long pool = 0; foreach (var t in n.towns) foreach (var f in t.families) foreach (var p in f.members) if (p.WantsWork && p.AgeYears >= S.AdultAge && p.AgeYears < S.RetirementAge) pool++;
                Draft(a, (int)(pool * n.DraftBp / 10000));
                for (int g = 0; g < goods.Count; g++) if (rationMilli[g] > 0) GoodsLedger.Seed(a.Depot, g, rationMilli[g] * a.Size * W.SupplyDays / 1000);
                if (equipIdx >= 0) GoodsLedger.Seed(a.Field, equipIdx, (long)a.Size * W.EquipmentPerSoldierMilli / 1000);
            }
        }

        Army RaiseArmy(Nation n)
        {
            if (n.Army != null) return n.Army;
            if (n.towns.Count == 0) return null;
            var ad = n.def.Army;
            Town home = !string.IsNullOrEmpty(ad?.Home) && townById.TryGetValue(ad.Home, out var h) ? h : n.towns[0];
            string id = "army:" + n.Id;
            var a = new Army(id, ad?.Name ?? n.Name + " Army", n, home, Ledger.Open(id, AccountKind.Army, n.Treasury.Currency), GoodsLedger.Open(id + ":depot"), GoodsLedger.Open(id + ":field"), goods.Count);
            n.Army = a; armies.Add(a);
            return a;
        }

        // ---------------------------------------------------------------- the draft

        long DailyPayOfSoldier(Army a) => DailyWage(Math.Max(1, a.Home.Wage)) * W.PayBp / 10000;

        void Mobilisation()
        {
            foreach (var a in armies)
            {
                var n = a.Nation;
                long wf = a.soldiers.Count; foreach (var t in n.towns) if (t.OccupiedBy == null) wf += t.Workforce;
                a.TargetSize = (int)(wf * n.DraftBp / 10000);
                if (Day % 7 != 0) continue;
                int gap = a.TargetSize - a.soldiers.Count;
                if (gap > 0) Draft(a, Math.Min(gap, (int)Math.Max(1, (long)a.TargetSize * W.MobilisePerWeekBp / 10000)));
                else if (gap < 0 && !AtWar(n))
                {
                    int k = Math.Min(-gap, (int)Math.Max(1, (long)a.soldiers.Count * W.DemobilisePerWeekBp / 10000));
                    for (int i = 0; i < k && a.soldiers.Count > 0; i++) Discharge(a, a.soldiers[0], false);
                    if (a.TargetSize == 0 && a.soldiers.Count == 0) AddNews("war", a.Home, a.Name + " is fully demobilised.");
                }
            }
        }

        /// <summary>Calls up k people by lottery from those of draft age in the nation's own (unoccupied) towns.</summary>
        void Draft(Army a, int k)
        {
            if (k <= 0) return;
            var pool = new List<Person>();
            foreach (var t in a.Nation.towns)
            {
                if (t.OccupiedBy != null) continue;
                foreach (var f in t.families) foreach (var p in f.members)
                    if (p.army == null && p.AgeYears >= S.AdultAge && p.AgeYears <= W.DraftMaxAge && (W.DraftWomen || p.Sex == Sex.Male)) pool.Add(p);
            }
            for (int i = 0; i < k && pool.Count > 0; i++)
            {
                int j = rng.Range(0, pool.Count - 1);
                var p = pool[j]; pool[j] = pool[pool.Count - 1]; pool.RemoveAt(pool.Count - 1);
                if (p.Employer != null) Quit(p);
                p.army = a; a.soldiers.Add(p); a.Drafted++;
            }
        }

        /// <summary>Sends a soldier home: back into the labour market, with a skill loss if wounded.</summary>
        void Discharge(Army a, Person p, bool wounded)
        {
            a.soldiers.Remove(p); p.army = null;
            var t = p.Family.Town;
            p.WantsWork = p.AgeYears >= S.AdultAge && p.AgeYears < S.RetirementAge;
            p.ReservationWage = Math.Max(t.MinWage, t.Wage * 9 / 10); p.UnemployedDays = 0;
            if (wounded) { p.SkillBp = p.SkillBp * 8 / 10; a.Wounded++; }
        }

        // ---------------------------------------------------------------- pay and war finance

        void ArmyPay()
        {
            foreach (var a in armies)
            {
                var n = a.Nation;
                long each = DailyPayOfSoldier(a), bill = each * a.soldiers.Count;
                long target = (bill + a.spendEma) * 14;
                if (a.Cash.Balance < target) Fund(a, target - a.Cash.Balance);
                if (bill <= 0) { a.payShortDays = 0; continue; }
                long frac = Math.Min(10000, a.Cash.Balance * 10000 / bill), paid = 0;
                long pay = each * frac / 10000;
                if (pay > 0) foreach (var p in a.soldiers) { PayFamily(a.Cash, p.Family, pay, "soldier pay"); paid += pay; }
                a.PaidTotal += paid; n.WarSpending += paid;
                a.payShortDays = frac < 10000 ? a.payShortDays + 1 : 0;
            }
        }

        /// <summary>Tops up the army from the treasury, then (at war) by the nation's chosen method: the towns' treasuries, borrowing, or new money.</summary>
        void Fund(Army a, long need)
        {
            var n = a.Nation; bool war = AtWar(n) || n.DraftBp > n.peaceDraftBp || a.Size > a.TargetSize; // at war, arming for one, or still bringing the soldiers home
            long spare = n.Treasury.Balance - (war ? 0 : n.Reserve);
            long take = Math.Min(need, Math.Max(0, spare));
            if (take > 0) { Ledger.Transfer(n.Treasury, a.Cash, take, "defence budget"); need -= take; }
            if (need <= 0 || !war) return; // a peacetime army lives within its budget
            if (n.WarFinance == "print")
            {
                Ledger.Issue(a.Cash, need, "war finance: new money day " + Day);
                n.MoneyPrinted += need; return;
            }
            if (n.WarFinance == "tax") need -= FromTowns(n, a.Cash, need);
            if (need > 0) need -= Borrow(n, a.Cash, need);
            if (need > 0 && n.WarFinance != "tax") FromTowns(n, a.Cash, need);
        }

        long FromTowns(Nation n, Account to, long need)
        {
            long got = 0;
            foreach (var t in n.towns)
            {
                if (t.OccupiedBy != null || got >= need) continue;
                long keep = t.spendEma * 30 + 300L * t.Population;
                long amt = Math.Min(need - got, t.Treasury.Balance - keep);
                if (amt > 0) { Ledger.Transfer(t.Treasury, to, amt, "war levy"); got += amt; }
            }
            return got;
        }

        long Borrow(Nation n, Account to, long need)
        {
            var b = n.Bank; if (b == null || need <= 0) return 0;
            long excess = b.Cash.Balance - b.Deposits * S.BankReserveRatioBp / 10000;
            long amt = Math.Min(need, excess);
            if (amt <= 0) return 0;
            Ledger.Transfer(b.Cash, to, amt, "war loan"); n.PublicDebt += amt; b.BondsHeld += amt;
            return amt;
        }

        // ---------------------------------------------------------------- procurement

        long KitMilli(Army a) => equipIdx < 0 ? 0 : (long)a.soldiers.Count * (W.EquipmentPerSoldierMilli + W.MunitionsPerBattleDayMilli * 10);

        /// <summary>The army buys rations and arms in its nation's markets like any other buyer: a share in each town by population, at the sellers' prices.</summary>
        void ArmyProcurement()
        {
            foreach (var a in armies)
            {
                int n = a.soldiers.Count; long bought = 0;
                if (n > 0)
                {
                    long budget = Math.Max(0, a.Cash.Balance - DailyPayOfSoldier(a) * n * 3);
                    var ts = a.Nation.towns.Where(t => t.OccupiedBy == null && t.Population > 0).ToList();
                    long pop = 0; foreach (var t in ts) pop += t.Population;
                    for (int g = 0; g < goods.Count && budget > 0 && pop > 0; g++)
                    {
                        long need = rationMilli[g] * n * (W.SupplyDays + W.FieldSupplyDays) / 1000;
                        if (g == equipIdx) need += KitMilli(a) / 1000;
                        long want = need - a.Depot[g] - a.Field[g];
                        if (want <= 0) continue;
                        long today = Math.Max(1, want / 5);
                        foreach (var t in ts)
                        {
                            long q = today * t.Population / pop + 1;
                            long got = BusinessBuy(null, a.Cash, a.Depot, t, g, q, budget, out long spent);
                            budget -= spent; bought += spent;
                            if (budget <= 0) break;
                        }
                    }
                }
                a.SuppliesBought += bought; a.Nation.WarSpending += bought;
                a.spendEma = Ema(a.spendEma, bought, 1000);
            }
        }

        // ---------------------------------------------------------------- campaigns

        void Campaigns()
        {
            Array.Clear(destroyedToday, 0, destroyedToday.Length);
            foreach (var t in towns) { t.BattleToday = false; t.Besieged = false; }
            bool fronts = false;
            foreach (var a in armies) { a.InBattle = false; Supply(a); Feed(a); }
            foreach (var a in armies) Orders(a);
            foreach (var a in armies) Move(a);
            foreach (var t in towns)
            {
                Army x = null, y = null;
                foreach (var a in armies) if (a.Location == t && !a.Marching && a.Size > 0) { if (x == null) x = a; else if (AtWar(x.Nation, a.Nation)) { y = a; break; } }
                if (x != null && y != null) Battle(x, y, t);
                else if (x != null && x.Target == t && x.Goal != "defend" && x.Goal != "hold" && AtWar(x.Nation, t.Controller)) fronts |= Siege(x, t);
                else if (t.siegeDays > 0) { t.siegeDays = 0; t.garrisonStart = 0; }
            }
            foreach (var t in towns)
            {
                if (t.BattleToday) { Damage(t, t.Besieged ? 5000 : 10000); Flee(t, 10000); }
                else if (Threatened(t)) Flee(t, 2000);
            }
            foreach (var a in armies) Spirits(a);
            Reparations();
            BondDrives();
            if (fronts) RecomputeFronts();
        }

        bool Threatened(Town t)
        {
            foreach (var a in armies)
            {
                if (a.Size == 0 || !AtWar(a.Nation, t.Controller)) continue;
                if ((a.Target == t && a.Goal != "defend" && a.Goal != "hold") || (a.next == t && !a.Retreating)) return true; // an enemy army is marching on it
            }
            return false;
        }

        /// <summary>Supplies go from the depot to the soldiers: free at home, else along a line through towns the nation holds, burning transport fuel. A cut line starves the army.</summary>
        void Supply(Army a)
        {
            int n = a.soldiers.Count; if (n == 0) { a.CutOff = false; return; }
            int km = 0;
            bool own = a.Location.Controller == a.Nation;
            if (!own)
            {
                km = PathKm(a.Home, a.Location, t => t.Controller == a.Nation || t == a.Location);
                a.CutOff = km < 0;
                if (km < 0) return;
            }
            else a.CutOff = false;
            for (int g = 0; g < goods.Count; g++)
            {
                long target = rationMilli[g] * n * W.FieldSupplyDays / 1000;
                if (g == equipIdx) target += KitMilli(a) / 1000;
                long q = Math.Min(a.Depot[g], target - a.Field[g]);
                if (q <= 0) continue;
                if (km > 0 && fuelIdx >= 0 && g != fuelIdx)
                {
                    long fuelNeed = (q * km * S.TransportFuelPer100UnitKmMilli + 99999) / 100000;
                    if (fuelNeed > a.Depot[fuelIdx]) { q = q * a.Depot[fuelIdx] / Math.Max(1, fuelNeed); fuelNeed = a.Depot[fuelIdx]; }
                    if (q <= 0) continue;
                    ConsumeGoods(a.Depot, fuelIdx, Math.Min(fuelNeed, a.Depot[fuelIdx]));
                }
                GoodsLedger.Move(a.Depot, a.Field, g, Math.Min(q, a.Depot[g]));
            }
        }

        void Feed(Army a)
        {
            int n = a.soldiers.Count; if (n == 0) return;
            long fill = 10000;
            for (int g = 0; g < goods.Count; g++)
            {
                if (rationMilli[g] <= 0) continue;
                a.rationCarry[g] += rationMilli[g] * n;
                long use = a.rationCarry[g] / 1000; a.rationCarry[g] -= use * 1000;
                if (use <= 0) continue;
                long eat = Math.Min(use, a.Field[g]);
                ConsumeGoods(a.Field, g, eat);
                fill = Math.Min(fill, eat * 10000 / use);
            }
            a.SupplyBp = (int)Ema(a.SupplyBp, fill, 2000);
        }

        /// <summary>Decides where the army goes: its war objective when ready, the defence of a threatened town, or home.</summary>
        void Orders(Army a)
        {
            if (a.Size == 0) { a.Target = null; a.Goal = null; return; }
            if (a.Retreating) { a.Target = null; if (a.Location == a.Home && !a.Marching) a.Retreating = false; return; }
            if (a.Goal == "hold" && a.Target != null && a.Target.Controller == a.Nation && AtWar(a.Nation)) return;
            if (a.Goal == "hold" && !AtWar(a.Nation)) { a.Target = null; a.Goal = null; }
            // an objective it holds is done
            if (a.Objective != null && (a.Objective.Controller == a.Nation || !AtWar(a.Nation, a.Objective.Controller))) { a.Objective = null; a.ObjectiveGoal = null; }
            bool attacking = a.Target != null && a.Goal != "defend";
            if (attacking) return;
            // defend: go to the nearest own town an enemy is marching on
            Town threat = null; int best = int.MaxValue;
            foreach (var e in armies)
            {
                if (e == a || e.Size == 0 || e.Target == null || e.Goal == "defend" || e.Goal == "hold" || e.Retreating || !AtWar(a.Nation, e.Nation) || e.Target.Controller != a.Nation) continue;
                int km = PathKm(a.Location, e.Target, null); if (km >= 0 && km < best) { best = km; threat = e.Target; }
            }
            if (threat != null && (a.MoraleBp >= 6000 || a.Goal == "defend")) { a.Target = threat; a.Goal = "defend"; return; } // a beaten army regroups before it marches again
            if (a.Goal == "defend") { a.Target = null; a.Goal = null; }
            // attack when ready: at least 60% of the target strength, rested and in good heart (or two months after the call-up began)
            if (a.Objective != null && Day >= a.nextOffensiveDay && a.MoraleBp >= 7000 && a.SupplyBp >= 7000 && (a.Size * 10 >= a.TargetSize * 6 || Day - a.nextOffensiveDay > 60))
            {
                a.Target = a.Objective; a.Goal = a.ObjectiveGoal ?? "siege"; a.campaignSize = a.Size;
                AddNews("war", a.Home, a.Name + " (" + a.Size.ToString("N0") + " soldiers) marches on " + a.Objective.Name + " (" + a.Goal + ").");
            }
        }

        void Move(Army a)
        {
            if (a.Marching)
            {
                if (--a.DaysLeft > 0) return;
                a.Location = a.next; a.next = null;
            }
            var dest = a.Target ?? (a.Goal == "hold" ? a.Location : a.Home);
            if (a.Size == 0) { a.Location = a.Home; a.next = null; return; }
            if (a.Location == dest) return;
            var hop = NextHop(a.Location, dest, out int km);
            if (hop == null) return;
            a.next = hop; a.DaysLeft = Math.Max(1, (km + W.MarchKmPerDay - 1) / W.MarchKmPerDay);
        }

        // shortest paths over every route (armies ignore trade closures); allowed limits the towns a path may pass through
        int PathKm(Town from, Town to, Func<Town, bool> allowed) { Dijkstra(from, to, allowed, out int km, out _); return km; }

        Town NextHop(Town from, Town to, out int km)
        {
            Dijkstra(from, to, null, out _, out var first);
            km = 0; if (first == null) return null;
            foreach (var r in routes) if ((r.A == from && r.B == first) || (r.B == from && r.A == first)) { km = km == 0 ? r.DistanceKm : Math.Min(km, r.DistanceKm); }
            return first;
        }

        void Dijkstra(Town from, Town to, Func<Town, bool> allowed, out int km, out Town first)
        {
            km = -1; first = null;
            if (from == to) { km = 0; return; }
            var dist = new Dictionary<Town, int> { [from] = 0 };
            var firstHop = new Dictionary<Town, Town>();
            var done = new HashSet<Town>();
            while (true)
            {
                Town u = null; int du = int.MaxValue;
                foreach (var kv in dist) if (!done.Contains(kv.Key) && kv.Value < du) { du = kv.Value; u = kv.Key; }
                if (u == null) return;
                if (u == to) { km = du; first = firstHop[u]; return; }
                done.Add(u);
                if (u != from && allowed != null && !allowed(u)) continue;
                foreach (var r in routes)
                {
                    var v = r.Other(u); if (v == null || done.Contains(v)) continue;
                    if (allowed != null && v != to && !allowed(v)) continue;
                    int dv = du + r.DistanceKm;
                    if (!dist.TryGetValue(v, out int old) || dv < old) { dist[v] = dv; firstHop[v] = u == from ? v : firstHop[u]; }
                }
            }
        }

        // ---------------------------------------------------------------- fighting

        /// <summary>Fighting power: soldiers x arms x supplies x morale x luck, with a bonus for defending a held town.</summary>
        long Strength(Army a, Town t)
        {
            long n = a.Size; if (n == 0) return 0;
            long equip = 10000;
            if (equipIdx >= 0) { long need = Math.Max(1, n * W.EquipmentPerSoldierMilli / 1000); equip = 5000 + 5000 * Math.Min(need, a.Field[equipIdx]) / need; }
            long supply = 3000 + 7000L * a.SupplyBp / 10000;
            long s = n * 1000 * equip / 10000 * supply / 10000 * Math.Max(500, a.MoraleBp) / 10000 * rng.Range(8500, 11500) / 10000;
            if (t.Controller == a.Nation) s = s * W.DefenceBonusBp / 10000;
            return Math.Max(1, s);
        }

        void Battle(Army x, Army y, Town t)
        {
            long sx = Strength(x, t), sy = Strength(y, t);
            if (t.siegeDays == 0 && (!t.BattleToday))
                if (Day - t.threatDay > 1) AddNews("battle", t, "Battle at " + t.Name + ": " + x.Name + " (" + x.Size.ToString("N0") + ") against " + y.Name + " (" + y.Size.ToString("N0") + ").");
            t.threatDay = Day;
            Casualties(x, sx, sy); Casualties(y, sy, sx);
            Munitions(x); Munitions(y);
            int swing = (int)((sx - sy) * 300 / Math.Max(1, sx + sy));
            x.MoraleBp = (int)Clamp(x.MoraleBp + swing - 40, 0, 10000); y.MoraleBp = (int)Clamp(y.MoraleBp - swing - 40, 0, 10000);
            x.InBattle = y.InBattle = true; t.BattleToday = true;
        }

        void Casualties(Army a, long own, long enemy)
        {
            long ratio = Clamp(enemy * 10000 / Math.Max(1, own), 2000, 50000);
            long milli = (long)a.Size * W.CasualtyPerDayBp * ratio / 10000 / 10; // thousandths of a soldier
            long loss = milli / 1000 + (rng.Range(0, 999) < milli % 1000 ? 1 : 0);
            loss = Math.Min(loss, Math.Max(1, a.Size / 5));
            for (int i = 0; i < loss && a.soldiers.Count > 0; i++)
            {
                var p = a.soldiers[rng.Range(0, a.soldiers.Count - 1)];
                if (rng.Chance(W.KilledShareBp)) { a.Killed++; Die(p); } else Discharge(a, p, true);
            }
        }

        void Munitions(Army a)
        {
            if (equipIdx < 0) return;
            long use = Math.Min(a.Field[equipIdx], ((long)a.Size * W.MunitionsPerBattleDayMilli + 999) / 1000);
            ConsumeGoods(a.Field, equipIdx, use);
        }

        /// <summary>A town without an army is defended by its townspeople. Returns true if it fell.</summary>
        bool Siege(Army a, Town t)
        {
            if (t.siegeDays == 0)
            {
                t.garrison = t.garrisonStart = (int)((long)t.Population * W.GarrisonBp / 10000);
                AddNews("battle", t, a.Name + " lays siege to " + t.Name + " (" + t.garrison.ToString("N0") + " defenders).");
            }
            t.siegeDays++; t.Besieged = true; t.BattleToday = true; a.InBattle = true; t.threatDay = Day;
            foreach (var r in routes) if (r.A == t || r.B == t) r.cutUntilDay = Day + 1;
            long sa = Strength(a, t);
            long sg = Math.Max(1, (long)t.garrison * 1000 / 2 * W.DefenceBonusBp / 10000 * rng.Range(8500, 11500) / 10000);
            if (t.garrison > 0)
            {
                Casualties(a, sa, sg);
                long ratio = Clamp(sa * 10000 / sg, 2000, 50000);
                long milli = (long)t.garrison * W.CasualtyPerDayBp * ratio / 10000 / 10;
                int loss = (int)Math.Min(t.garrison, milli / 1000 + (rng.Range(0, 999) < milli % 1000 ? 1 : 0));
                t.garrison -= loss;
                KillCivilians(t, (int)((long)loss * W.KilledShareBp / 10000));
                Munitions(a);
            }
            if (t.garrison <= 0 || (t.siegeDays >= W.SiegeDays && sa > sg)) { Capture(a, t); return true; }
            return false;
        }

        void KillCivilians(Town t, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (t.families.Count == 0) return;
                var f = t.families[rng.Range(0, t.families.Count - 1)];
                Person victim = null; foreach (var p in f.members) if (p.army == null && p.AgeYears >= S.AdultAge) { victim = p; break; }
                if (victim == null) continue;
                Die(victim); t.CivilianWarDeaths++; if (t.Nation != null) t.Nation.CivilianWarDeaths++;
            }
        }

        void Capture(Army a, Town t)
        {
            var loser = t.Controller;
            t.siegeDays = 0; t.garrisonStart = 0;
            string goal = a.Goal;
            if (goal == "raid")
            {
                long cash = t.Treasury.Balance * W.LootBp / 10000;
                if (cash > 0) Ledger.Transfer(t.Treasury, a.Nation.Treasury, cash, "war loot");
                long units = 0;
                foreach (var f in t.firms) for (int g = 0; g < goods.Count; g++) { long q = f.Stock[g] * W.LootBp / 10000; if (q > 0) { GoodsLedger.Move(f.Stock, a.Field, g, q); units += q; } }
                AddNews("captured", t, a.Name + " sacked " + t.Name + ", carrying off " + Money(cash) + " and " + units.ToString("N0") + " units of goods.");
                a.Target = null; a.Goal = null; a.Objective = null; a.ObjectiveGoal = null; a.Retreating = true;
                return;
            }
            if (goal == "conquer" && t.Nation != a.Nation) { ChangeNation(t, a.Nation); AddNews("captured", t, t.Name + " was conquered by " + a.Nation.Name + " and is now part of it."); }
            else
            {
                t.OccupiedBy = t.Nation == a.Nation ? null : a.Nation;
                AddNews("captured", t, t.OccupiedBy == null ? a.Name + " liberated " + t.Name + "." : t.Name + " fell to " + a.Name + " and is under occupation (it pays tribute to " + a.Nation.Name + ").");
            }
            a.Target = t; a.Goal = "hold"; a.Objective = null; a.ObjectiveGoal = null;
            if (loser?.Army != null && loser.Army.Target == t) { loser.Army.Target = null; loser.Army.Goal = null; }
        }

        void ChangeNation(Town t, Nation n)
        {
            if (t.Nation == n) { t.OccupiedBy = null; return; }
            t.Nation?.towns.Remove(t);
            t.Nation = n; n.towns.Add(t); t.OccupiedBy = null;
            foreach (var a in armies) if (a.Home == t && a.Nation != n && a.Nation.towns.Count > 0) a.Home = a.Nation.towns[0];
        }

        void RecomputeFronts()
        {
            foreach (var r in routes) r.Front = AtWar(r.A.Controller, r.B.Controller);
        }

        // ---------------------------------------------------------------- the cost to civilians

        void Damage(Town t, int intensityBp)
        {
            long rate = (long)W.DamagePerDayBp * intensityBp / 10000;
            void Wreck(Stockpile p, long bp)
            {
                for (int g = 0; g < goods.Count; g++)
                {
                    long u = p[g]; if (u <= 0) continue;
                    long d = u * bp / 10000; if (rng.Range(0, 9999) < u * bp % 10000) d++;
                    d = Math.Min(u, d); if (d <= 0) continue;
                    GoodsLedger.Consume(p, g, d); destroyedToday[g] += d; t.WarDamage += d * goods[g].BasePrice;
                }
            }
            foreach (var f in t.firms.ToArray())
            {
                Wreck(f.Stock, rate); if (f.Equipment != null) Wreck(f.Equipment, rate);
                if (f.Kind == FirmKind.Producer && rng.Chance((long)W.FirmLossPerDayBp * intensityBp / 10000)) { t.FirmsDestroyed++; CloseFirm(f, "destroyed", "destroyed in the fighting"); }
            }
            foreach (var f in t.families) Wreck(f.Pantry, rate / 2);
            if (HousingOn) WreckHomes(t, (long)W.FirmLossPerDayBp * intensityBp / 10000 * 25); // homes are many and scattered: a quarter of a firm's risk
            long ppm = (long)W.CivilianDeathPpmPerDay * intensityBp / 10000;
            foreach (var f in t.families.ToArray())
                foreach (var p in f.members.ToArray())
                    if (p.army == null && rng.ChancePpm(ppm)) { Die(p); t.CivilianWarDeaths++; if (t.Nation != null) t.Nation.CivilianWarDeaths++; }
        }

        /// <summary>Families flee fighting to the nearest safe town (their own nation's first, else a neutral one that lets them in), whatever the wage gap.</summary>
        void Flee(Town t, int intensityBp)
        {
            if (!S.Migration) return;
            long chance = (long)W.FleePerDayBp * intensityBp / 10000;
            Town dest = null; int best = int.MaxValue; bool ownBest = false;
            foreach (var r in routes)
            {
                var o = r.Other(t); if (o == null || r.Front || o.BattleToday || o.Besieged) continue;
                var c = o.Controller;
                bool own = c == t.Nation;
                if (!own && (AtWar(c, t.Nation) || !BordersAllow(t, o))) continue;
                if ((own && !ownBest) || ((own == ownBest) && r.DistanceKm < best)) { dest = o; best = r.DistanceKm; ownBest = own; }
            }
            if (dest == null) return;
            foreach (var f in t.families.ToArray())
            {
                if (f.members.Count == 0 || !rng.Chance(chance * f.MobilityBp / 10000)) continue;
                int n = f.members.Count;
                MoveFamily(f, dest);
                f.Refugee = true; t.RefugeesOut += n; dest.RefugeesIn += n; if (t.Nation != null) t.Nation.RefugeesOut += n;
            }
        }

        void Spirits(Army a)
        {
            if (a.Size == 0) return;
            if (!a.InBattle && a.SupplyBp > 8000 && a.payShortDays == 0) a.MoraleBp = Math.Min(10000, a.MoraleBp + (a.Location == a.Home ? 150 : 50));
            if (a.SupplyBp < 5000) a.MoraleBp = Math.Max(0, a.MoraleBp - (5000 - a.SupplyBp) / 25);
            if (a.payShortDays > 7) a.MoraleBp = Math.Max(0, a.MoraleBp - 30);
            if (a.SupplyBp < 5000 || a.payShortDays > 14 || a.MoraleBp < 2000)
            {
                long bp = W.DesertionPerDayBp * (a.MoraleBp < 2000 ? 2 : 1);
                foreach (var p in a.soldiers.ToArray()) if (rng.Chance(bp)) { a.Deserted++; Discharge(a, p, false); }
            }
            bool fighting = a.InBattle && a.Goal != "hold";
            if (fighting && (a.MoraleBp < W.RetreatMoraleBp || (a.campaignSize > 0 && a.Size * 10 < a.campaignSize * 4)))
            {
                AddNews("battle", a.Location, a.Name + " is beaten and retreats from " + a.Location.Name + " (" + a.Size.ToString("N0") + " left).");
                a.Retreating = true; a.Target = null; a.Goal = null; a.nextOffensiveDay = Day + 90; a.campaignSize = 0;
            }
        }

        // ---------------------------------------------------------------- treaties and war debts

        void Reparations()
        {
            foreach (var n in nations)
                foreach (var rp in n.reparations.ToArray())
                {
                    long due = Math.Min(rp.PerDay, rp.Left);
                    if (n.Treasury.Balance < due) Borrow(n, n.Treasury, due - n.Treasury.Balance);
                    long pay = Math.Min(due, n.Treasury.Balance);
                    if (pay > 0) { Ledger.Transfer(n.Treasury, rp.To.Treasury, pay, "reparations"); rp.Left -= pay; n.ReparationsPaid += pay; rp.To.ReparationsReceived += pay; }
                    if (rp.Left <= 0) n.reparations.Remove(rp);
                }
        }

        void BondDrives()
        {
            foreach (var n in nations)
            {
                if (n.bondDriveLeft <= 0 || Day > n.bondDriveUntil) { n.bondDriveLeft = 0; continue; }
                foreach (var t in n.towns)
                {
                    if (t.OccupiedBy != null) continue;
                    for (int i = 0; i < t.families.Count && n.bondDriveLeft > 0; i++)
                    {
                        var f = t.families[i];
                        if ((Day + i) % 30 != 0 || f.members.Count == 0) continue;
                        long spare = f.Wealth - f.needSpendEma * 90 - f.ExpectedIncome * 30;
                        long buy = Math.Min(n.bondDriveLeft, spare * W.BondSavingsBp / 10000);
                        if (buy <= 0 || (f.Bonds > 0 && f.bondNation != n)) continue;
                        long paid = TakeFromFamily(f, n.Treasury, buy, "war bonds");
                        if (paid <= 0) continue;
                        f.Bonds += paid; f.bondNation = n; n.BondsOutstanding += paid; n.bondDriveLeft -= paid;
                        if (!n.bondHolders.Contains(f)) n.bondHolders.Add(f);
                    }
                }
            }
        }

        /// <summary>Monthly: interest on war bonds, redemption in peacetime, and default when interest has gone unpaid too long.</summary>
        void WarFinanceMonthly()
        {
            foreach (var n in nations)
            {
                if (n.BondsOutstanding <= 0) continue;
                n.bondHolders.RemoveAll(f => f.Bonds <= 0);
                long rate = n.Bank?.PolicyRateBp ?? 400;
                long due = 0; foreach (var f in n.bondHolders) due += f.Bonds * rate / 120000;
                if (n.Treasury.Balance < due) Borrow(n, n.Treasury, due - n.Treasury.Balance); // bond interest comes first: it is rolled over with the bank while the bank can lend
                bool pay = n.Treasury.Balance >= due;
                foreach (var f in n.bondHolders)
                {
                    long x = f.Bonds * rate / 120000; if (x <= 0) continue;
                    if (pay && f.members.Count > 0) PayFamily(n.Treasury, f, x, "bond interest");
                    else { f.Bonds += x; n.BondsOutstanding += x; }
                }
                if (!pay) n.unpaidThisMonth = true;
                // after the war, the surplus redeems bonds before anything is granted to the towns
                if (!AtWar(n))
                {
                    long spare = n.Treasury.Balance - n.Reserve;
                    long redeem = Math.Min(n.BondsOutstanding, Math.Max(0, spare / 2));
                    if (redeem > 0)
                    {
                        long total = n.BondsOutstanding, done = 0;
                        foreach (var f in n.bondHolders)
                        {
                            long part = f.Bonds * redeem / total; if (part <= 0 || f.members.Count == 0) continue;
                            PayFamily(n.Treasury, f, part, "bond redeemed"); f.Bonds -= part; done += part;
                        }
                        n.BondsOutstanding -= done;
                    }
                }
            }
        }

        /// <summary>Monthly, after interest: a nation that has missed interest for months on end defaults (only where the war module is in use).</summary>
        void DebtWatch()
        {
            foreach (var n in nations)
            {
                n.unpaidMonths = n.unpaidThisMonth ? n.unpaidMonths + 1 : 0; n.unpaidThisMonth = false;
                if (W.Enabled && (armies.Count > 0 || wars.Count > 0) && n.unpaidMonths >= W.DefaultAfterMonths && (n.BondsOutstanding > 0 || n.PublicDebt > 0)) Default(n, W.DefaultHaircutBp);
            }
        }

        /// <summary>The nation writes down its debts: bondholders and its bank take the loss (no money moves; claims shrink).</summary>
        void Default(Nation n, int haircutBp)
        {
            long cut = n.PublicDebt * haircutBp / 10000;
            if (cut > 0 && n.Bank != null) { n.PublicDebt -= cut; n.Bank.BondsHeld = Math.Max(0, n.Bank.BondsHeld - cut); n.Bank.WrittenOff += cut; }
            long bonds = 0;
            foreach (var f in n.bondHolders) { long c = f.Bonds * haircutBp / 10000; f.Bonds -= c; bonds += c; }
            n.BondsOutstanding -= bonds;
            n.Defaults++; n.unpaidMonths = 0;
            News.Add(new NewsItem { Day = Day, Kind = "default", Nation = n.Id, Text = n.Name + " defaulted: " + Pct(haircutBp) + " of its debts written off (" + Money(cut + bonds) + ")." });
        }

        // ---------------------------------------------------------------- events

        Nation NationById(string id) => nations.Find(x => x.Id == id);

        string WarEvent(EventDefinition e)
        {
            if (!W.Enabled) throw new WorldValidationException(new[] { "Event '" + e.Type + "' needs the war module (settings.war.enabled is false)." });
            switch (e.Type)
            {
                case "mobilize":
                    {
                        var n = NationById(e.Nation); var a = RaiseArmy(n);
                        n.DraftBp = e.Bp;
                        return n.Name + " calls up " + Pct(e.Bp) + " of its workforce" + (a == null ? " (it has no towns)" : "");
                    }
                case "demobilize":
                    {
                        var n = NationById(e.Nation); n.DraftBp = n.peaceDraftBp;
                        return n.Name + " stands its army down to " + Pct(n.peaceDraftBp) + " of the workforce";
                    }
                case "war":
                    {
                        Nation A = NationById(e.From), B = NationById(e.To);
                        var target = !string.IsNullOrEmpty(e.Town) ? Town(e.Town) : NearestTown(A, B);
                        var w = new War { Attacker = A, Defender = B, StartDay = Day, Goal = e.Goal ?? "siege", Target = target };
                        wars.Add(w);
                        var aa = RaiseArmy(A); RaiseArmy(B);
                        if (A.DraftBp < W.WarDraftBp) A.DraftBp = W.WarDraftBp;
                        if (B.DraftBp < W.WarDraftBp) B.DraftBp = W.WarDraftBp;
                        if (aa != null && target != null) { aa.Objective = target; aa.ObjectiveGoal = w.Goal; aa.nextOffensiveDay = Day; }
                        RecomputeFronts();
                        return A.Name + " declares war on " + B.Name + (target != null ? " (aim: " + w.Goal + " " + target.Name + ")" : "") + "; trade across the border stops";
                    }
                case "offensive":
                    {
                        var n = NationById(e.Nation); var a = RaiseArmy(n); var t = Town(e.Town);
                        if (a != null) { a.Objective = t; a.ObjectiveGoal = e.Goal ?? "siege"; a.nextOffensiveDay = Day; if (a.Goal != "hold" || a.Target == null) { a.Target = null; a.Goal = null; } }
                        return n.Name + " orders an offensive on " + t.Name + " (" + (e.Goal ?? "siege") + ")";
                    }
                case "peace":
                    {
                        Nation A = NationById(e.From), B = NationById(e.To);
                        foreach (var w in wars) if (w.Active && ((w.Attacker == A && w.Defender == B) || (w.Attacker == B && w.Defender == A))) w.EndDay = Day;
                        foreach (var t in towns)
                            if ((t.OccupiedBy == A && t.Nation == B) || (t.OccupiedBy == B && t.Nation == A)) t.OccupiedBy = null;
                        string ceded = "";
                        if (!string.IsNullOrEmpty(e.Town)) { var t = Town(e.Town); ChangeNation(t, B); ceded = "; " + t.Name + " passes to " + B.Name; }
                        foreach (var a in new[] { A.Army, B.Army })
                        {
                            if (a == null) continue;
                            a.Objective = null; a.ObjectiveGoal = null;
                            if (!AtWar(a.Nation)) { a.Target = null; a.Goal = null; a.Nation.DraftBp = a.Nation.peaceDraftBp; }
                            if (a.Location.Controller != a.Nation) a.Retreating = true;
                        }
                        int days = e.Days > 0 ? e.Days : 360;
                        if (e.Amount > 0) A.reparations.Add(new Reparation { From = A, To = B, Left = e.Amount, PerDay = Math.Max(1, e.Amount / days) });
                        RecomputeFronts();
                        return "peace between " + A.Name + " and " + B.Name + ceded + (e.Amount > 0 ? "; " + A.Name + " pays " + Money(e.Amount) + " in reparations over " + days + " days" : "");
                    }
                case "blockade":
                    {
                        Nation by = NationById(e.From), on = NationById(e.To);
                        int n = 0, days = Math.Max(1, e.Days);
                        foreach (var r in routes)
                        {
                            Nation ca = r.A.Controller, cb = r.B.Controller;
                            bool cut = (ca == on && cb != on && cb != by) || (cb == on && ca != on && ca != by);
                            if (!cut) continue;
                            r.BlockadedBy = by; r.BlockadeUntilDay = Day + days - 1; r.SeizeBp = e.Bp; n++;
                        }
                        if (by.Army == null) RaiseArmy(by);
                        return by.Name + " blockades " + on.Name + " for " + days + " days (" + n + " routes; " + (e.Bp >= 10000 ? "nothing gets through" : "smugglers lose " + Pct(e.Bp) + " of cargoes") + ")";
                    }
                case "warFinance":
                    {
                        var n = NationById(e.Nation); n.WarFinance = e.Goal;
                        return n.Name + " pays for war by " + (e.Goal == "tax" ? "taxes (drawing on the towns' treasuries)" : e.Goal == "print" ? "printing money" : "borrowing (war loans from the bank)");
                    }
                case "warBonds":
                    {
                        var n = NationById(e.Nation); int days = e.Days > 0 ? e.Days : 180;
                        n.bondDriveLeft += e.Amount; n.bondDriveUntil = Day + days;
                        return n.Name + " launches a war bond drive for " + Money(e.Amount) + " over " + days + " days";
                    }
                case "default":
                    {
                        var n = NationById(e.Nation); Default(n, e.Bp);
                        return n.Name + " writes off " + Pct(e.Bp) + " of its debts";
                    }
            }
            throw new WorldValidationException(new[] { "Unknown war event '" + e.Type + "'." });
        }

        Town NearestTown(Nation from, Nation to)
        {
            Town best = null; int bestKm = int.MaxValue;
            var home = from.Army?.Home ?? (from.towns.Count > 0 ? from.towns[0] : null);
            if (home == null) return to.towns.FirstOrDefault();
            foreach (var t in to.towns) { int km = PathKm(home, t, null); if (km >= 0 && km < bestKm) { bestKm = km; best = t; } }
            return best ?? to.towns.FirstOrDefault();
        }

        /// <summary>A carrier running a blockade may lose its cargo to the blockading navy (moved to its army's stores).</summary>
        bool RunBlockade(Trader tr, Route r)
        {
            if (!r.Blockaded(Day) || !rng.Chance(r.SeizeBp)) return false;
            var a = RaiseArmy(r.BlockadedBy);
            long units = 0;
            for (int g = 0; g < goods.Count; g++) { long u = tr.Cargo[g]; if (u <= 0) continue; units += u; if (a != null) GoodsLedger.Move(tr.Cargo, a.Depot, g, u); else GoodsLedger.Consume(tr.Cargo, g, u); }
            AddNews("seized", tr.Location, r.BlockadedBy.Name + " seized " + units.ToString("N0") + " units carried by " + tr.Name + " (blockade).");
            return true;
        }
    }
}
