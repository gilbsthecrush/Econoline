using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Econoline
{
    /// <summary>
    /// A whole simulated economy. Build one with <see cref="Load"/> or <see cref="FromJson"/>, then call
    /// <see cref="StepDay"/> once per in-game day. Every coin has an owner and every unit of goods is tracked;
    /// the same JSON and seed always give the same <see cref="StateHash"/>.
    /// </summary>
    public sealed partial class World
    {
        readonly List<Good> goods = new List<Good>();
        readonly Dictionary<string, Good> goodById = new Dictionary<string, Good>();
        readonly Dictionary<string, Recipe> recipes = new Dictionary<string, Recipe>();
        readonly List<Town> towns = new List<Town>();
        readonly Dictionary<string, Town> townById = new Dictionary<string, Town>();
        readonly List<Route> routes = new List<Route>();
        readonly List<Trader> traders = new List<Trader>();
        readonly List<Holder> holders = new List<Holder>();
        readonly Rng rng;

        /// <summary>The definition this world was built from.</summary>
        public WorldDefinition Definition { get; }
        public SettingsDefinition Settings { get; }
        public string Name => Definition.Name;
        /// <summary>Days simulated so far (0 before the first step).</summary>
        public int Day { get; private set; }
        public Ledger Ledger { get; } = new Ledger();
        public GoodsLedger GoodsLedger { get; }
        public IReadOnlyList<Good> Goods => goods;
        public IReadOnlyList<Town> Towns => towns;
        public IReadOnlyList<Route> Routes => routes;
        public IReadOnlyList<Trader> Traders => traders;
        public IReadOnlyCollection<Recipe> Recipes => recipes.Values;
        readonly List<Nation> nations = new List<Nation>();
        /// <summary>All nations (empty when the world defines none).</summary>
        public IReadOnlyList<Nation> Nations => nations;
        /// <summary>Every trade leg made by traders since day 1.</summary>
        public List<TradeEvent> TradeLog { get; } = new List<TradeEvent>();
        /// <summary>When true (default false), <see cref="StepDay"/> appends a <see cref="DaySnapshot"/> to <see cref="History"/>.</summary>
        public bool KeepHistory { get; set; }
        public List<DaySnapshot> History { get; } = new List<DaySnapshot>();
        /// <summary>When true (default), a conservation fault throws <see cref="ConservationException"/>.</summary>
        public bool ThrowOnViolation { get; set; } = true;
        /// <summary>Null while money and goods balance; otherwise the first fault found.</summary>
        public string LastConservationError { get; private set; }
        long[] producedToday, consumedToday;

        public Good Good(string id) => goodById.TryGetValue(id, out var g) ? g : throw new KeyNotFoundException("Unknown good '" + id + "'");
        public Town Town(string id) => townById.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException("Unknown town '" + id + "'");

        // ---------------------------------------------------------------- construction

        /// <summary>Loads and validates a world file.</summary>
        public static World Load(string path, ulong? seed = null) => FromDefinition(WorldJson.Load(path), seed);

        /// <summary>Parses and validates world JSON.</summary>
        public static World FromJson(string json, ulong? seed = null) => FromDefinition(WorldJson.Parse(json), seed);

        /// <summary>Builds a world from an in-memory definition (validated first).</summary>
        public static World FromDefinition(WorldDefinition def, ulong? seed = null)
        {
            var errors = WorldJson.Validate(def);
            if (errors.Count > 0) throw new WorldValidationException(errors);
            return new World(def, seed ?? def.Seed);
        }

        World(WorldDefinition d, ulong seed)
        {
            Definition = d; Settings = d.Settings; rng = new Rng(seed);
            foreach (var gd in d.Goods) { var g = new Good(goods.Count, gd); goods.Add(g); goodById[g.Id] = g; }
            GoodsLedger = new GoodsLedger(goods.Count);
            producedToday = new long[goods.Count]; consumedToday = new long[goods.Count];
            foreach (var rd in d.Recipes ?? new List<RecipeDefinition>()) recipes[rd.Id] = new Recipe(rd, Good);
            ComputeTiers();

            var nationDefs = new List<NationDefinition>(d.Nations ?? new List<NationDefinition>());
            if (d.Nation != null) nationDefs.Add(d.Nation);
            foreach (var nd in nationDefs)
            {
                string id = string.IsNullOrEmpty(nd.Id) ? "nation" : nd.Id;
                var n = new Nation(nd, id, Ledger.Open("nation:" + id, AccountKind.Nation));
                Ledger.Issue(n.Treasury, nd.Treasury, "opening");
                nations.Add(n);
            }

            foreach (var td in d.Towns)
            {
                var t = new Town(td); towns.Add(t); townById[t.Id] = t;
                t.Nation = !string.IsNullOrEmpty(td.Nation) ? nations.First(n => n.Id == td.Nation) : (d.Nation != null ? nations.Last() : null);
                t.Nation?.towns.Add(t);
                var townNd = t.Nation == null ? null : nationDefs[nations.IndexOf(t.Nation)];
                t.Treasury = Ledger.Open(t.Id + ":treasury", AccountKind.Treasury); Ledger.Issue(t.Treasury, td.Treasury, "opening");
                foreach (var hd in td.Households)
                {
                    var h = new Household(t, hd, Ledger.Open(t.Id + ":" + hd.Id, AccountKind.Household), GoodsLedger.Open(t.Id + ":" + hd.Id));
                    h.needCarryMilli = new long[goods.Count]; h.wantCarry = new long[goods.Count];
                    var needDefs = hd.Needs ?? td.Needs ?? townNd?.Needs ?? d.Needs ?? new List<NeedDefinition>();
                    var wantDefs = hd.Wants ?? td.Wants ?? townNd?.Wants ?? d.Wants ?? new List<WantDefinition>();
                    h.Needs = ResolveNeeds(needDefs);
                    h.Wants = ResolveWants(wantDefs);
                    foreach (var nd in needDefs) h.needSubs.Add((nd.Substitutes ?? new List<SubstituteDefinition>()).Select(x => new KeyValuePair<Good, int>(Good(x.Good), x.UnitsMilli)).ToList());
                    h.wantLuxuryBp = wantDefs.Select(x => x.LuxuryBp).ToArray();
                    Ledger.Issue(h.Wallet, hd.Cash, "opening");
                    t.households.Add(h);
                }
                var md = td.Market ?? new MarketDefinition();
                var m = new Market(t, this, Ledger.Open(t.Id + ":till", AccountKind.Till), GoodsLedger.Open(t.Id + ":till"), md.Cash);
                Ledger.Issue(m.Till, md.Cash, "opening");
                foreach (var kv in md.Stock ?? new Dictionary<string, long>()) GoodsLedger.Seed(m.Stock, Good(kv.Key).Index, kv.Value);
                t.Market = m; m.Owner = OwnerAccount(t, md.Owner);
                foreach (var fd in td.Firms ?? new List<FirmDefinition>())
                {
                    var f = new Firm(t, fd, recipes[fd.Recipe], Ledger.Open(fd.Id, AccountKind.Firm), GoodsLedger.Open(fd.Id));
                    Ledger.Issue(f.Cash, fd.Cash, "opening");
                    f.Owner = OwnerAccount(t, fd.Owner);
                    t.firms.Add(f);
                }
            }
            foreach (var rd in d.Routes ?? new List<RouteDefinition>()) routes.Add(new Route(Town(rd.From), Town(rd.To), rd.DistanceKm));
            foreach (var trd in d.Traders ?? new List<TraderDefinition>())
            {
                var tr = new Trader(trd, Town(trd.Home), Ledger.Open("trader:" + trd.Id, AccountKind.Trader), GoodsLedger.Open("trader:" + trd.Id));
                Ledger.Issue(tr.Cash, trd.Cash, "opening"); tr.openingCash = trd.Cash;
                var parts = trd.Owner.Split(':'); tr.Owner = OwnerAccount(Town(parts[0]), parts[1]);
                traders.Add(tr);
            }
            SetupEconomy(d);
            foreach (var t in towns) SeedMarket(t);
            Check();
        }

        List<KeyValuePair<Good, int>> ResolveNeeds(List<NeedDefinition> list)
        {
            var r = new List<KeyValuePair<Good, int>>();
            foreach (var n in list ?? new List<NeedDefinition>()) r.Add(new KeyValuePair<Good, int>(Good(n.Good), n.PerHeadMilli));
            return r;
        }

        List<KeyValuePair<Good, int>> ResolveWants(List<WantDefinition> list)
        {
            var r = new List<KeyValuePair<Good, int>>();
            foreach (var w in list ?? new List<WantDefinition>()) r.Add(new KeyValuePair<Good, int>(Good(w.Good), w.Weight));
            return r;
        }

        Account OwnerAccount(Town t, string owner)
            => owner == "town" || string.IsNullOrEmpty(owner) ? t.Treasury : t.households.First(h => h.Id == owner).Wallet;

        void ComputeTiers()
        {
            var producers = new Dictionary<Good, List<Recipe>>();
            foreach (var r in recipes.Values) foreach (var o in r.Outputs) { if (!producers.TryGetValue(o.Key, out var l)) producers[o.Key] = l = new List<Recipe>(); l.Add(r); }
            var memo = new Dictionary<Recipe, int>();
            int Tier(Recipe r, int depth)
            {
                if (memo.TryGetValue(r, out int v)) return v;
                if (depth > 32) return 0; // cycle guard
                int t = 0;
                foreach (var i in r.Inputs) if (producers.TryGetValue(i.Key, out var ps)) foreach (var p in ps) if (p != r) t = Math.Max(t, Tier(p, depth + 1) + 1);
                memo[r] = t; return t;
            }
            foreach (var r in recipes.Values) r.Tier = Tier(r, 0);
        }

        void SeedMarket(Town t)
        {
            var m = t.Market; int cover = Settings.TargetCoverDays;
            foreach (var g in goods)
            {
                long need = 0;
                foreach (var h in t.households) foreach (var n in h.Needs) if (n.Key == g) need += (long)h.Population * n.Value / 1000;
                m.floor[g.Index] = Math.Max(1, need * Math.Max(1, cover / 2));
                long stock = m.Stock[g.Index];
                m.target[g.Index] = Math.Max(m.floor[g.Index], stock);
                m.salesEmaMilli[g.Index] = Math.Max(need * 1000, m.target[g.Index] * 1000 / cover);
            }
            foreach (var h in t.households) h.incomeEma = 0;
        }

        // ---------------------------------------------------------------- outside actors (players)

        /// <summary>
        /// Opens a cash-and-goods account for a player or other outside actor. Any opening cash is newly
        /// issued money and is logged in <see cref="Ledger.IssueLog"/>.
        /// </summary>
        public Holder OpenHolder(string id, long openingCash = 0)
        {
            var h = new Holder(Ledger.Open("player:" + id, AccountKind.Player), GoodsLedger.Open("player:" + id));
            Ledger.Issue(h.Account, openingCash, "player opening");
            holders.Add(h); return h;
        }

        /// <summary>Buys goods from a town market at retail plus sales tax. Real money leaves the buyer; real goods leave the till.</summary>
        public TradeReceipt Buy(string town, string good, long qty, Holder buyer)
        {
            var t = Town(town); var g = Good(good); var m = t.Market;
            long price = m.Price(g, PriceKind.Retail);
            long unitTax = price * t.SalesTaxBp / 10000;
            long n = Math.Min(Math.Max(0, qty), m.Stock[g.Index]);
            if (price + unitTax > 0) n = Math.Min(n, buyer.Account.Balance / (price + unitTax));
            if (n <= 0) return new TradeReceipt { Note = m.Stock[g.Index] <= 0 ? "out of stock" : "cannot afford" };
            Ledger.Transfer(buyer.Account, m.Till, n * price, "player buy");
            PayTax(t, buyer.Account, n * unitTax, "sales tax");
            GoodsLedger.Move(m.Stock, buyer.Goods, g.Index, n);
            m.soldToday[g.Index] += n;
            return new TradeReceipt { Quantity = n, UnitPrice = price, Tax = n * unitTax, Total = n * (price + unitTax), Note = n < qty ? "partly filled" : null };
        }

        /// <summary>Sells goods to a town market at its bid. The till pays only with cash it actually has.</summary>
        public TradeReceipt Sell(string town, string good, long qty, Holder seller)
        {
            var t = Town(town); var g = Good(good); var m = t.Market;
            long price = m.Price(g, PriceKind.Bid);
            long n = Math.Min(Math.Max(0, qty), seller.Goods[g.Index]);
            if (price > 0) n = Math.Min(n, m.Till.Balance / price);
            if (n <= 0) return new TradeReceipt { Note = "market cannot pay" };
            Ledger.Transfer(m.Till, seller.Account, n * price, "player sell");
            GoodsLedger.Move(seller.Goods, m.Stock, g.Index, n);
            m.boughtToday[g.Index] += n; m.purchasesToday += n * price;
            return new TradeReceipt { Quantity = n, UnitPrice = price, Total = n * price, Note = n < qty ? "partly filled" : null };
        }

        /// <summary>Moves cash between any two accounts (e.g. a quest reward paid by a town treasury).</summary>
        public void Pay(Account from, Account to, long amount, string memo) => Ledger.Transfer(from, to, amount, memo);

        // ---------------------------------------------------------------- running

        /// <summary>Runs <paramref name="days"/> daily steps.</summary>
        public void Run(int days) { for (int i = 0; i < days; i++) StepDay(); }

        /// <summary>
        /// Advances one day. Order: prices → public service → firm plans → labour split → production (raw tiers first)
        /// → traders → households → market review → weekly reviews (wages, dividends, rebates, grants) → conservation check.
        /// </summary>
        public void StepDay()
        {
            Day++;
            Ledger.ResetFlows();
            ApplyScheduledEvents();
            Array.Clear(producedToday, 0, producedToday.Length); Array.Clear(consumedToday, 0, consumedToday.Length);
            foreach (var t in towns) BeginDay(t);
            foreach (var t in towns) PublicService(t);
            foreach (var t in towns) PlanFirms(t);
            foreach (var t in towns) Produce(t);
            foreach (var tr in traders) StepTrader(tr);
            foreach (var t in towns) Households(t);
            Spoil();
            foreach (var t in towns) ReviewMarket(t);
            ServiceLoans();
            Depreciate();
            GrowTechnology();
            if (Day % Math.Max(1, Settings.PayoutDays) == 0) Payouts();
            if (Day % Settings.ReviewDays == 0) Reviews();
            Check();
            if (KeepHistory) History.Add(Snapshot());
        }

        void BeginDay(Town t)
        {
            var m = t.Market;
            Array.Clear(m.soldToday, 0, m.soldToday.Length); Array.Clear(m.boughtToday, 0, m.boughtToday.Length); Array.Clear(m.lostToday, 0, m.lostToday.Length); m.purchasesToday = 0;
            t.labourLeft = (long)t.Workforce * Settings.WorkMinutesPerDay;
            t.employedMinutes = 0; t.wantedMinutes = 0; t.publicMinutes = 0; t.publicWanted = 0; t.taxToday = 0; t.publicPayToday = 0; t.serviceMinutes = 0;
            foreach (var h in t.households) { h.incomeToday = 0; h.spentToday = 0; h.NeedUnitsToday = 0; h.UnmetUnitsToday = 0; h.DiscretionaryToday = 0; }
            foreach (var f in t.firms) { f.BatchesToday = 0; f.OutputToday = 0; f.MinutesToday = 0; f.RevenueToday = 0; f.CostToday = 0; f.interestToday = 0; }
        }

        // ---------------------------------------------------------------- labour and taxes

        long WageFor(Town t, long minutes) => minutes * t.Wage / 60;

        /// <summary>Pays gross wages for worked minutes: income tax to the treasury, the rest split across cohorts by workforce.</summary>
        void PayLabour(Town t, Account payer, long gross, long minutes)
        {
            if (gross <= 0) { t.employedMinutes += minutes; return; }
            long tax = gross * t.IncomeTaxBp / 10000;
            PayTax(t, payer, tax, "income tax");
            long net = gross - tax;
            int wf = t.Workforce; long left = net;
            for (int i = 0; i < t.households.Count; i++)
            {
                var h = t.households[i];
                long share = i == t.households.Count - 1 ? left : (wf <= 0 ? 0 : net * h.Workforce / wf);
                share = Math.Min(share, left);
                Ledger.Transfer(payer, h.Wallet, share, "wage"); h.incomeToday += share; left -= share;
            }
            t.employedMinutes += minutes;
        }

        void PayTax(Town t, Account payer, long amount, string memo)
        {
            if (amount <= 0) return;
            long national = t.Nation == null ? 0 : amount * t.Nation.TaxShareBp / 10000;
            Ledger.Transfer(payer, t.Treasury, amount - national, memo);
            if (national > 0) Ledger.Transfer(payer, t.Nation.Treasury, national, memo);
            t.taxToday += amount;
        }

        void PublicService(Town t)
        {
            long want = (long)t.Population * t.PublicMinutesPerHead;
            t.publicWanted = want;
            long perMinute = Math.Max(1, t.Wage);
            long affordable = t.Treasury.Balance * 60 / perMinute;
            long minutes = Math.Min(want, Math.Min(affordable, t.labourLeft));
            if (minutes <= 0) return;
            long gross = WageFor(t, minutes);
            t.labourLeft -= minutes; t.publicMinutes = minutes; t.publicPayToday = gross;
            PayLabour(t, t.Treasury, gross, minutes);
        }

        // ---------------------------------------------------------------- firms

        long BatchCost(Firm f)
        {
            var m = f.Town.Market; long c = WageFor(f.Town, f.Recipe.Minutes);
            foreach (var i in f.Recipe.Inputs) c += m.Price(i.Key, PriceKind.Wholesale) * i.Value;
            return c;
        }

        long BatchRevenue(Firm f)
        {
            var m = f.Town.Market; long r = 0;
            foreach (var o in f.Recipe.Outputs) r += m.Price(o.Key, PriceKind.Bid) * o.Value;
            return r * OutputBp(f) / 10000;
        }

        void PlanFirms(Town t)
        {
            var m = t.Market;
            // demand per main output: restore the till to target after tomorrow's expected sales
            var groups = new Dictionary<Good, List<Firm>>();
            foreach (var f in t.firms) { if (!groups.TryGetValue(f.Recipe.MainOutput, out var l)) groups[f.Recipe.MainOutput] = l = new List<Firm>(); l.Add(f); }
            foreach (var kv in groups)
            {
                var g = kv.Key; long pending = 0; foreach (var f in kv.Value) pending += f.Stock[g.Index];
                long desired = Math.Max(0, m.target[g.Index] + m.salesEmaMilli[g.Index] / 1000 - m.Stock[g.Index] - pending);
                // competition: half of demand is shared by capacity (loyal customers), the other half goes to the
                // cheapest producers per unit (best equipped) first; ties go to the older firm
                var order = kv.Value.OrderBy(f => BatchCost(f) * 10000 / Math.Max(1, (long)f.Recipe.Outputs[0].Value * OutputBp(f))).ThenBy(f => t.firms.IndexOf(f)).ToList();
                long capTotal = 0; foreach (var f in order) capTotal += Capacity(f);
                var units = new Dictionary<Firm, long>();
                long shared = desired / 2, left = desired - shared;
                foreach (var f in order) units[f] = capTotal <= 0 ? 0 : shared * Capacity(f) / capTotal;
                foreach (var f in order)
                {
                    int pb = Math.Max(1, (int)((long)f.Recipe.Outputs[0].Value * OutputBp(f) / 10000));
                    long room = Math.Max(0, Capacity(f) * pb - units[f]), take = Math.Min(room, left);
                    units[f] += take; left -= take;
                }
                foreach (var f in order)
                {
                    int perBatch = Math.Max(1, (int)((long)f.Recipe.Outputs[0].Value * OutputBp(f) / 10000));
                    long b = Math.Min(Capacity(f), (units[f] + perBatch - 1) / perBatch);
                    long cost = BatchCost(f), rev = BatchRevenue(f);
                    if (rev * (10000 - Settings.FirmMinMarginBp) / 10000 < cost) b = 0;           // profit
                    if (cost > 0) b = Math.Min(b, f.Cash.Balance / cost);                          // funds
                    long wantInputs = b;
                    foreach (var i in f.Recipe.Inputs) b = Math.Min(b, (m.Stock[i.Key.Index] + f.Stock[i.Key.Index]) / i.Value); // inputs on hand or in the till
                    // inputs the firm could not get still count as demand, so the till raises its target and price
                    if (b < wantInputs) foreach (var i in f.Recipe.Inputs) m.lostToday[i.Key.Index] += (wantInputs - b) * i.Value;
                    f.plannedBatches = Math.Max(0, b);
                    f.wantedMinutes = f.plannedBatches * f.Recipe.Minutes;
                }
            }
            // labour: share what is left after public service pro rata to wanted minutes
            long wanted = 0; foreach (var f in t.firms) wanted += f.wantedMinutes;
            t.wantedMinutes = wanted + t.publicWanted;
            foreach (var f in t.firms)
                f.grantedMinutes = wanted <= t.labourLeft ? f.wantedMinutes : (wanted == 0 ? 0 : f.wantedMinutes * t.labourLeft / wanted);
        }

        long Capacity(Firm f) => Math.Max(0, (long)f.MaxWorkers * Settings.WorkMinutesPerDay / f.Recipe.Minutes);

        void Produce(Town t)
        {
            var m = t.Market;
            foreach (var f in t.firms.OrderBy(x => x.Recipe.Tier).ThenBy(x => t.firms.IndexOf(x)))
            {
                long b = f.grantedMinutes / f.Recipe.Minutes;
                long wage = WageFor(t, f.Recipe.Minutes);
                // re-check inputs and cash at today's prices now that lower tiers have sold
                long inputCost = 0;
                foreach (var i in f.Recipe.Inputs)
                {
                    long have = f.Stock[i.Key.Index] + m.Stock[i.Key.Index];
                    b = Math.Min(b, have / i.Value);
                    inputCost += m.Price(i.Key, PriceKind.Wholesale) * i.Value;
                }
                if (inputCost + wage > 0) b = Math.Min(b, f.Cash.Balance / (inputCost + wage));
                if (b > 0)
                {
                    long spent = 0;
                    foreach (var i in f.Recipe.Inputs)
                    {
                        long need = b * i.Value, own = Math.Min(need, f.Stock[i.Key.Index]), buy = need - own;
                        if (buy > 0)
                        {
                            long price = m.Price(i.Key, PriceKind.Wholesale);
                            Ledger.Transfer(f.Cash, m.Till, buy * price, "input");
                            GoodsLedger.Move(m.Stock, f.Stock, i.Key.Index, buy);
                            m.soldToday[i.Key.Index] += buy; spent += buy * price;
                        }
                        GoodsLedger.Consume(f.Stock, i.Key.Index, need); consumedToday[i.Key.Index] += need;
                    }
                    long minutes = b * f.Recipe.Minutes, gross = WageFor(t, minutes);
                    gross = Math.Min(gross, f.Cash.Balance);
                    PayLabour(t, f.Cash, gross, minutes);
                    t.labourLeft -= minutes;
                    spent += gross;
                    int yieldBp = (int)((long)YieldBp(f.Recipe) * ShockBp(f.Recipe, t) / 10000 * OutputBp(f) / 10000);
                    foreach (var o in f.Recipe.Outputs)
                    {
                        long q = b * o.Value * yieldBp / 10000;
                        GoodsLedger.Produce(f.Stock, o.Key.Index, q); producedToday[o.Key.Index] += q;
                        if (o.Key == f.Recipe.MainOutput) f.OutputToday += q;
                    }
                    f.BatchesToday = b; f.MinutesToday = minutes; f.CostToday = spent;
                }
                // offer everything the firm holds of its outputs to the till
                foreach (var o in f.Recipe.Outputs)
                {
                    int g = o.Key.Index; long price = m.Price(o.Key, PriceKind.Bid);
                    long n = Math.Min(f.Stock[g], m.Room(o.Key));
                    if (price > 0) n = Math.Min(n, m.Till.Balance / price);
                    if (n <= 0) continue;
                    Ledger.Transfer(m.Till, f.Cash, n * price, "output");
                    GoodsLedger.Move(f.Stock, m.Stock, g, n);
                    m.boughtToday[g] += n; m.purchasesToday += n * price; f.RevenueToday += n * price;
                }
            }
        }

        int YieldBp(Recipe r)
        {
            int bp = 10000;
            if (r.SeasonalityBp > 0)
            {
                // triangle wave over a 360-day year: +amp at PeakDay, -amp half a year later (pure integers)
                int d = ((Day - r.PeakDay) % 360 + 360) % 360, dist = Math.Min(d, 360 - d); // 0..180
                bp += r.SeasonalityBp - 2 * r.SeasonalityBp * dist / 180;
            }
            if (r.YieldVarianceBp > 0) bp += rng.Range(-r.YieldVarianceBp, r.YieldVarianceBp);
            return Math.Max(0, bp);
        }

        // ---------------------------------------------------------------- traders

        void StepTrader(Trader tr)
        {
            if (tr.DaysLeft > 0)
            {
                tr.DaysLeft--;
                if (tr.DaysLeft > 0) return;
                tr.Location = tr.Destination; tr.Destination = null;
            }
            var here = tr.Location; var m = here.Market;
            // sell any cargo
            bool holding = false;
            foreach (var g in goods)
            {
                long have = tr.Cargo[g.Index]; if (have <= 0) continue;
                long price = m.Price(g, PriceKind.Bid);
                long n = tr.stuckDays >= 5 ? have : Math.Min(have, m.Room(g));
                if (price > 0) n = Math.Min(n, m.Till.Balance / price);
                if (n > 0)
                {
                    Ledger.Transfer(m.Till, tr.Cash, n * price, "trade sale");
                    GoodsLedger.Move(tr.Cargo, m.Stock, g.Index, n);
                    m.boughtToday[g.Index] += n; m.purchasesToday += n * price;
                    if (CrossBorder(tr.cargoNation, here) && here.Nation.TariffBp > 0)
                    {
                        long tariff = Math.Min(tr.Cash.Balance, n * price * here.Nation.TariffBp / 10000);
                        Ledger.Transfer(tr.Cash, here.Treasury, tariff, "tariff");
                        here.taxToday += tariff; here.Nation.TariffsCollected += tariff;
                    }
                    TradeLog.Add(new TradeEvent { Day = Day, Trader = tr.Id, Town = here.Id, Good = g.Id, Action = "sell", Quantity = n, UnitPrice = price, Total = n * price });
                }
                if (tr.Cargo[g.Index] > 0) holding = true;
            }
            if (holding)
            {
                tr.stuckDays++;
                // a week without a buyer: carry the cargo to the neighbouring market that will pay most for it
                if (tr.stuckDays >= 7)
                {
                    Route go = null; long bestValue = 0;
                    foreach (var r in routes)
                    {
                        var dest = r.Other(here); if (dest == null || r.ClosedUntilDay >= Day) continue;
                        long value = 0;
                        foreach (var g in goods) if (tr.Cargo[g.Index] > 0) value += Math.Min(tr.Cargo[g.Index] * dest.Market.Price(g, PriceKind.Bid), dest.Market.Till.Balance);
                        if (value > bestValue) { bestValue = value; go = r; }
                    }
                    if (go != null)
                    {
                        tr.Destination = go.Other(here); tr.DaysLeft = Math.Max(1, (go.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
                        tr.stuckDays = 0;
                        TradeLog.Add(new TradeEvent { Day = Day, Trader = tr.Id, Town = here.Id, Good = "", Action = "reroute", Destination = tr.Destination.Id });
                    }
                }
                return;
            }
            tr.stuckDays = 0;

            // choose the most profitable load from here; if there is none, ride empty to the neighbour with the best load
            long bestProfit = BestLoad(tr, here, out var best, out var bestGood, out long bestQty);
            if (best == null)
            {
                Route move = null; long moveScore = 0;
                foreach (var r in routes)
                {
                    var o = r.Other(here); if (o == null || r.ClosedUntilDay >= Day) continue;
                    long gain = BestLoad(tr, o, out var r2, out _, out _);
                    long days = (r.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay + 1;
                    if (r2 != null && gain / days > moveScore) { move = r; moveScore = gain / days; }
                }
                if (move == null) return;
                tr.Destination = move.Other(here);
                tr.DaysLeft = Math.Max(1, (move.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
                TradeLog.Add(new TradeEvent { Day = Day, Trader = tr.Id, Town = here.Id, Good = "", Action = "travel empty", Destination = tr.Destination.Id });
                return;
            }
            var to = best.Other(here);
            long p = m.Price(bestGood, PriceKind.Wholesale);
            Ledger.Transfer(tr.Cash, m.Till, bestQty * p, "trade purchase");
            GoodsLedger.Move(m.Stock, tr.Cargo, bestGood.Index, bestQty);
            tr.cargoNation = here.Nation;
            m.soldToday[bestGood.Index] += bestQty;
            long hm = bestQty * best.DistanceKm * Settings.HaulMinutesPer100UnitKm / 100;
            here.labourLeft -= hm;
            PayLabour(here, tr.Cash, Math.Min(tr.Cash.Balance, WageFor(here, hm)), hm);
            TradeLog.Add(new TradeEvent { Day = Day, Trader = tr.Id, Town = here.Id, Good = bestGood.Id, Action = "buy", Quantity = bestQty, UnitPrice = p, Total = bestQty * p, Destination = to.Id });
            tr.Destination = to;
            tr.DaysLeft = Math.Max(1, (best.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
        }

        static bool CrossBorder(Nation origin, Town dest) => origin != null && dest.Nation != null && origin != dest.Nation;

        /// <summary>Best single-good load a trader could buy in <paramref name="from"/> and sell next door. Returns the expected profit.</summary>
        long BestLoad(Trader tr, Town from, out Route best, out Good bestGood, out long bestQty)
        {
            best = null; bestGood = null; bestQty = 0; long bestProfit = 0; var m = from.Market;
            foreach (var r in routes)
            {
                var dest = r.Other(from); if (dest == null || r.ClosedUntilDay >= Day) continue;
                var dm = dest.Market;
                long haulMinutes = (long)r.DistanceKm * Settings.HaulMinutesPer100UnitKm / 100;
                long haulPerUnit = Math.Max(1, (long)r.DistanceKm * Settings.HaulMinutesPer100UnitKm * from.Wage / 6000);
                foreach (var g in goods)
                {
                    long buy = m.Price(g, PriceKind.Wholesale), sell = dm.Price(g, PriceKind.Bid);
                    long tariff = CrossBorder(from.Nation, dest) ? sell * dest.Nation.TariffBp / 10000 : 0;
                    int tripDays = Math.Max(1, (r.DistanceKm + tr.SpeedKmPerDay - 1) / tr.SpeedKmPerDay);
                    long rot = sell * g.SpoilPerDayBp * tripDays / 10000; // expected loss to spoilage on the way
                    long unit = sell - buy - haulPerUnit - tariff - rot;
                    if (unit <= 0 || unit * 10000 < (buy + haulPerUnit) * Settings.TraderMinMarginBp) continue;
                    long spare = m.Stock[g.Index] - m.target[g.Index] / 2; // exporters may draw the till down to half its target
                    long room = dm.target[g.Index] + dm.salesEmaMilli[g.Index] / 1000 - dm.Stock[g.Index];
                    long qty = Math.Min(tr.Capacity, Math.Min(spare, room));
                    qty = Math.Min(qty, dm.Till.Balance / 2 / Math.Max(1, sell)); // no point hauling more than the buyer can pay for
                    qty = Math.Min(qty, tr.Cash.Balance / Math.Max(1, buy + haulPerUnit));
                    if (haulMinutes > 0) qty = Math.Min(qty, from.labourLeft / haulMinutes);
                    if (qty <= 0) continue;
                    long profit = qty * unit;
                    if (profit > bestProfit) { best = r; bestGood = g; bestQty = qty; bestProfit = profit; }
                }
            }
            return bestProfit;
        }

        // ---------------------------------------------------------------- households

        long WithTax(Town t, long price) => price + price * t.SalesTaxBp / 10000;

        void RetailSale(Household h, Good g, long n)
        {
            var t = h.Town; var m = t.Market;
            long price = m.Price(g, PriceKind.Retail), tax = price * t.SalesTaxBp / 10000;
            Ledger.Transfer(h.Wallet, m.Till, n * price, "retail");
            PayTax(t, h.Wallet, n * tax, "sales tax");
            GoodsLedger.Move(m.Stock, h.Pantry, g.Index, n);
            GoodsLedger.Consume(h.Pantry, g.Index, n); consumedToday[g.Index] += n;
            m.soldToday[g.Index] += n; h.spentToday += n * (price + tax);
        }

        void Households(Town t)
        {
            var m = t.Market; var s = Settings;
            // essentials: every stratum's need, rationed pro rata when the till runs short
            var needGoods = new List<Good>();
            foreach (var h in t.households) foreach (var n in h.Needs) if (!needGoods.Contains(n.Key)) needGoods.Add(n.Key);
            needGoods.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach (var g in needGoods)
            {
                var want = new long[t.households.Count]; long total = 0;
                for (int i = 0; i < t.households.Count; i++)
                {
                    var h = t.households[i];
                    int per = 0; foreach (var n in h.Needs) if (n.Key == g) per += n.Value;
                    if (per == 0) continue;
                    long milli = (long)h.Population * per + h.needCarryMilli[g.Index];
                    long units = milli / 1000; h.needCarryMilli[g.Index] = milli % 1000;
                    h.NeedUnitsToday += units;
                    want[i] = units; total += units;
                }
                if (total == 0) continue;
                // candidates: the need itself, then substitutes that are at least 10% cheaper per unit of need
                var cands = new List<KeyValuePair<Good, int>> { new KeyValuePair<Good, int>(g, 1000) };
                foreach (var h in t.households)
                    for (int k = 0; k < h.Needs.Count; k++)
                        if (h.Needs[k].Key == g) foreach (var sub in h.needSubs[k]) if (!cands.Any(c => c.Key == sub.Key)) cands.Add(sub);
                long baseCost = WithTax(t, m.Price(g, PriceKind.Retail)) * 1000;
                cands = cands.OrderBy(c => c.Key == g ? baseCost : WithTax(t, m.Price(c.Key, PriceKind.Retail)) * c.Value * 11 / 10).ThenBy(c => c.Key.Index).ToList();
                var remaining = (long[])want.Clone();
                foreach (var c in cands)
                {
                    var cg = c.Key;
                    // goods units each stratum would take from this candidate (only strata that accept it)
                    var take = new long[t.households.Count]; long sum = 0;
                    for (int i = 0; i < t.households.Count; i++)
                    {
                        if (remaining[i] <= 0) continue;
                        int factor = FactorFor(t.households[i], g, cg);
                        if (factor <= 0) continue;
                        take[i] = (remaining[i] * factor + 999) / 1000; sum += take[i];
                    }
                    if (sum == 0) continue;
                    long stock = m.Stock[cg.Index];
                    for (int i = 0; i < t.households.Count; i++)
                    {
                        if (take[i] == 0) continue;
                        var h = t.households[i];
                        long unit = WithTax(t, m.Price(cg, PriceKind.Retail));
                        long get = sum <= stock ? take[i] : take[i] * stock / sum;
                        get = Math.Min(get, unit <= 0 ? get : h.Wallet.Balance / unit);
                        get = Math.Min(get, m.Stock[cg.Index]);
                        if (get <= 0) continue;
                        RetailSale(h, cg, get);
                        int factor = FactorFor(h, g, cg);
                        remaining[i] = Math.Max(0, remaining[i] - get * 1000 / factor);
                    }
                }
                for (int i = 0; i < t.households.Count; i++)
                {
                    if (want[i] == 0) continue;
                    t.households[i].UnmetUnitsToday += remaining[i];
                    if (m.Stock[g.Index] <= remaining[i]) m.lostToday[g.Index] += remaining[i]; // the shelf ran out
                }
            }
            foreach (var h in t.households) { h.periodNeed += h.NeedUnitsToday; h.periodUnmet += h.UnmetUnitsToday; }
            // discretionary envelope: alpha of surplus income plus lambda of wealth above the savings buffer
            foreach (var h in t.households)
            {
                long provision = Provision(h);
                long w = h.Wallet.Balance, buffer = provision * s.SavingsDays;
                // deposits count as wealth: the bank pays them out on payday when the wallet runs low
                long surplusIncome = Math.Max(0, h.incomeEma - provision), excess = Math.Max(0, w + h.Deposit - buffer);
                decimal ramp = provision <= 0 ? 1m : Math.Min(1m, Math.Max(0m, (decimal)(w - provision) / (2m * provision)));
                decimal d0 = ramp * ((decimal)surplusIncome * s.AlphaBp / 10000 + (decimal)excess * s.LambdaBp / 10000) * h.TasteBp / 10000;
                long envelope = Math.Max(0, Math.Min((long)d0, w - provision));
                h.DiscretionaryToday = envelope;
                // services: part of the envelope hires local labour directly (cooks, carters, entertainers) - real minutes from the labour pool
                long serviceBudget = envelope * s.ServicesShareBp / 10000;
                if (serviceBudget > 0 && t.Wage > 0)
                {
                    long minutes = Math.Min(serviceBudget * 60 / t.Wage, t.labourLeft);
                    long pay = Math.Min(WageFor(t, minutes), h.Wallet.Balance);
                    if (minutes > 0 && pay > 0)
                    {
                        t.labourLeft -= minutes; t.serviceMinutes += minutes;
                        PayLabour(t, h.Wallet, pay, minutes);
                        h.spentToday += pay; envelope -= pay;
                    }
                }
                if (envelope <= 0 || h.Wants.Count == 0) continue;
                // Engel's law: luxuries take a bigger share of a richer stratum's spending, staples of a poorer one's
                long townCash = 0; foreach (var o in t.households) townCash += o.Wallet.Balance;
                long avgCph = Math.Max(1, townCash / Math.Max(1, t.Population));
                long richBp = Math.Max(-9000, Math.Min(30000, h.CashPerHead * 10000 / avgCph - 10000));
                var eff = new long[h.Wants.Count]; long weights = 0;
                for (int k = 0; k < h.Wants.Count; k++)
                {
                    int lux = k < h.wantLuxuryBp.Length ? h.wantLuxuryBp[k] : 0;
                    eff[k] = Math.Max(0, (long)h.Wants[k].Value * (100000000L + (long)lux * richBp) / 10000);
                    weights += eff[k];
                }
                if (weights <= 0) continue;
                for (int k = 0; k < h.Wants.Count; k++)
                {
                    var x = h.Wants[k];
                    var g = x.Key; long unit = WithTax(t, m.Price(g, PriceKind.Retail));
                    long budget = h.wantCarry[g.Index] + envelope * eff[k] / weights;
                    long n = Math.Min(budget / Math.Max(1, unit), m.Stock[g.Index]);
                    n = Math.Min(n, h.Wallet.Balance / Math.Max(1, unit));
                    if (n > 0) RetailSale(h, g, n);
                    long couldAfford = Math.Min(budget / Math.Max(1, unit), h.Wallet.Balance / Math.Max(1, unit) + n);
                    if (couldAfford > n) m.lostToday[g.Index] += couldAfford - n; // shelf was empty
                    // remember a little unspent intent so dear goods are bought every few days, never more than three units' worth
                    h.wantCarry[g.Index] = Math.Min(3 * unit, Math.Max(0, budget - n * unit));
                }
            }
            foreach (var h in t.households) { h.incomeEma += (h.incomeToday - h.incomeEma) / 7; h.spendEma += (h.spentToday - h.spendEma) / 14; }
        }

        /// <summary>Thousandths of <paramref name="cand"/> that fill one unit of need <paramref name="need"/> for this stratum (0 = not accepted).</summary>
        static int FactorFor(Household h, Good need, Good cand)
        {
            if (cand == need) return 1000;
            for (int k = 0; k < h.Needs.Count; k++)
                if (h.Needs[k].Key == need) foreach (var s in h.needSubs[k]) if (s.Key == cand) return s.Value;
            return 0;
        }

        /// <summary>Today's cost of a stratum's essential basket at retail plus tax.</summary>
        long Provision(Household h)
        {
            long p = 0;
            // budgeted at today's price, but never above twice the good's base price: a spike makes people buy less, not hoard for it
            foreach (var n in h.Needs) p += WithTax(h.Town, Math.Min(h.Town.Market.Price(n.Key, PriceKind.Retail), 2 * n.Key.BasePrice)) * h.Population * n.Value / 1000;
            return p;
        }

        // ---------------------------------------------------------------- market review

        void ReviewMarket(Town t)
        {
            var m = t.Market; var s = Settings;
            foreach (var g in goods)
            {
                int i = g.Index;
                m.salesEmaMilli[i] += ((m.soldToday[i] + m.lostToday[i]) * 1000 - m.salesEmaMilli[i]) / s.SalesTrendDays;
                m.coverSumBp[i] += Math.Min(30000, m.Stock[i] * 10000 / Math.Max(1, m.target[i]));
                long raw = Math.Max(m.floor[i], (m.salesEmaMilli[i] * s.TargetCoverDays + 999) / 1000);
                long old = Math.Max(1, m.target[i]);
                long low = old * (10000 - s.TargetStepBp) / 10000, high = Math.Max(old + 1, old * (10000 + s.TargetStepBp) / 10000);
                m.target[i] = Math.Max(1, Math.Max(low, Math.Min(high, raw)));
            }
            m.purchasesEma += (m.purchasesToday - m.purchasesEma) / 7;
            foreach (var f in t.firms)
            {
                f.costEma += (f.CostToday - f.costEma) / 7;
                long profit = f.RevenueToday - f.CostToday - f.interestToday;
                f.profitEma += (profit - f.profitEma) / 14;
                f.periodProfit += profit; f.periodBatches += f.BatchesToday; f.periodCapacity += Capacity(f);
            }
            t.periodEmployed += t.employedMinutes; t.periodWanted += t.wantedMinutes + 0; t.periodSupply += (long)t.Workforce * s.WorkMinutesPerDay;
            t.periodPublicPay += t.publicPayToday;
        }

        // ---------------------------------------------------------------- weekly review

        void Reviews()
        {
            var s = Settings; int days = s.ReviewDays;
            var covers = new Dictionary<Town, long[]>();
            foreach (var t in towns)
            {
                var cv = new long[goods.Count]; for (int gi = 0; gi < goods.Count; gi++) cv[gi] = t.Market.coverSumBp[gi] / days; covers[t] = cv;
                // single wage authority per town: unemployment pulls the wage down, unfilled vacancies push it up
                long supply = Math.Max(1, t.periodSupply);
                long unemploymentBp = Math.Max(0, (supply - t.periodEmployed) * 10000 / supply);
                long vacancyBp = Math.Max(0, (t.periodWanted - t.periodEmployed) * 10000 / supply);
                if ((vacancyBp > 100 && unemploymentBp < s.TargetUnemploymentBp) || unemploymentBp < s.TargetUnemploymentBp / 2) t.Wage = t.Wage + Math.Max(1, t.Wage * s.WageStepBp / 10000);
                else if (unemploymentBp > s.TargetUnemploymentBp * 2) t.Wage = Math.Max(t.MinWage, t.Wage - Math.Max(1, t.Wage * s.WageStepBp / 10000));
                t.UnemploymentBp = (int)unemploymentBp;
                // reference prices drift: a till that stays short raises its anchor, one that stays glutted lowers it
                var mk = t.Market;
                foreach (var g in goods)
                {
                    int i = g.Index; long cover = mk.coverSumBp[i] / days; mk.coverSumBp[i] = 0;
                    if (mk.salesEmaMilli[i] < 1000) continue;
                    long step = Math.Max(1, mk.refPrice[i] * s.PriceDriftBp / 10000);
                    if (cover < 7000) mk.refPrice[i] += step; else if (cover > 13000) mk.refPrice[i] -= step;
                    mk.refPrice[i] = Math.Max(Math.Max(1, g.BasePrice / 4), Math.Min(g.BasePrice * 4, mk.refPrice[i]));
                }
                t.publicPayEma = t.periodPublicPay / days;
                t.periodEmployed = t.periodWanted = t.periodSupply = t.periodPublicPay = 0;
            }
            if (s.PopulationDynamics)
            {
                foreach (var t in towns) BirthsAndDeaths(t, days);
                Migration();
                foreach (var t in towns) Mobility(t);
            }
            foreach (var t in towns) HungerNews(t);
            if (s.FirmDynamics) foreach (var t in towns) FirmLifecycle(t, covers[t]);
            else foreach (var t in towns) foreach (var f in t.firms) f.periodBatches = f.periodCapacity = f.periodProfit = 0;
            foreach (var t in towns) foreach (var h in t.households) { h.periodNeed = 0; h.periodUnmet = 0; }
        }

        void Payouts()
        {
            var s = Settings;
            foreach (var t in towns)
            {
                // firms pay profit above their reserve to their owners, or are topped up by them when short
                foreach (var f in t.firms)
                {
                    long reserve = FirmReserve(f);
                    long surplus = f.Cash.Balance - reserve;
                    InvestOrBorrow(f, ref surplus);
                    if (surplus > 0 && f.Owner != f.Cash) { Ledger.Transfer(f.Cash, f.Owner, surplus, "dividend"); f.DividendsPaid += surplus; Credit(f.Owner, surplus); }
                    else if (surplus < 0) Recapitalise(f.Owner, f.Cash, -surplus);
                }
                // the till keeps a working reserve and pays the rest to its owner
                var m = t.Market;
                // keep enough to restock every shelf to its target (imports included), not just to repeat recent purchases
                long restock = 0; foreach (var g in goods) restock += Math.Max(0, m.target[g.Index] - m.Stock[g.Index]) * m.Price(g, PriceKind.Bid);
                long tillReserve = Math.Max(Math.Max(m.OpeningCash / 2, m.purchasesEma * s.TillReserveDays), Math.Min(restock, m.OpeningCash * 20));
                long tillSurplus = m.Till.Balance - tillReserve;
                if (tillSurplus > 0) { Ledger.Transfer(m.Till, m.Owner, tillSurplus, "dividend"); Credit(m.Owner, tillSurplus); }
                else if (tillSurplus < 0)
                {
                    long before = m.Till.Balance;
                    Recapitalise(m.Owner, m.Till, -tillSurplus);
                    // if the owner cannot fund the shelves, the town's wealthiest stratum invests in its market
                    long still = -tillSurplus - (m.Till.Balance - before);
                    var rich = t.households.OrderByDescending(h => h.Wallet.Balance).First();
                    if (still > 0 && rich.Wallet != m.Owner) Recapitalise(rich.Wallet, m.Till, still);
                }
            }
            foreach (var tr in traders)
            {
                long surplus = tr.Cash.Balance - tr.openingCash;
                if (surplus > 0) { Ledger.Transfer(tr.Cash, tr.Owner, surplus, "dividend"); Credit(tr.Owner, surplus); }
            }
            DepositsAndWithdrawals();
            // each nation grants everything above its reserve to its towns per head
            foreach (var n in nations)
            {
                long pool = n.Treasury.Balance - n.Reserve;
                long pop = n.Population;
                if (pool > 0 && pop > 0) foreach (var t in n.towns) Ledger.Transfer(n.Treasury, t.Treasury, pool * t.Population / pop, "grant");
            }
            // treasuries rebate part of their surplus to residents per head
            foreach (var t in towns)
            {
                long publicPay = Math.Max(t.publicPayEma, (long)t.Population * t.PublicMinutesPerHead * t.Wage / 60);
                long reserve = publicPay * s.TreasuryReserveDays;
                long surplus = (t.Treasury.Balance - reserve) * s.RebateShareBp / 10000 * Math.Max(1, s.PayoutDays) / Math.Max(1, s.ReviewDays);
                int pop = t.Population;
                if (surplus <= 0 || pop <= 0) continue;
                foreach (var h in t.households) { long a = surplus * h.Population / pop; Ledger.Transfer(t.Treasury, h.Wallet, a, "rebate"); Credit(h.Wallet, a); }
            }
        }

        /// <summary>An owner tops up a business that has fallen below its working reserve, with at most a quarter of its own cash.</summary>
        void Recapitalise(Account owner, Account business, long shortfall)
        {
            long give = Math.Min(shortfall, owner.Balance / 4);
            if (give > 0 && owner != business) Ledger.Transfer(owner, business, give, "investment");
        }

        void Credit(Account to, long amount)
        {
            foreach (var t in towns) foreach (var h in t.households) if (h.Wallet == to) { h.incomeEma += amount / 7; h.incomeToday += amount; return; }
        }

        // ---------------------------------------------------------------- integrity

        void Check()
        {
            string err = Ledger.Check() ?? GoodsLedger.Check();
            LastConservationError = err;
            if (err != null && ThrowOnViolation) throw new ConservationException("Day " + Day + ": " + err);
        }

        /// <summary>Units of each good produced and consumed today (by good index).</summary>
        public long ProducedToday(Good g) => producedToday[g.Index];
        public long ConsumedToday(Good g) => consumedToday[g.Index];

        /// <summary>
        /// SHA-256 of the complete simulation state (day, every balance, every stockpile, prices, targets, wages, RNG).
        /// Two worlds with equal hashes are in identical states.
        /// </summary>
        public string StateHash()
        {
            var sb = new StringBuilder();
            sb.Append(Day).Append('|').Append(rng.State).Append('|');
            foreach (var a in Ledger.Accounts) sb.Append(a.Id).Append('=').Append(a.Balance).Append(';');
            foreach (var p in GoodsLedger.Piles) { sb.Append(p.Owner).Append(':'); for (int g = 0; g < goods.Count; g++) sb.Append(p[g]).Append(','); }
            foreach (var t in towns)
            {
                sb.Append(t.Id).Append(" w").Append(t.Wage);
                for (int g = 0; g < goods.Count; g++) sb.Append(' ').Append(t.Market.target[g]).Append('/').Append(t.Market.salesEmaMilli[g]).Append('/').Append(t.Market.refPrice[g]);
                foreach (var h in t.households) { sb.Append(' ').Append(h.Population).Append('/').Append(h.popCarryMilli).Append('/').Append(h.deathCarryMilli).Append('/').Append(h.incomeEma); foreach (var c in h.needCarryMilli) sb.Append('.').Append(c); foreach (var c in h.wantCarry) sb.Append('.').Append(c); }
            }
            foreach (var s in shocks) sb.Append(s.Recipe.Id).Append(s.Bp).Append(s.UntilDay);
            foreach (var n in nations) sb.Append(n.Id).Append(n.TariffBp).Append(n.OpenBorders);
            sb.Append(techPpm).Append('/').Append(techCarry).Append('/').Append(firmCounter);
            foreach (var t in towns) foreach (var f in t.firms) sb.Append(f.Id).Append(f.MaxWorkers).Append('/').Append(f.Debt).Append('/').Append(f.depCarry).Append('/').Append(f.profitEma).Append('/').Append(f.lossPeriods);
            foreach (var b in banks) { sb.Append(b.PolicyRateBp); foreach (var h in b.depositors) sb.Append(',').Append(h.Deposit).Append('.').Append(h.depositCarry); foreach (var l in b.loans) sb.Append(';').Append(l.Principal).Append('.').Append(l.ArrearsDays).Append('.').Append(l.DaysLeft); }
            foreach (var tr in traders) sb.Append(tr.Id).Append(tr.Location.Id).Append(tr.Destination?.Id).Append(tr.DaysLeft).Append(tr.stuckDays);
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(64); foreach (var b in bytes) hex.Append(b.ToString("x2"));
                return hex.ToString();
            }
        }
    }
}
