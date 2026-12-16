using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Econoline
{
    /// <summary>Thrown when a world file cannot be parsed or fails validation. <see cref="Errors"/> lists every problem.</summary>
    public sealed class WorldValidationException : Exception
    {
        public WorldValidationException(IReadOnlyList<string> errors)
            : base("World definition is invalid:\n  - " + string.Join("\n  - ", errors)) { Errors = errors; }
        public IReadOnlyList<string> Errors { get; }
    }

    /// <summary>Reads, writes and validates world JSON.</summary>
    public static class WorldJson
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
        };

        /// <summary>Parses JSON into a definition. Throws <see cref="WorldValidationException"/> on syntax errors (with line numbers).</summary>
        public static WorldDefinition Parse(string json)
        {
            try
            {
                var def = JsonSerializer.Deserialize<WorldDefinition>(json, Options);
                if (def == null) throw new WorldValidationException(new[] { "File is empty or null." });
                return def;
            }
            catch (JsonException e)
            {
                string where = e.LineNumber.HasValue ? " (line " + (e.LineNumber + 1) + ", column " + (e.BytePositionInLine + 1) + ")" : "";
                string path = string.IsNullOrEmpty(e.Path) ? "" : " at " + e.Path;
                throw new WorldValidationException(new[] { "JSON syntax/type error" + path + where + ": " + FirstLine(e.Message) });
            }
        }

        static string FirstLine(string s) { int i = s.IndexOf(" Path:", StringComparison.Ordinal); return i > 0 ? s.Substring(0, i) : s; }

        public static string Serialize(WorldDefinition def) => JsonSerializer.Serialize(def, Options);

        /// <summary>Returns every problem found in a definition; empty when valid.</summary>
        public static List<string> Validate(WorldDefinition d)
        {
            var e = new List<string>();
            if (d.Settings == null) d.Settings = new SettingsDefinition();
            if (d.Currency == null) d.Currency = new CurrencyDefinition();
            var s = d.Settings;
            if (s.WorkMinutesPerDay <= 0 || s.WorkMinutesPerDay > 1440) e.Add("settings.workMinutesPerDay must be 1..1440.");
            if (s.KnownSellers < 1 || s.KnownSellers > 20) e.Add("settings.knownSellers must be 1..20.");
            if (s.SellerPreferenceBp < 0 || s.SellerPreferenceBp > 20000) e.Add("settings.sellerPreferenceBp must be 0..20000.");
            if (s.PriceStepBp < 0 || s.PriceStepBp > 5000 || s.WageStepBp < 0 || s.WageStepBp > 5000) e.Add("settings: priceStepBp and wageStepBp must be 0..5000.");
            if (s.WageIndexationBp < 0 || s.WageIndexationBp > 10000 || s.CommodityStorageDays < 0) e.Add("settings: wageIndexationBp must be 0..10000 and commodityStorageDays at least 0.");
            var w = s.War ?? (s.War = new WarSettingsDefinition());
            if (w.Rations != null) foreach (var r in w.Rations) if (r == null || d.Goods.Find(g => g.Id == r.Good) == null || r.PerSoldierMilli < 0) e.Add("settings.war.rations: unknown good '" + r?.Good + "' or negative perSoldierMilli.");
            if (!string.IsNullOrEmpty(w.EquipmentGood) && d.Goods.Find(g => g.Id == w.EquipmentGood) == null) e.Add("settings.war.equipmentGood: unknown good '" + w.EquipmentGood + "'.");
            if (w.RationBp < 0 || w.PayBp < 0 || w.EquipmentPerSoldierMilli < 0 || w.MunitionsPerBattleDayMilli < 0 || w.SupplyDays < 0 || w.FieldSupplyDays < 0 || w.SiegeDays < 1 || w.MarchKmPerDay < 1 || w.DraftMaxAge < 1)
                e.Add("settings.war: rations, pay, equipment and supply days cannot be negative; siegeDays, marchKmPerDay and draftMaxAge must be at least 1.");
            foreach (var (name, v) in new[] { ("mobilisePerWeekBp", w.MobilisePerWeekBp), ("demobilisePerWeekBp", w.DemobilisePerWeekBp), ("casualtyPerDayBp", w.CasualtyPerDayBp), ("killedShareBp", w.KilledShareBp), ("retreatMoraleBp", w.RetreatMoraleBp),
                ("desertionPerDayBp", w.DesertionPerDayBp), ("garrisonBp", w.GarrisonBp), ("damagePerDayBp", w.DamagePerDayBp), ("firmLossPerDayBp", w.FirmLossPerDayBp), ("fleePerDayBp", w.FleePerDayBp), ("lootBp", w.LootBp),
                ("tributeBp", w.TributeBp), ("defaultHaircutBp", w.DefaultHaircutBp), ("bondSavingsBp", w.BondSavingsBp), ("warDraftBp", w.WarDraftBp) })
                if (v < 0 || v > 10000) e.Add("settings.war." + name + " must be 0..10000.");
            if (w.DefenceBonusBp < 1000 || w.DefenceBonusBp > 100000) e.Add("settings.war.defenceBonusBp must be 1000..100000.");
            if (w.CivilianDeathPpmPerDay < 0 || w.CivilianDeathPpmPerDay > 1000000 || w.DefaultAfterMonths < 1) e.Add("settings.war: civilianDeathPpmPerDay must be 0..1000000 and defaultAfterMonths at least 1.");
            if (s.LayoffShareBp < 0 || s.LayoffShareBp > 10000 || s.SpendSurplusBp < 0 || s.SpendSurplusBp > 10000 || s.WealthAdjustPerMonthBp < 0 || s.WealthAdjustPerMonthBp > 10000) e.Add("settings: layoffShareBp, spendSurplusBp and wealthAdjustPerMonthBp must be 0..10000.");
            if (s.ApplicationsPerDay < 0 || s.CashBufferDays < 0 || s.FirmReserveDays < 0 || s.StartupMonths < 0 || s.MerchantMarginBp < 0 || s.ShopSalesPerWorker <= 0) e.Add("settings: applicationsPerDay, cashBufferDays, firmReserveDays, startupMonths and merchantMarginBp cannot be negative; shopSalesPerWorker must be positive.");
            if (s.CapitalPerWorker < 0 || s.CapitalBoostBp < 0 || s.DepreciationPerYearBp < 0 || s.DepreciationPerYearBp > 10000 || s.StartingEquipmentBp < 0 || s.StartingEquipmentBp > 10000) e.Add("settings: capital settings must be non-negative (depreciation and starting equipment at most 10000).");
            if (s.LoanTermDays <= 0 || s.LoanGraceDays < 0 || s.LoanSpreadBp < 0 || s.BankReserveRatioBp < 0 || s.BankReserveRatioBp > 10000 || s.RiskPremiumBp < 0) e.Add("settings: credit settings out of range (loanTermDays at least 1, shares 0..10000).");
            if (s.LifeExpectancyYears < 20 || s.LifeExpectancyYears > 110) e.Add("settings.lifeExpectancyYears must be 20..110.");
            if (s.AdultAge < 10 || s.RetirementAge <= s.AdultAge || s.SchoolStartAge < 0 || s.SchoolEndAge < s.SchoolStartAge) e.Add("settings: ages must satisfy 10 <= adultAge < retirementAge and schoolStartAge <= schoolEndAge.");
            if (s.FertilityX100 < 0 || s.InfantMortalityBp < 0 || s.InfantMortalityBp > 10000 || s.FamineMortalityPerYearBp < 0 || s.PairingPerYearBp < 0 || s.LeaveHomePerYearBp < 0 || s.MovingCostPerKm < 0) e.Add("settings: demographic rates cannot be negative.");
            if (s.WeatherPersistenceBp < 0 || s.WeatherPersistenceBp > 10000 || s.WeatherVolatilityBp < 0) e.Add("settings: weatherPersistenceBp must be 0..10000 and weatherVolatilityBp non-negative.");
            if (s.PeoplePerAgent < 1) e.Add("settings.peoplePerAgent must be at least 1.");

            var goods = new HashSet<string>();
            if (d.Goods == null || d.Goods.Count == 0) e.Add("goods: at least one good is required.");
            else for (int i = 0; i < d.Goods.Count; i++)
                {
                    var g = d.Goods[i]; string p = "goods[" + i + "]";
                    if (string.IsNullOrWhiteSpace(g.Id)) e.Add(p + ".id is required.");
                    else if (!goods.Add(g.Id)) e.Add(p + ": duplicate good id '" + g.Id + "'.");
                    if (g.BasePrice <= 0) e.Add(p + " ('" + g.Id + "').basePrice must be positive.");
                }

            var recipes = new HashSet<string>();
            for (int i = 0; i < (d.Recipes?.Count ?? 0); i++)
            {
                var r = d.Recipes[i]; string p = "recipes[" + i + "] ('" + r.Id + "')";
                if (string.IsNullOrWhiteSpace(r.Id)) e.Add("recipes[" + i + "].id is required.");
                else if (!recipes.Add(r.Id)) e.Add(p + ": duplicate recipe id.");
                if (r.Minutes <= 0) e.Add(p + ".minutes must be positive.");
                if (r.Outputs == null || r.Outputs.Count == 0) e.Add(p + ".outputs needs at least one good.");
                foreach (var kv in r.Outputs ?? new Dictionary<string, int>()) { if (!goods.Contains(kv.Key)) e.Add(p + ".outputs: unknown good '" + kv.Key + "'."); if (kv.Value <= 0) e.Add(p + ".outputs." + kv.Key + " must be positive."); }
                foreach (var kv in r.Inputs ?? new Dictionary<string, int>()) { if (!goods.Contains(kv.Key)) e.Add(p + ".inputs: unknown good '" + kv.Key + "'."); if (kv.Value <= 0) e.Add(p + ".inputs." + kv.Key + " must be positive."); }
                if (r.SeasonalityBp < 0 || r.SeasonalityBp > 9000) e.Add(p + ".seasonalityBp must be 0..9000.");
                if (r.YieldVarianceBp < 0 || r.YieldVarianceBp > 9000) e.Add(p + ".yieldVarianceBp must be 0..9000.");
            }

            var kn = s.Knowledge;
            if (kn != null && kn.Enabled)
            {
                foreach (var (name, v) in new[] { ("teacherShareBp", kn.TeacherShareBp), ("openingGraduatesBp", kn.OpeningGraduatesBp), ("retrainPerMonthBp", kn.RetrainPerMonthBp), ("breakthroughBp", kn.BreakthroughBp), ("diffusionPerYearBp", kn.DiffusionPerYearBp) })
                    if (v < 0 || v > 10000) e.Add("settings.knowledge." + name + " must be 0..10000.");
                if (kn.CollegeYears < 0 || kn.CollegeYears > 10) e.Add("settings.knowledge.collegeYears must be 0..10.");
                if (kn.ResearchBp < 0 || kn.ResearchBp > 2000) e.Add("settings.knowledge.researchBp must be 0..2000.");
                if (kn.PupilsPerTeacher < 1 || kn.ResearchMinWorkers < 1 || kn.CollegeFeeBp < 0 || kn.CollegeSkillPerYearBp < 0 || kn.OpeningSpreadBp < 0 || kn.OpeningSpreadBp > 5000 || kn.IdeasPerYearBp < 0 || kn.IdeaGainBp < 0 || kn.IdeaGainBp > 2000)
                    e.Add("settings.knowledge: pupilsPerTeacher and researchMinWorkers must be positive, the rest non-negative (openingSpreadBp up to 5000, ideaGainBp up to 2000).");
            }
            var pa = s.Partners;
            if (pa != null && pa.Enabled && (pa.MaxPartners < 2 || pa.MaxPartners > 100 || pa.Asked < 0 || pa.Asked > 1000 || pa.PartnerPremiumBp < 0 || pa.MostOfSavingsBp < 0 || pa.MostOfSavingsBp > 10000
                || pa.SmallestStakeBp < 1 || pa.SmallestStakeBp > 10000 || pa.LeadStakeBp < 0 || pa.LeadStakeBp > 10000 || pa.OpeningSharedFrom < 1))
                e.Add("settings.partners: maxPartners must be 2..100, asked 0..1000, mostOfSavingsBp and leadStakeBp 0..10000, smallestStakeBp 1..10000, openingSharedFrom at least 1.");
            var cu = s.Currencies;
            if (cu != null && cu.Enabled)
            {
                var ns = AllNations(d); if (ns.Count == 0) e.Add("settings.currencies needs at least one nation.");
                if (cu.MarketDepthBp < 1 || cu.ReservesBp < 0 || cu.PegBandBp < 0 || cu.NewsMovePct < 1) e.Add("settings.currencies: marketDepthBp and newsMovePct must be positive, reservesBp and pegBandBp non-negative.");
                var used = ns.Select(n => n.Currency ?? n.Id).Distinct().ToList(); if (used.Count > 60) e.Add("settings.currencies: at most 60 currencies.");
                foreach (var n in ns) if (!string.IsNullOrEmpty(n.PegTo))
                    {
                        if (!used.Contains(n.PegTo)) e.Add("nation '" + n.Id + "'.pegTo: no nation uses a currency '" + n.PegTo + "'.");
                        else if (n.PegTo == (n.Currency ?? n.Id)) e.Add("nation '" + n.Id + "'.pegTo is its own currency.");
                        else if (ns.Any(x => (x.Currency ?? x.Id) == n.PegTo && !string.IsNullOrEmpty(x.PegTo))) e.Add("nation '" + n.Id + "'.pegTo: '" + n.PegTo + "' is itself held to another currency.");
                    }
            }
            var po = s.Politics;
            if (po != null && po.Enabled)
            {
                if (AllNations(d).Count == 0) e.Add("settings.politics needs at least one nation.");
                if (po.TermDays < 30 || po.FirstElectionDay < 0 || po.PolicyDays < 0 || po.FallMonths < 0 || po.VotingAge < 0) e.Add("settings.politics: termDays must be 30 or more; firstElectionDay, policyDays, fallMonths and votingAge non-negative.");
                foreach (var x in new[] { ("turnoutBp", po.TurnoutBp), ("openingApprovalBp", po.OpeningApprovalBp), ("contentApprovalBp", po.ContentApprovalBp), ("memoryBp", po.MemoryBp), ("fallApprovalBp", po.FallApprovalBp), ("strikeApprovalBp", po.StrikeApprovalBp), ("strikeChanceBp", po.StrikeChanceBp) })
                    if (x.Item2 < 0 || x.Item2 > 10000) e.Add("settings.politics." + x.Item1 + " must be 0..10000.");
                var ids = new HashSet<string>();
                foreach (var x in po.Parties ?? new List<PartyDefinition>())
                {
                    if (string.IsNullOrWhiteSpace(x.Id) || !ids.Add(x.Id)) e.Add("settings.politics.parties: each needs its own id.");
                    foreach (int v in new[] { x.Jobs, x.Prices, x.Food, x.Housing, x.Taxes, x.Peace, x.Protection }) if (v < 0 || v > 10) { e.Add("settings.politics.parties '" + x.Id + "': weights must be 0..10."); break; }
                }
                var known = (po.Parties != null && po.Parties.Count > 0 ? po.Parties : PoliticsSettingsDefinition.UsualParties()).Select(x => x.Id).ToList();
                foreach (var n in AllNations(d)) if (n.Party != null && !known.Contains(n.Party)) e.Add("nation '" + n.Id + "'.party: unknown party '" + n.Party + "'.");
            }
            var ho = s.Housing;
            if (ho != null && ho.Enabled)
            {
                if (string.IsNullOrWhiteSpace(ho.Good)) e.Add("settings.housing.good is required (the building work homes are made of).");
                foreach (var x in new[] { ("buildersBp", ho.BuildersBp), ("rentShareBp", ho.RentShareBp), ("ownersBp", ho.OwnersBp), ("mortgagedBp", ho.MortgagedBp), ("socialBp", ho.SocialBp), ("socialRentBp", ho.SocialRentBp), ("vacancyBp", ho.VacancyBp), ("sittingTenantBp", ho.SittingTenantBp), ("rentSupportBp", ho.RentSupportBp), ("maxPaymentShareBp", ho.MaxPaymentShareBp), ("houseHuntPerMonthBp", ho.HouseHuntPerMonthBp), ("investPerMonthBp", ho.InvestPerMonthBp), ("homeSavingBp", ho.HomeSavingBp), ("repairsPerYearBp", ho.RepairsPerYearBp) })
                    if (x.Item2 < 0 || x.Item2 > 9999) e.Add("settings.housing." + x.Item1 + " must be 0..9999.");
                if (ho.RentYieldBp <= 0) e.Add("settings.housing.rentYieldBp must be positive.");
                if (ho.MaxLoanToValueBp < 0 || ho.MaxLoanToValueBp > 9900) e.Add("settings.housing.maxLoanToValueBp must be 0..9900.");
                if (ho.MortgageMonths < 12 || ho.BuildDays < 1 || ho.Viewings < 1 || ho.WorkPerHome < 0) e.Add("settings.housing: mortgageMonths must be 12 or more, buildDays and viewings 1 or more, workPerHome non-negative.");
            }

            if (!string.IsNullOrEmpty(s.CapitalGood) && d.Goods != null && !d.Goods.Exists(g => g.Id == s.CapitalGood)) e.Add("settings.capitalGood: unknown good '" + s.CapitalGood + "'.");
            if (!string.IsNullOrEmpty(s.TransportFuel) && d.Goods != null && !d.Goods.Exists(g => g.Id == s.TransportFuel)) e.Add("settings.transportFuel: unknown good '" + s.TransportFuel + "'.");
            if (s.TransportFuelPer100UnitKmMilli < 0) e.Add("settings.transportFuelPer100UnitKmMilli cannot be negative.");
            CheckNeeds(d.Needs, null, goods, "world", e);
            foreach (var g in d.Goods ?? new List<GoodDefinition>()) if (g.SpoilPerDayBp < 0 || g.SpoilPerDayBp > 10000) e.Add("goods ('" + g.Id + "').spoilPerDayBp must be 0..10000.");
            for (int i = 0; i < (d.Needs?.Count ?? 0); i++)
            {
                if (!goods.Contains(d.Needs[i].Good ?? "")) e.Add("needs[" + i + "]: unknown good '" + d.Needs[i].Good + "'.");
                if (d.Needs[i].PerHeadMilli < 0) e.Add("needs[" + i + "].perHeadMilli cannot be negative.");
            }
            for (int i = 0; i < (d.Wants?.Count ?? 0); i++)
            {
                if (!goods.Contains(d.Wants[i].Good ?? "")) e.Add("wants[" + i + "]: unknown good '" + d.Wants[i].Good + "'.");
                if (d.Wants[i].Weight <= 0) e.Add("wants[" + i + "].weight must be positive.");
            }
            var nationIds = new HashSet<string>();
            var allNations = AllNations(d);
            for (int i = 0; i < allNations.Count; i++)
            {
                var n = allNations[i]; string p = (n == d.Nation ? "nation" : "nations[" + i + "]") + (n.Id != null ? " ('" + n.Id + "')" : "");
                string id = string.IsNullOrEmpty(n.Id) ? "nation" : n.Id;
                if (n != d.Nation && string.IsNullOrWhiteSpace(n.Id)) e.Add(p + ".id is required.");
                else if (!nationIds.Add(id)) e.Add(p + ": duplicate nation id '" + id + "'.");
                if (n.TaxShareBp < 0 || n.TaxShareBp > 10000 || n.Treasury < 0 || n.Reserve < 0 || n.TariffBp < 0 || n.TariffBp > 50000) e.Add(p + ": taxShareBp must be 0..10000, tariffBp 0..50000, money fields non-negative.");
                CheckNeeds(n.Needs, n.Wants, goods, p, e);
                if (n.Bank != null && (n.Bank.Cash < 0 || n.Bank.PolicyRateBp < 0 || n.Bank.PolicyRateBp > 10000)) e.Add(p + ".bank: cash cannot be negative and policyRateBp must be 0..10000.");
                if (n.Army != null)
                {
                    if (n.Army.SoldiersBp < 0 || n.Army.SoldiersBp > 5000 || n.Army.Cash < 0) e.Add(p + ".army: soldiersBp must be 0..5000 and cash non-negative.");
                    if (!string.IsNullOrEmpty(n.Army.Home) && (d.Towns == null || d.Towns.Find(t => t.Id == n.Army.Home && (t.Nation ?? (d.Nation?.Id ?? "nation")) == id) == null)) e.Add(p + ".army.home: '" + n.Army.Home + "' is not a town of this nation.");
                }
            }

            var towns = new Dictionary<string, HashSet<string>>();
            var firmIds = new HashSet<string>();
            if (d.Towns == null || d.Towns.Count == 0) e.Add("towns: at least one town is required.");
            else for (int i = 0; i < d.Towns.Count; i++)
                {
                    var t = d.Towns[i]; string p = "towns[" + i + "]" + (t.Id != null ? " ('" + t.Id + "')" : "");
                    if (string.IsNullOrWhiteSpace(t.Id)) { e.Add(p + ".id is required."); continue; }
                    if (towns.ContainsKey(t.Id)) { e.Add(p + ": duplicate town id."); continue; }
                    var hh = new HashSet<string>(); towns[t.Id] = hh;
                    if (t.Wage <= 0) e.Add(p + ".wage must be positive.");
                    if (t.MinWage < 0 || t.Treasury < 0) e.Add(p + ": minWage and treasury cannot be negative.");
                    if (t.IncomeTaxBp < 0 || t.IncomeTaxBp > 9000 || t.SalesTaxBp < 0 || t.SalesTaxBp > 9000) e.Add(p + ": tax rates must be 0..9000 bp.");
                    if (t.PublicMinutesPerHead < 0) e.Add(p + ".publicMinutesPerHead cannot be negative.");
                    if (!string.IsNullOrEmpty(t.Nation) && !nationIds.Contains(t.Nation)) e.Add(p + ".nation: unknown nation '" + t.Nation + "'.");
                    CheckNeeds(t.Needs, t.Wants, goods, p, e);
                    foreach (var r in t.CanBuild ?? new List<string>()) if (!recipes.Contains(r ?? "")) e.Add(p + ".canBuild: unknown recipe '" + r + "'.");
                    if (t.Households == null || t.Households.Count == 0) e.Add(p + ".households: at least one household cohort is required.");
                    for (int j = 0; j < (t.Households?.Count ?? 0); j++)
                    {
                        var h = t.Households[j]; string q = p + ".households[" + j + "]";
                        if (string.IsNullOrWhiteSpace(h.Id)) e.Add(q + ".id is required.");
                        else if (!hh.Add(h.Id) || h.Id == "town") e.Add(q + ": duplicate or reserved id '" + h.Id + "'.");
                        if (h.Population < 0 || h.Workforce < 0 || h.Cash < 0) e.Add(q + ": population, workforce and cash cannot be negative.");
                        if (h.Workforce > h.Population) e.Add(q + ": workforce (" + h.Workforce + ") cannot exceed population (" + h.Population + ").");
                        if (h.TasteBp < 0) e.Add(q + ".tasteBp cannot be negative.");
                        CheckNeeds(h.Needs, h.Wants, goods, q, e);
                    }
                    var m = t.Market ?? new MarketDefinition();
                    if (m.Cash < 0) e.Add(p + ".market.cash cannot be negative.");
                    if (!IsLocalOwner(m.Owner, hh)) e.Add(p + ".market.owner: '" + m.Owner + "' is not a household of this town or \"town\".");
                    foreach (var kv in m.Stock ?? new Dictionary<string, long>())
                    {
                        if (!goods.Contains(kv.Key)) e.Add(p + ".market.stock: unknown good '" + kv.Key + "'.");
                        if (kv.Value < 0) e.Add(p + ".market.stock." + kv.Key + " cannot be negative.");
                    }
                    foreach (var kv in m.Prices ?? new Dictionary<string, long>())
                    {
                        if (!goods.Contains(kv.Key)) e.Add(p + ".market.prices: unknown good '" + kv.Key + "'.");
                        if (kv.Value <= 0) e.Add(p + ".market.prices." + kv.Key + " must be positive.");
                    }
                    for (int j = 0; j < (t.Firms?.Count ?? 0); j++)
                    {
                        var f = t.Firms[j]; string q = p + ".firms[" + j + "]" + (f.Id != null ? " ('" + f.Id + "')" : "");
                        if (string.IsNullOrWhiteSpace(f.Id)) e.Add(q + ".id is required.");
                        else if (!firmIds.Add(f.Id)) e.Add(q + ": duplicate firm id (firm ids are world-wide).");
                        if (!recipes.Contains(f.Recipe ?? "")) e.Add(q + ".recipe: unknown recipe '" + f.Recipe + "'.");
                        if (f.Workers < 0 || f.MaxWorkers < 0 || f.Count < 1) e.Add(q + ": workers cannot be negative and count must be at least 1.");
                        if (f.Cash < 0) e.Add(q + ".cash cannot be negative.");
                        if (!IsLocalOwner(f.Owner, hh)) e.Add(q + ".owner: '" + f.Owner + "' is not a household of this town or \"town\".");
                    }
                }

            for (int i = 0; i < (d.Routes?.Count ?? 0); i++)
            {
                var r = d.Routes[i]; string p = "routes[" + i + "]";
                if (!towns.ContainsKey(r.From ?? "")) e.Add(p + ".from: unknown town '" + r.From + "'.");
                if (!towns.ContainsKey(r.To ?? "")) e.Add(p + ".to: unknown town '" + r.To + "'.");
                if (r.From == r.To) e.Add(p + ": a route must join two different towns.");
                if (r.DistanceKm <= 0) e.Add(p + ".distanceKm must be positive.");
            }
            var traderIds = new HashSet<string>();
            for (int i = 0; i < (d.Traders?.Count ?? 0); i++)
            {
                var t = d.Traders[i]; string p = "traders[" + i + "]" + (t.Id != null ? " ('" + t.Id + "')" : "");
                if (string.IsNullOrWhiteSpace(t.Id)) e.Add(p + ".id is required.");
                else if (!traderIds.Add(t.Id)) e.Add(p + ": duplicate trader id.");
                if (!towns.ContainsKey(t.Home ?? "")) e.Add(p + ".home: unknown town '" + t.Home + "'.");
                if (t.Capacity <= 0 || t.SpeedKmPerDay <= 0) e.Add(p + ": capacity and speedKmPerDay must be positive.");
                if (t.FuelUseBp < 0) e.Add(p + ": fuelUseBp cannot be negative.");
                if (t.Sea && (d.Routes == null || !d.Routes.Exists(r => r.Sea && (r.From == t.Home || r.To == t.Home)))) e.Add(p + ": a ship needs a sea lane from its home port.");
                if (t.Cash < 0) e.Add(p + ".cash cannot be negative.");
                var parts = (t.Owner ?? "").Split(':');
                if (parts.Length != 2 || !towns.TryGetValue(parts[0], out var hh) || !IsLocalOwner(parts[1], hh)) e.Add(p + ".owner must be \"townId:householdId\" or \"townId:town\" (got '" + t.Owner + "').");
            }
            for (int i = 0; d.Towns != null && d.Recipes != null && d.Routes != null && i < (d.Events?.Count ?? 0); i++)
            {
                if (d.Events[i].Day <= 0) e.Add("events[" + i + "].day must be 1 or later.");
                e.AddRange(ValidateEvent(d.Events[i], d, "events[" + i + "]"));
            }
            for (int i = 0; d.Towns != null && i < (d.Goals?.Count ?? 0); i++) e.AddRange(ValidateGoal(d.Goals[i], d, "goals[" + i + "]"));
            return e;
        }

        /// <summary>Checks one goal against a world definition.</summary>
        public static List<string> ValidateGoal(GoalDefinition g, WorldDefinition d, string p)
        {
            var e = new List<string>();
            if (g == null) { e.Add(p + " is null."); return e; }
            if (Array.IndexOf(Tally.Names, g.Measure) < 0) e.Add(p + ".measure must be one of: " + string.Join(", ", Tally.Names) + ".");
            if (g.Kind != "keep" && g.Kind != "reach") e.Add(p + ".kind must be keep or reach.");
            if (g.Min == null && g.Max == null) e.Add(p + ": give min and/or max.");
            if (g.Min > g.Max) e.Add(p + ": min cannot be above max.");
            if (g.Until < g.From || g.From < 0 || g.Days < 0) e.Add(p + ": until cannot come before from, and days cannot be negative.");
            if (!string.IsNullOrEmpty(g.Nation) && AllNations(d).Find(n => (string.IsNullOrEmpty(n.Id) ? "nation" : n.Id) == g.Nation) == null) e.Add(p + ".nation: unknown nation '" + g.Nation + "'.");
            if (!string.IsNullOrEmpty(g.Town) && d.Towns.Find(t => t.Id == g.Town) == null) e.Add(p + ".town: unknown town '" + g.Town + "'.");
            return e;
        }

        static readonly string[] EventTypes = { "yield", "tax", "stimulus", "closeRoute", "embargo", "minWage", "wage", "publicService", "benefit", "pension", "population", "tariff", "borders", "interestRate", "productivity", "priceFloor", "priceCap", "ration", "randomEvents", "discovery", "exportPrice", "familySupport", "collegeFee", "researchSupport", "exchangeRate", "election", "govern", "rentCap", "propertyTax", "buildHomes", "mobilize", "demobilize", "war", "offensive", "peace", "blockade", "warFinance", "warBonds", "default" };

        /// <summary>Checks one event against a world definition.</summary>
        public static List<string> ValidateEvent(EventDefinition ev, WorldDefinition d, string p)
        {
            var e = new List<string>();
            if (ev == null) { e.Add(p + " is null."); return e; }
            p += " (" + ev.Type + ")";
            bool TownOk(bool required) { if (string.IsNullOrEmpty(ev.Town)) { if (required) e.Add(p + ".town is required."); return !required; } if (d.Towns.Find(t => t.Id == ev.Town) == null) { e.Add(p + ".town: unknown town '" + ev.Town + "'."); return false; } return true; }
            if (Array.IndexOf(EventTypes, ev.Type) < 0) { e.Add(p + ".type must be one of: " + string.Join(", ", EventTypes) + "."); return e; }
            bool NationOk(string id, string field) { if (AllNations(d).Find(n => (string.IsNullOrEmpty(n.Id) ? "nation" : n.Id) == id) == null) { e.Add(p + "." + field + ": unknown nation '" + id + "'."); return false; } return true; }
            if (!string.IsNullOrEmpty(ev.Nation) && ev.Type != "embargo") NationOk(ev.Nation, "nation");
            bool Need(string v, string field) { if (string.IsNullOrEmpty(v)) { e.Add(p + "." + field + " is required."); return false; } return true; }
            string[] goals = { "raid", "siege", "conquer" };
            switch (ev.Type)
            {
                case "embargo": NationOk(ev.From, "from"); NationOk(ev.To, "to"); break;
                case "benefit": case "pension": case "familySupport": TownOk(false); if (ev.Amount < 0) e.Add(p + ".amount (money per day) cannot be negative."); break;
                case "priceFloor": case "priceCap": case "ration":
                    TownOk(false);
                    if (d.Goods.Find(g => g.Id == ev.Good) == null) e.Add(p + ".good: unknown good '" + ev.Good + "'.");
                    if (ev.Amount < 0) e.Add(p + ".amount cannot be negative (0 lifts it).");
                    break;
                case "exportPrice":
                    if (string.IsNullOrEmpty(ev.Nation)) e.Add(p + ".nation is required (the exporting nation).");
                    if (d.Goods.Find(g => g.Id == ev.Good) == null) e.Add(p + ".good: unknown good '" + ev.Good + "'.");
                    if (ev.Amount < 0) e.Add(p + ".amount cannot be negative (0 lifts it).");
                    break;
                case "randomEvents": break;
                case "exchangeRate":
                    if (d.Settings?.Currencies == null || !d.Settings.Currencies.Enabled) { e.Add(p + " needs the currencies module (settings.currencies)."); break; }
                    if (!Need(ev.Nation, "nation")) break;
                    if (ev.Goal == "float") break;
                    if (ev.Goal != "peg") { e.Add(p + ".goal must be float or peg."); break; }
                    if (Need(ev.To, "to") && NationOk(ev.To, "to"))
                    {
                        string Money(string id) { var n = AllNations(d).Find(x => x.Id == id); return n?.Currency ?? id; }
                        if (Money(ev.To) == Money(ev.Nation)) e.Add(p + ": " + ev.Nation + " and " + ev.To + " use the same money.");
                    }
                    if (ev.Bp < 100 || ev.Bp > 100000) e.Add(p + ".bp (the fixed rate as a share of today's) must be 100..100000.");
                    break;
                case "election": case "govern":
                    if (d.Settings?.Politics == null || !d.Settings.Politics.Enabled) e.Add(p + " needs the politics module (settings.politics).");
                    if (ev.Type == "govern") Need(ev.Nation, "nation");
                    break;
                case "collegeFee": case "researchSupport":
                    if (d.Settings?.Knowledge == null || !d.Settings.Knowledge.Enabled) e.Add(p + " needs the education and technology module (settings.knowledge).");
                    TownOk(false); if (ev.Bp < 0 || ev.Bp > (ev.Type == "collegeFee" ? 50000 : 8000)) e.Add(p + ".bp must be 0.." + (ev.Type == "collegeFee" ? "50000" : "8000") + ".");
                    break;
                case "rentCap": case "propertyTax": case "buildHomes":
                    TownOk(false);
                    if (d.Settings?.Housing == null || !d.Settings.Housing.Enabled) e.Add(p + " needs the housing module (settings.housing).");
                    if (ev.Type == "propertyTax" && (ev.Bp < 0 || ev.Bp > 1000)) e.Add(p + ".bp (share of a home's value a year) must be 0..1000.");
                    if (ev.Type == "rentCap" && ev.Amount < -1) e.Add(p + ".amount (most a rent may rise in a year, in bp) must be -1 (no cap) or more.");
                    if (ev.Type == "buildHomes" && (ev.Amount <= 0 || ev.Amount > 100000)) e.Add(p + ".amount (homes per town) must be 1..100000.");
                    break;
                case "mobilize": if (Need(ev.Nation, "nation") && (ev.Bp < 0 || ev.Bp > 5000)) e.Add(p + ".bp (share of the workforce called up) must be 0..5000."); break;
                case "demobilize": case "default": Need(ev.Nation, "nation"); if (ev.Type == "default" && (ev.Bp <= 0 || ev.Bp > 10000)) e.Add(p + ".bp (share written off) must be 1..10000."); break;
                case "war": case "peace": case "blockade":
                    if (Need(ev.From, "from") && Need(ev.To, "to") && NationOk(ev.From, "from") && NationOk(ev.To, "to") && ev.From == ev.To) e.Add(p + ": from and to must be different nations.");
                    if (ev.Type == "war" && ev.Goal != null && Array.IndexOf(goals, ev.Goal) < 0) e.Add(p + ".goal must be raid, siege or conquer.");
                    if (ev.Type != "blockade") TownOk(false);
                    if (ev.Type == "peace" && (ev.Amount < 0 || ev.Days < 0)) e.Add(p + ": amount (reparations) and days cannot be negative.");
                    if (ev.Type == "blockade" && (ev.Bp <= 0 || ev.Bp > 10000)) e.Add(p + ".bp (share of running cargoes seized; 10000 = nothing gets through) must be 1..10000.");
                    break;
                case "offensive":
                    Need(ev.Nation, "nation"); TownOk(true);
                    if (ev.Goal != null && Array.IndexOf(goals, ev.Goal) < 0) e.Add(p + ".goal must be raid, siege or conquer.");
                    break;
                case "warFinance": Need(ev.Nation, "nation"); if (ev.Goal != "tax" && ev.Goal != "bonds" && ev.Goal != "print") e.Add(p + ".goal must be tax, bonds or print."); break;
                case "warBonds": Need(ev.Nation, "nation"); if (ev.Amount <= 0 || ev.Days < 0) e.Add(p + ".amount (bonds to sell) must be positive and days non-negative."); break;
                case "discovery":
                    TownOk(false);
                    var dr = d.Recipes.Find(r => r.Id == ev.Recipe);
                    if (dr == null || dr.Resource == null) e.Add(p + ".recipe: '" + ev.Recipe + "' is not a recipe with a resource.");
                    if (ev.Amount <= 0) e.Add(p + ".amount (units found) must be positive.");
                    break;
                case "yield":
                    TownOk(false);
                    if (!string.IsNullOrEmpty(ev.Recipe) && d.Recipes.Find(r => r.Id == ev.Recipe) == null) e.Add(p + ".recipe: unknown recipe '" + ev.Recipe + "'.");
                    if (ev.Bp < 0) e.Add(p + ".bp cannot be negative.");
                    break;
                case "tax":
                    TownOk(false);
                    if ((ev.IncomeTaxBp ?? 0) < 0 || (ev.IncomeTaxBp ?? 0) > 9000 || (ev.SalesTaxBp ?? 0) < 0 || (ev.SalesTaxBp ?? 0) > 9000) e.Add(p + ": tax rates must be 0..9000 bp.");
                    if (!ev.IncomeTaxBp.HasValue && !ev.SalesTaxBp.HasValue) e.Add(p + ": give incomeTaxBp and/or salesTaxBp.");
                    break;
                case "stimulus": TownOk(false); if (ev.Amount <= 0) e.Add(p + ".amount (money per head) must be positive."); break;
                case "closeRoute":
                    if (d.Routes.Find(r => (r.From == ev.From && r.To == ev.To) || (r.From == ev.To && r.To == ev.From)) == null) e.Add(p + ": no route between '" + ev.From + "' and '" + ev.To + "'.");
                    break;
                case "minWage": case "wage": TownOk(false); if (ev.Amount <= 0) e.Add(p + ".amount (wage per hour) must be positive."); break;
                case "publicService": TownOk(false); if (ev.Amount < 0) e.Add(p + ".amount (minutes per head) cannot be negative."); break;
                case "population": TownOk(false); if (ev.Bp < 0 || ev.Bp > 100000) e.Add(p + ".bp must be 0..100000."); break;
                case "interestRate":
                    if (AllNations(d).Find(n => (string.IsNullOrEmpty(n.Id) ? "nation" : n.Id) == ev.Nation) == null) e.Add(p + ".nation: unknown nation '" + ev.Nation + "'.");
                    if (ev.Bp < 0 || ev.Bp > 10000) e.Add(p + ".bp (rate per year) must be 0..10000.");
                    break;
                case "productivity":
                    TownOk(false);
                    if (!string.IsNullOrEmpty(ev.Recipe) && d.Recipes.Find(r => r.Id == ev.Recipe) == null) e.Add(p + ".recipe: unknown recipe '" + ev.Recipe + "'.");
                    if (ev.Bp <= 0 || ev.Bp > 100000) e.Add(p + ".bp must be 1..100000.");
                    break;
                case "tariff": case "borders":
                    if (AllNations(d).Find(n => (string.IsNullOrEmpty(n.Id) ? "nation" : n.Id) == ev.Nation) == null) e.Add(p + ".nation: unknown nation '" + ev.Nation + "'.");
                    if (ev.Type == "tariff" && (ev.Bp < 0 || ev.Bp > 50000)) e.Add(p + ".bp (tariff) must be 0..50000.");
                    break;
            }
            return e;
        }

        /// <summary>Things that load but are ignored, such as settings from earlier versions that RLife no longer uses.</summary>
        public static List<string> Warnings(WorldDefinition d)
        {
            var w = new List<string>();
            if (d.Settings?.Unused != null)
                foreach (var k in d.Settings.Unused.Keys.OrderBy(x => x, StringComparer.Ordinal))
                    w.Add("settings." + k + " is not used by RLife (v0.4): firms, prices and wages now come from agents' own decisions.");
            return w;
        }

        static List<NationDefinition> AllNations(WorldDefinition d)
        {
            var l = new List<NationDefinition>(d.Nations ?? new List<NationDefinition>());
            if (d.Nation != null) l.Add(d.Nation);
            return l;
        }

        static void CheckNeeds(List<NeedDefinition> needs, List<WantDefinition> wants, HashSet<string> goods, string p, List<string> e)
        {
            for (int i = 0; i < (needs?.Count ?? 0); i++)
            {
                if (!goods.Contains(needs[i].Good ?? "")) e.Add(p + ".needs[" + i + "]: unknown good '" + needs[i].Good + "'.");
                if (needs[i].PerHeadMilli < 0) e.Add(p + ".needs[" + i + "].perHeadMilli cannot be negative.");
                foreach (var sub in needs[i].Substitutes ?? new List<SubstituteDefinition>())
                {
                    if (!goods.Contains(sub.Good ?? "")) e.Add(p + ".needs[" + i + "].substitutes: unknown good '" + sub.Good + "'.");
                    if (sub.UnitsMilli <= 0) e.Add(p + ".needs[" + i + "].substitutes.unitsMilli must be positive.");
                }
            }
            for (int i = 0; i < (wants?.Count ?? 0); i++)
            {
                if (!goods.Contains(wants[i].Good ?? "")) e.Add(p + ".wants[" + i + "]: unknown good '" + wants[i].Good + "'.");
                if (wants[i].Weight <= 0) e.Add(p + ".wants[" + i + "].weight must be positive.");
            }
        }

        static bool IsLocalOwner(string owner, HashSet<string> households) => owner == "town" || (owner != null && households.Contains(owner));

        /// <summary>Loads a scenario file and appends its events to the world definition (and its name to the world name).</summary>
        /// <summary>Adds a scenario file's events to <paramref name="world"/>. With <paramref name="startDay"/>, every event is shifted so the first lands on that day (spacing kept).</summary>
        public static void ApplyScenario(WorldDefinition world, string scenarioPath, int? startDay = null)
        {
            if (!File.Exists(scenarioPath)) throw new WorldValidationException(new[] { "Scenario file not found: " + scenarioPath });
            ScenarioDefinition sc;
            try { sc = JsonSerializer.Deserialize<ScenarioDefinition>(File.ReadAllText(scenarioPath), Options); }
            catch (JsonException e) { throw new WorldValidationException(new[] { "Scenario JSON error (line " + (e.LineNumber + 1) + "): " + FirstLine(e.Message) }); }
            if (sc == null) throw new WorldValidationException(new[] { "Scenario file is empty." });
            AddScenario(world, sc, startDay);
        }

        /// <summary>Adds a scenario's events, optionally shifted so the first one lands on <paramref name="startDay"/>. Used by the CLI and the Studio.</summary>
        public static void AddScenario(WorldDefinition world, ScenarioDefinition sc, int? startDay = null)
        {
            if (world.Events == null) world.Events = new List<EventDefinition>();
            var evs = sc.Events ?? new List<EventDefinition>();
            int shift = startDay.HasValue && evs.Count > 0 ? startDay.Value - evs.Min(x => x.Day) : 0;
            foreach (var ev in evs)
            {
                var copy = JsonSerializer.Deserialize<EventDefinition>(JsonSerializer.Serialize(ev, Options), Options);
                copy.Day = Math.Max(1, ev.Day + shift);
                world.Events.Add(copy);
            }
            foreach (var g in sc.Goals ?? new List<GoalDefinition>())
            {
                var copy = JsonSerializer.Deserialize<GoalDefinition>(JsonSerializer.Serialize(g, Options), Options);
                copy.From = Math.Max(1, g.From + shift); copy.Until = Math.Max(copy.From, g.Until + shift);
                (world.Goals ?? (world.Goals = new List<GoalDefinition>())).Add(copy);
            }
            if (sc.RandomEvents.HasValue) { if (world.Settings == null) world.Settings = new SettingsDefinition(); if (world.Settings.RandomEvents == null) world.Settings.RandomEvents = new RandomEventsDefinition(); world.Settings.RandomEvents.Enabled = sc.RandomEvents.Value; }
            if (!string.IsNullOrEmpty(sc.Name)) world.Name = world.Name + " - " + sc.Name;
        }

        public static WorldDefinition Load(string path)
        {
            if (!File.Exists(path)) throw new WorldValidationException(new[] { "File not found: " + path });
            return Parse(File.ReadAllText(path));
        }
    }
}
