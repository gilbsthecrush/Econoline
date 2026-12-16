using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Econoline
{
    /// <summary>
    /// A whole simulated economy of individual people, families, firms, banks and governments (RLife).
    /// Build one with <see cref="Load"/> or <see cref="FromJson"/>, then call <see cref="StepDay"/> once per day.
    /// Every coin has an owner and every unit of goods is tracked; the same JSON and seed always give the same
    /// <see cref="StateHash"/>.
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
        readonly List<Nation> nations = new List<Nation>();
        readonly List<Bank> banks = new List<Bank>();
        readonly List<Firm> closedFirms = new List<Firm>();
        readonly Rng worldRng;
        readonly SettingsDefinition S;
        int nextPersonId, familyCounter, firmCounter, capitalIdx = -1, fuelIdx = -1;
        long techPpm = 1000000;
        readonly long[] producedToday, consumedToday, spoiledToday;

        public WorldDefinition Definition { get; }
        public SettingsDefinition Settings => S;
        public string Name => Definition.Name;
        public int Day { get; private set; }
        public Ledger Ledger { get; } = new Ledger();
        public GoodsLedger GoodsLedger { get; }
        public IReadOnlyList<Good> Goods => goods;
        public IReadOnlyList<Town> Towns => towns;
        public IReadOnlyList<Route> Routes => routes;
        public IReadOnlyList<Trader> Traders => traders;
        public IReadOnlyCollection<Recipe> Recipes => recipes.Values;
        public IReadOnlyList<Nation> Nations => nations;
        public IReadOnlyList<Bank> Banks => banks;
        /// <summary>Firms that have closed, with the day and reason.</summary>
        public IReadOnlyList<Firm> ClosedFirms => closedFirms;
        public List<TradeEvent> TradeLog { get; } = new List<TradeEvent>();
        public List<NewsItem> News { get; } = new List<NewsItem>();
        /// <summary>Carriers started and wound up since day 0.</summary>
        public int CarriersOpened { get; private set; }
        public int CarriersClosed { get; private set; }
        int carrierCounter;
        /// <summary>When true, <see cref="StepDay"/> appends a <see cref="DaySnapshot"/> to <see cref="History"/>.</summary>
        public bool KeepHistory { get; set; }
        public List<DaySnapshot> History { get; } = new List<DaySnapshot>();
        /// <summary>Throw a <see cref="ConservationException"/> if money or goods ever fail to balance (default true).</summary>
        public bool ThrowOnViolation { get; set; } = true;
        public string LastConservationError { get; private set; }
        public Good CapitalGood => capitalIdx < 0 ? null : goods[capitalIdx];
        /// <summary>Technology level in bp (10000 at the start).</summary>
        public int TechnologyBp => (int)(techPpm / 100);
        /// <summary>Whether random world events are on (see <see cref="RandomEventsDefinition"/>).</summary>
        public bool RandomEventsOn { get; set; }

        public Good Good(string id) => goodById.TryGetValue(id, out var g) ? g : throw new KeyNotFoundException("Unknown good '" + id + "'");
        public Town Town(string id) => townById.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException("Unknown town '" + id + "'");
        public Recipe Recipe(string id) => recipes.TryGetValue(id, out var r) ? r : throw new KeyNotFoundException("Unknown recipe '" + id + "'");

        /// <summary>Every person alive.</summary>
        public IEnumerable<Person> People { get { foreach (var t in towns) foreach (var f in t.families) foreach (var p in f.members) yield return p; } }
        public int Population { get { int n = 0; foreach (var t in towns) foreach (var f in t.families) n += f.members.Count; return n; } }

        /// <summary>Loads and validates a world file.</summary>
        public static World Load(string path, ulong? seed = null) => FromDefinition(WorldJson.Load(path), seed);

        /// <summary>Parses and validates world JSON.</summary>
        public static World FromJson(string json, ulong? seed = null) => FromDefinition(WorldJson.Parse(json), seed);

        /// <summary>Builds a world from a definition (validated first). <paramref name="seed"/> overrides the file's seed.</summary>
        public static World FromDefinition(WorldDefinition def, ulong? seed = null)
        {
            var errors = WorldJson.Validate(def);
            if (errors.Count > 0) throw new WorldValidationException(errors);
            return new World(def, seed ?? def.Seed);
        }

        World(WorldDefinition def, ulong seed)
        {
            PrepareHousing(def); Definition = def; S = def.Settings; worldRng = new Rng(seed);
            RandomEventsOn = S.RandomEvents == null || S.RandomEvents.Enabled;
            for (int i = 0; i < def.Goods.Count; i++) { var g = new Good(i, def.Goods[i]); goods.Add(g); goodById[g.Id] = g; }
            GoodsLedger = new GoodsLedger(goods.Count);
            producedToday = new long[goods.Count]; consumedToday = new long[goods.Count]; spoiledToday = new long[goods.Count];
            if (!string.IsNullOrEmpty(S.CapitalGood)) capitalIdx = Good(S.CapitalGood).Index;
            if (!string.IsNullOrEmpty(S.TransportFuel)) fuelIdx = Good(S.TransportFuel).Index;
            foreach (var r in def.Recipes) recipes[r.Id] = new Recipe(r, Good);
            BuildMortality();

            // nations
            var nds = new List<NationDefinition>(def.Nations ?? new List<NationDefinition>());
            if (def.Nation != null && nds.All(n => n.Id != (def.Nation.Id ?? "nation"))) { if (def.Nation.Id == null) def.Nation.Id = "nation"; nds.Insert(0, def.Nation); }
            var nationById = new Dictionary<string, Nation>();
            AddCurrencies(nds);
            foreach (var nd in nds)
            {
                int cur = CurrencyIndex(nd);
                var n = new Nation(nd, Ledger.Open("nation:" + nd.Id, AccountKind.Nation, cur)) { def = nd };
                Ledger.Issue(n.Treasury, nd.Treasury, "opening nation treasury");
                nations.Add(n); nationById[n.Id] = n;
                if (nd.Bank != null)
                {
                    var b = new Bank(nd.Bank.Name ?? n.Name + " Bank", n, Ledger.Open("bank:" + n.Id, AccountKind.Bank, cur), nd.Bank.PolicyRateBp);
                    Ledger.Issue(b.Cash, nd.Bank.Cash, "opening bank capital");
                    n.Bank = b; banks.Add(b);
                }
            }

            // towns
            foreach (var td in def.Towns)
            {
                var t = new Town(td, goods.Count) { rng = Rng.Stream(seed, (ulong)towns.Count) };
                string nid = td.Nation ?? (def.Nation != null ? def.Nation.Id : null);
                if (nid != null && nationById.TryGetValue(nid, out var nat)) { t.Nation = nat; nat.towns.Add(t); t.currency = nat.Treasury.Currency; }
                t.Treasury = Ledger.Open("treasury:" + td.Id, AccountKind.Treasury, t.currency);
                Ledger.Issue(t.Treasury, td.Treasury, "opening treasury");
                t.needDefs = td.Needs ?? t.Nation?.def.Needs ?? def.Needs;
                t.wantDefs = td.Wants ?? t.Nation?.def.Wants ?? def.Wants;
                t.strata = td.Households.ToList();
                if (td.CanBuild != null) foreach (var r in td.CanBuild) t.canBuild.Add(r);
                foreach (var r in recipes.Values) if (r.Resource != null) t.resource[r.Id] = r.Resource.Capacity;
                t.Market = new Market(this, t);
                if (td.Market?.Prices != null) foreach (var kv in td.Market.Prices) t.avgPrice[Good(kv.Key).Index] = kv.Value;
                towns.Add(t); townById[t.Id] = t;
            }
            foreach (var rd in def.Routes) routes.Add(new Route(Town(rd.From), Town(rd.To), rd.DistanceKm, rd.Sea));

            // people and families from the strata templates
            foreach (var t in towns)
                for (int i = 0; i < t.strata.Count; i++) GenerateStratum(t, t.strata[i]);
            InitKnowledge();

            // firms, shops and the public service
            foreach (var td in def.Towns)
            {
                var t = Town(td.Id);
                foreach (var fd in td.Firms)
                {
                    int copies = Math.Max(1, fd.Count);
                    for (int c = 0; c < copies; c++)
                    {
                        string id = copies == 1 ? fd.Id : fd.Id + "-" + (c + 1);
                        var f = NewFirm(id, fd.Name, t, Recipe(fd.Recipe), FirmKind.Producer, OwnerFamily(t, fd.Owner));
                        Ledger.Issue(f.Cash, fd.Cash, "opening firm cash");
                        int w = fd.Workers > 0 ? fd.Workers : fd.MaxWorkers;
                        f.Vacancies = w;
                        if (capitalIdx >= 0) { f.Equipment = GoodsLedger.Open(f.Id + ":equipment"); GoodsLedger.Seed(f.Equipment, capitalIdx, (long)w * S.CapitalPerWorker * S.StartingEquipmentBp / 10000); }
                    }
                }
                var shop = NewFirm(td.Id + ":shop", (td.Name ?? td.Id) + " Market", t, null, FirmKind.Shop, OwnerFamily(t, td.Market?.Owner));
                if (td.Market != null)
                {
                    Ledger.Issue(shop.Cash, td.Market.Cash, "opening shop cash");
                    foreach (var kv in td.Market.Stock ?? new Dictionary<string, long>()) GoodsLedger.Seed(shop.Stock, Good(kv.Key).Index, kv.Value);
                }
                foreach (var g in goods) shop.Price[g.Index] = t.avgPrice[g.Index] > 0 ? t.avgPrice[g.Index] : g.BasePrice;
                shop.Vacancies = 1;
                t.Market.Shop = shop;
                var pub = new Firm("public:" + t.Id, t.Name + " public service", t, null, FirmKind.Public, t.Treasury, GoodsLedger.Open("public:" + t.Id), goods.Count) { WageOffer = t.OpeningWage, FoundedDay = 0 };
                t.Public = pub;
            }
            InitWar();
            foreach (var t in towns) { OpeningHires(t); if (KnowledgeOn) Practice(t); RefreshStats(t); }
            foreach (var t in towns) foreach (var f in t.firms) { OpeningKnowHow(f); PrimeFirm(f); }
            foreach (var t in towns) { RebuildSellers(t); foreach (var fam in t.families) PrimeFamily(fam); }
            foreach (var b in banks)
            {
                var bd = b.Nation.def.Bank;
                if (!string.IsNullOrEmpty(bd.Owner)) { var parts = bd.Owner.Split(':'); if (parts.Length == 2 && townById.TryGetValue(parts[0], out var ot)) b.Owner = OwnerFamily(ot, parts[1]); }
            }

            foreach (var trd in def.Traders)
            {
                int copies = Math.Max(1, trd.Count);
                for (int c = 0; c < copies; c++)
                {
                    string id = copies == 1 ? trd.Id : trd.Id + "-" + (c + 1);
                    var home = Town(trd.Home);
                    Family owner = null;
                    if (!string.IsNullOrEmpty(trd.Owner)) { var parts = trd.Owner.Split(':'); if (parts.Length == 2 && townById.TryGetValue(parts[0], out var ot)) owner = OwnerFamily(ot, parts[1]); }
                    var tr = new Trader(id, trd.Name, home, Ledger.Open("trader:" + id, AccountKind.Trader, home.currency), GoodsLedger.Open("trader:" + id), trd.Capacity, trd.SpeedKmPerDay, owner) { FuelUseBp = trd.FuelUseBp, Sea = trd.Sea };
                    tr.stall = new Firm("stall:" + id, (trd.Name ?? id) + " stall", home, null, FirmKind.Shop, tr.Cash, tr.Cargo, goods.Count) { Owner = owner }; tr.unitCost = new long[goods.Count];
                    Ledger.Issue(tr.Cash, trd.Cash, "opening trader cash");
                    tr.openingCash = trd.Cash;
                    traders.Add(tr);
                }
            }
            foreach (var t in towns) { BasketWeights(t); t.Cpi = 10000; for (int m = 0; m < 12; m++) t.cpiByMonth[m] = 10000; }
            foreach (var t in towns) for (int m = 0; m < 12; m++) { t.wageByMonth[m] = t.Wage; t.unempByMonth[m] = t.UnemploymentBp; for (int g = 0; g < goods.Count; g++) t.priceByMonth[m][g] = t.avgPrice[g] > 0 ? t.avgPrice[g] : goods[g].BasePrice; }
            InitPartners();
            InitHousing();
            InitCurrencies();
            InitPolitics();
            scheduled.AddRange((def.Events ?? new List<EventDefinition>()).OrderBy(e => e.Day)); // events of one day happen in the order given
            foreach (var g in def.Goals ?? new List<GoalDefinition>()) goals.Add(new Goal { Definition = g });
            Check();
        }

        Firm NewFirm(string id, string name, Town t, Recipe r, FirmKind kind, Family owner)
        {
            var f = new Firm(id, name, t, r, kind, Ledger.Open("firm:" + id, AccountKind.Firm, t.currency), GoodsLedger.Open("firm:" + id), goods.Count)
            {
                Owner = owner, FoundedDay = Day, WageOffer = Math.Max(t.MinWage, t.Wage > 0 ? t.Wage : t.OpeningWage),
                InventoryDays = Math.Max(1, rng.Trait(S.Traits.InventoryDays.Mean, S.Traits.InventoryDays.SpreadBp)),
                MarkupFloorBp = rng.Trait(S.Traits.MarkupFloorBp.Mean, S.Traits.MarkupFloorBp.SpreadBp),
                MarkupCeilingBp = Math.Max(500, rng.Trait(S.Traits.MarkupCeilingBp.Mean, S.Traits.MarkupCeilingBp.SpreadBp)),
            };
            if (r != null) foreach (var o in r.Outputs) f.Price[o.Key.Index] = Math.Max(1, t.avgPrice[o.Key.Index] > 0 ? t.avgPrice[o.Key.Index] : o.Key.BasePrice);
            FoundersKnowHow(f, owner);
            t.firms.Add(f); t.sellersDirty = true;
            return f;
        }

        /// <summary>The richest family of a stratum (or null for "town").</summary>
        Family OwnerFamily(Town t, string stratum)
        {
            if (string.IsNullOrEmpty(stratum) || stratum == "town") return null;
            Family best = null;
            foreach (var f in t.families) if (f.Origin == stratum && (best == null || f.Wealth > best.Wealth)) best = f;
            return best;
        }

        // ---------------------------------------------------------------- player and outside actors

        /// <summary>Opens a cash-and-goods account for a player or other outside actor. Opening cash is newly issued money (logged).</summary>
        public Holder OpenHolder(string id, long openingCash = 0)
        {
            var h = new Holder(Ledger.Open("player:" + id, AccountKind.Player), GoodsLedger.Open("player:" + id));
            Ledger.Issue(h.Account, openingCash, "player opening");
            holders.Add(h); return h;
        }

        /// <summary>Buys from the cheapest sellers in town, paying their asking prices plus sales tax.</summary>
        public TradeReceipt Buy(string town, string good, long qty, Holder buyer)
        {
            var t = Town(town); var g = Good(good); OwnMoney(buyer, t);
            if (t.sellersDirty) RebuildSellers(t);
            long units = 0, total = 0, tax = 0;
            var list = t.sellers[g.Index].Where(f => f.Open && f.Stock[g.Index] > 0).OrderBy(f => f.Price[g.Index]).ToList();
            foreach (var f in list)
            {
                if (units >= qty) break;
                long p = f.Price[g.Index]; long unitTax = p * t.SalesTaxBp / 10000;
                long n = Math.Min(qty - units, f.Stock[g.Index]);
                if (p + unitTax > 0) n = Math.Min(n, buyer.Account.Balance / (p + unitTax));
                if (n <= 0) continue;
                Sale(f, g, n, p, buyer.Account, buyer.Goods, "player buy");
                long tx = n * unitTax; if (tx > 0) { Ledger.Transfer(buyer.Account, t.Treasury, tx, "sales tax"); t.taxToday += tx; }
                units += n; total += n * p + tx; tax += tx;
            }
            if (units == 0) return new TradeReceipt { Note = list.Count == 0 ? "out of stock" : "cannot afford" };
            return new TradeReceipt { Quantity = units, UnitPrice = (total - tax) / units, Tax = tax, Total = total, Note = units < qty ? "partly filled" : null };
        }

        /// <summary>Sells goods to the town's merchants at what they will pay (their price less their margin), within their cash.</summary>
        public TradeReceipt Sell(string town, string good, long qty, Holder seller)
        {
            var t = Town(town); var g = Good(good); OwnMoney(seller, t);
            long units = 0, total = 0;
            foreach (var shop in t.firms.Where(f => f.Kind == FirmKind.Shop && f.Open).ToList())
            {
                if (units >= qty) break;
                long bid = MerchantBid(shop, g);
                long n = Math.Min(qty - units, seller.Goods[g.Index]);
                if (bid > 0) n = Math.Min(n, shop.Cash.Balance / bid);
                if (n <= 0) continue;
                Ledger.Transfer(shop.Cash, seller.Account, n * bid, "player sell");
                GoodsLedger.Move(seller.Goods, shop.Stock, g.Index, n);
                AddCost(shop, g, n, n * bid);
                units += n; total += n * bid;
            }
            if (units == 0) return new TradeReceipt { Note = "no merchant can pay" };
            return new TradeReceipt { Quantity = units, UnitPrice = total / units, Total = total, Note = units < qty ? "partly filled" : null };
        }

        /// <summary>Moves cash between any two accounts.</summary>
        public void Pay(Account from, Account to, long amount, string memo) => Ledger.Transfer(from, to, amount, memo);

        /// <summary>Formats minor units as major currency, e.g. 123456 -> "1,234.56 cr".</summary>
        public string Money(long minor)
            => (minor / (decimal)Math.Max(1, Definition.Currency.MinorPerMajor)).ToString("N2", System.Globalization.CultureInfo.InvariantCulture) + " " + Definition.Currency.Symbol;

        // ---------------------------------------------------------------- running

        public void Run(int days) { for (int i = 0; i < days; i++) StepDay(); }

        /// <summary>
        /// Advances one day: events and weather; job matching; production; wages, benefits and pensions; merchants restock;
        /// traders move; families buy and consume; spoilage; loans and deposits; firms reprice (daily), re-staff (weekly),
        /// pay dividends, invest or close (monthly); founders start firms and families move (monthly); births, deaths, ageing.
        /// </summary>
        public void StepDay()
        {
            Day++;
            Ledger.ResetFlows();
            Array.Clear(producedToday, 0, producedToday.Length); Array.Clear(consumedToday, 0, consumedToday.Length); Array.Clear(spoiledToday, 0, spoiledToday.Length);
            if (Day % 30 == 0) { Ledger.Tidy(); GoodsLedger.Tidy(); }
            EachTown(StartDay);
            foreach (var b in banks) { b.lentToday = 0; b.writtenOffToday = 0; b.UnpaidWithdrawalsToday = 0; }
            ApplyScheduledEvents();
            if (RandomEventsOn) RandomEvents();
            Weather();
            Technology();
            if (armies.Count > 0) Mobilisation();
            foreach (var t in towns) if (t.sellersDirty) RebuildSellers(t);
            EachTown(t => { LabourMarket(t); Production(t); PayWages(t); });
            foreach (var t in towns) ShortPayrolls(t);
            EachTown(PublicPay);
            if (armies.Count > 0) ArmyPay();
            EachTown(Restock);
            if (armies.Count > 0) ArmyProcurement();
            Trade();
            if (CurrenciesOn) ExchangeDay();
            foreach (var t in towns) if (t.sellersDirty) RebuildSellers(t);
            HousingDay();
            EachTown(t => { Households(t); FirmDecisions(t); });
            foreach (var t in towns) MonthlyFirms(t);
            if (armies.Count > 0 || wars.Count > 0) Campaigns();
            Spoil();
            Banking();
            if (Day % 30 == 0)
            {
                if (KnowledgeOn) KnowledgeMonth();
                if (S.FirmDynamics) { foreach (var t in towns) { Founding(t); SelfEmployment(t); } CarrierEntryAndExit(); }
                if (PartnersOn) EachTown(CountStakes);
                if (S.Migration) Migration();
                Government();
                if (PoliticsOn) PoliticsMonth();
                CentralBank();
            }
            if (S.PopulationDynamics) { EachTown(Ageing); foreach (var t in towns) BirthsAndDeaths(t); }
            else EachTown(AgeOnly);
            EachTown(t => { RefreshStats(t); if (Day % 30 == 0) MonthlyStats(t); });
            foreach (var b in banks) RunWatch(b);
            if (Day % 30 == 0) Headlines();
            if (goals.Count > 0) WatchGoals();
            Check();
            foreach (var w in watches) w.Update();
            if (KeepHistory) History.Add(Snapshot(LastConservationError));
        }

        void Check()
        {
            // every account and every stockpile is recounted, in blocks side by side
            const int block = 4096; int a = Ledger.Accounts.Count, p = GoodsLedger.Piles.Count, blocks = (Math.Max(a, p) + block - 1) / block;
            var money = new long[blocks][]; var held = new long[blocks][]; var moneyFault = new string[blocks]; var goodsFault = new string[blocks];
            SideBySide(blocks, i =>
            {
                Ledger.Count(Math.Min(a, i * block), Math.Min(a, (i + 1) * block), money[i] = new long[Ledger.Kinds], ref moneyFault[i]);
                GoodsLedger.Count(Math.Min(p, i * block), Math.Min(p, (i + 1) * block), held[i] = new long[goods.Count], ref goodsFault[i]);
            });
            var total = new long[goods.Count]; foreach (var h in held) for (int g = 0; g < total.Length; g++) total[g] += h[g];
            var sums = new long[Ledger.Kinds]; foreach (var m in money) for (int c = 0; c < sums.Length; c++) sums[c] += m[c];
            string err = Ledger.Verdict(sums, moneyFault.FirstOrDefault(x => x != null)) ?? GoodsLedger.Verdict(total, goodsFault.FirstOrDefault(x => x != null));
            LastConservationError = err;
            if (err != null && ThrowOnViolation) throw new ConservationException("Day " + Day + ": " + err);
        }

        public long ProducedToday(Good g) => producedToday[g.Index];
        public long ConsumedToday(Good g) => consumedToday[g.Index];
        public long SpoiledToday(Good g) => spoiledToday[g.Index];

        void AddNews(string kind, Town t, string text, string cause = null) => Say(null, t, kind, text, cause);

        /// <summary>
        /// SHA-256 of the complete simulation state: every balance and stockpile, every person, family and firm, and the RNG.
        /// Two worlds with equal hashes are in identical states.
        /// </summary>
        public string StateHash()
        {
            var sb = new StringBuilder();
            sb.Append(Day).Append('|').Append(worldRng.State).Append('|').Append(techPpm).Append('|');
            foreach (var a in Ledger.Accounts) sb.Append(a.Id).Append('=').Append(a.Balance).Append(';');
            foreach (var p in GoodsLedger.Piles) { sb.Append(p.Owner).Append(':'); for (int g = 0; g < goods.Count; g++) sb.Append(p[g]).Append(','); }
            foreach (var t in towns)
            {
                sb.Append(t.Id).Append(t.WeatherBp).Append('/').Append(t.localWeather).Append('/').Append(t.rng.State).Append('/');
                for (int g = 0; g < goods.Count; g++) sb.Append(t.avgPrice[g]).Append('.').Append(t.unmetEmaMilli[g]).Append(',');
                foreach (var f in t.families)
                {
                    sb.Append(f.Id).Append(f.Deposit).Append('.').Append(f.ExpectedIncome).Append('.').Append(f.needSpendEma);
                    foreach (var p in f.members) sb.Append(' ').Append(p.Id).Append('.').Append(p.AgeDays).Append('.').Append(p.SkillBp).Append('.').Append(p.Employer?.Id).Append('.').Append(p.ReservationWage).Append('.').Append(p.HungerBp);
                    for (int g = 0; g < goods.Count; g++) { sb.Append(f.wantCarry[g]); foreach (var k in f.Known[g]) sb.Append(k?.Id ?? "-"); }
                }
                foreach (var f in t.firms)
                {
                    sb.Append(f.Id).Append(f.OwnAccount ? "o" : "").Append(f.WageOffer).Append('.').Append(f.Vacancies).Append('.').Append(f.builtCrew).Append('.').Append(f.profitEma).Append('.').Append(f.batchCarryMilli).Append('.').Append(f.Debt);
                    for (int g = 0; g < goods.Count; g++) sb.Append(f.Price[g]).Append('/').Append(f.salesEmaMilli[g]).Append(',');
                }
            }
            foreach (var b in banks) { sb.Append(b.PolicyRateBp); foreach (var l in b.loans) sb.Append(';').Append(l.Principal).Append('.').Append(l.ArrearsDays); }
            foreach (var a in armies) sb.Append(a.Id).Append(a.Location.Id).Append(a.next?.Id).Append(a.Size).Append('.').Append(a.MoraleBp).Append('.').Append(a.SupplyBp).Append(a.Target?.Id);
            foreach (var n in nations) sb.Append(n.DraftBp).Append('.').Append(n.PublicDebt).Append('.').Append(n.BondsOutstanding);
            foreach (var t in towns) sb.Append(t.OccupiedBy?.Id).Append(t.Nation?.Id).Append(t.siegeDays).Append(t.garrison);
            if (HousingOn) foreach (var t in towns)
                {
                    sb.Append(t.rentLevel).Append('.').Append(t.priceLevel).Append('.').Append(t.rentIndex).Append('.').Append(t.pressure).Append('.').Append(t.rentCapBp).Append('.').Append(t.propertyTaxBp);
                    foreach (var h in t.homes) sb.Append(h.Id).Append(h.Owner?.Id).Append(h.Occupant?.Id).Append(h.Rent).Append('.').Append(h.Ask).Append('.').Append(h.QualityBp).Append('.').Append(h.wear).Append('.').Append(h.WorkLeft).Append('.').Append(h.arrears).Append('.').Append(h.Loan?.Principal).Append(h.Loan?.Payment);
                    foreach (var f in t.families) sb.Append(f.nest).Append('.').Append(f.outgoings).Append('.').Append(f.credit?.Principal);
                }
            if (CurrenciesOn)
            {
                foreach (var c in Ledger.Currencies) sb.Append(c.PegTo?.Index).Append('.').Append(c.pegPpm).Append('.').Append(c.soldEma).Append('.').Append(c.boughtEma).Append('.').Append(c.usual);
                foreach (var a in Ledger.Accounts) sb.Append(a.Currency);
            }
            if (PartnersOn) HashPartners(sb);
            if (KnowledgeOn) HashKnowledge(sb);
            if (PoliticsOn) HashPolitics(sb);
            foreach (var tr in traders) sb.Append(tr.Id).Append(tr.Location.Id).Append(tr.Destination?.Id).Append(tr.DaysLeft).Append(tr.askPrice);
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(64); foreach (var b in bytes) hex.Append(b.ToString("x2"));
                return hex.ToString();
            }
        }

        // ---------------------------------------------------------------- small helpers

        static long Ema(long ema, long value, int weightBp) => ema + (value - ema) * weightBp / 10000;
        static long Clamp(long v, long lo, long hi) => v < lo ? lo : v > hi ? hi : v;
        long DailyPay(Firm f, Person p) => f.WageOffer * p.SkillBp / 10000 * S.WorkMinutesPerDay / 60;
        long DailyWage(long hourly) => hourly * S.WorkMinutesPerDay / 60;
    }
}
