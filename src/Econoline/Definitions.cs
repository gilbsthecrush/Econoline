using System.Collections.Generic;

namespace Econoline
{
    // Plain data classes that mirror the world JSON. See docs/world-format.md for every field.
    // Money fields are long minor units (100 = 1 credit). Rates ending in "Bp" are basis points (10000 = 100%).

    /// <summary>Root of a world file.</summary>
    public sealed class WorldDefinition
    {
        public string Name { get; set; } = "Unnamed world";
        public ulong Seed { get; set; } = 1;
        public CurrencyDefinition Currency { get; set; } = new CurrencyDefinition();
        public SettingsDefinition Settings { get; set; } = new SettingsDefinition();
        public List<GoodDefinition> Goods { get; set; } = new List<GoodDefinition>();
        public List<RecipeDefinition> Recipes { get; set; } = new List<RecipeDefinition>();
        public List<NeedDefinition> Needs { get; set; } = new List<NeedDefinition>();
        public List<WantDefinition> Wants { get; set; } = new List<WantDefinition>();
        /// <summary>Legacy single nation (v0.1). Prefer <see cref="Nations"/>; if set, towns without a nation join it.</summary>
        public NationDefinition Nation { get; set; }
        /// <summary>Nations, each with its own treasury, tariff, border policy and default needs and wants.</summary>
        public List<NationDefinition> Nations { get; set; } = new List<NationDefinition>();
        public List<TownDefinition> Towns { get; set; } = new List<TownDefinition>();
        public List<RouteDefinition> Routes { get; set; } = new List<RouteDefinition>();
        public List<TraderDefinition> Traders { get; set; } = new List<TraderDefinition>();
        /// <summary>Scheduled shocks and policy changes (optional).</summary>
        public List<EventDefinition> Events { get; set; } = new List<EventDefinition>();
    }

    public sealed class CurrencyDefinition
    {
        public string Name { get; set; } = "credit";
        public string Symbol { get; set; } = "cr";
        /// <summary>Minor units per major unit (100 means money is stored in hundredths).</summary>
        public int MinorPerMajor { get; set; } = 100;
    }

    /// <summary>Global tuning knobs. Every field has a sensible default.</summary>
    public sealed class SettingsDefinition
    {
        public int WorkMinutesPerDay { get; set; } = 480;
        public int RetailMarkupBp { get; set; } = 800;
        public int BidDiscountBp { get; set; } = 800;
        public int HandlingFeeBp { get; set; } = 200;
        public int TargetCoverDays { get; set; } = 4;
        public int TargetStepBp { get; set; } = 1000;
        public int SalesTrendDays { get; set; } = 7;
        public int MinPriceBp { get; set; } = 3000;
        public int MaxPriceBp { get; set; } = 40000;
        public int PriceElasticityBp { get; set; } = 10000;
        public int ReviewDays { get; set; } = 7;
        public int WageStepBp { get; set; } = 200;
        public int TargetUnemploymentBp { get; set; } = 1000;
        public int SavingsDays { get; set; } = 5;
        public int AlphaBp { get; set; } = 8500;
        public int LambdaBp { get; set; } = 1000;
        public int FirmReserveDays { get; set; } = 3;
        public int FirmMinMarginBp { get; set; } = 0;
        public int TillReserveDays { get; set; } = 2;
        public int TreasuryReserveDays { get; set; } = 14;
        public int RebateShareBp { get; set; } = 8000;
        public int HaulMinutesPer100UnitKm { get; set; } = 20;
        public int PriceDriftBp { get; set; } = 200;
        public int ServicesShareBp { get; set; } = 3000;
        public int PayoutDays { get; set; } = 1;
        public bool PopulationDynamics { get; set; } = true;
        public int BirthRatePerYearBp { get; set; } = 250;
        public int DeathRatePerYearBp { get; set; } = 200;
        public int FamineDeathPerYearBp { get; set; } = 40000;
        public int MigrationBp { get; set; } = 150;
        public int MigrationGapBp { get; set; } = 1500;
        public int MobilityBp { get; set; } = 20;
        public int MobilityThresholdBp { get; set; } = 4000;
        public int TraderMinMarginBp { get; set; } = 500;

        // ---- capital (v0.3): set capitalGood to switch on equipment
        /// <summary>Good firms buy as equipment (e.g. "tools"). Null or empty = no capital.</summary>
        public string CapitalGood { get; set; }
        /// <summary>Units of equipment per worker slot for full productivity.</summary>
        public int CapitalPerWorker { get; set; } = 1;
        /// <summary>Extra output of a fully equipped firm, in bp (5000 = +50%).</summary>
        public int CapitalBoostBp { get; set; } = 5000;
        /// <summary>Share of equipment that wears out per year.</summary>
        public int DepreciationPerYearBp { get; set; } = 2000;
        /// <summary>Technology: output of every recipe grows by this much per year.</summary>
        public int ProductivityGrowthPerYearBp { get; set; }

        // ---- credit (v0.3): needs a nation with a bank
        /// <summary>Share of a stratum's cash above its buffer that it deposits each payday at a 5% rate (scaled by the rate).</summary>
        public int DepositShareBp { get; set; } = 3000;
        /// <summary>Loan rate above the nation's policy rate.</summary>
        public int LoanSpreadBp { get; set; } = 300;
        public int LoanTermDays { get; set; } = 360;
        /// <summary>Days a loan may go unpaid before the firm defaults and is wound up.</summary>
        public int LoanGraceDays { get; set; } = 30;
        /// <summary>Cash a bank keeps against deposits before it lends.</summary>
        public int BankReserveRatioBp { get; set; } = 2000;
        /// <summary>Expected profit must cover loan payments this many times (bp).</summary>
        public int LoanCoverBp { get; set; } = 15000;

        // ---- firm lifecycle (v0.3)
        /// <summary>Firms open, grow, shrink and close on their own.</summary>
        public bool FirmDynamics { get; set; } = true;
        /// <summary>Margin (revenue over cost) that tempts a new firm into a market.</summary>
        public int EntryMarginBp { get; set; } = 2500;
        /// <summary>Stock cover (share of target) below which a market counts as short.</summary>
        public int EntryCoverBp { get; set; } = 8000;
        public int NewFirmWorkers { get; set; } = 10;
        /// <summary>Share of the start-up cost the founders pay themselves; the rest is borrowed if a bank will lend.</summary>
        public int FounderEquityBp { get; set; } = 5000;
        public int MaxFirmsPerRecipe { get; set; } = 4;
        /// <summary>Busy firms (share of capacity used) grow by expandStepBp each review.</summary>
        public int ExpandUtilisationBp { get; set; } = 9000;
        public int ShrinkUtilisationBp { get; set; } = 3000;
        public int ExpandStepBp { get; set; } = 2000;
        /// <summary>A private firm that loses money and sits mostly idle for this long closes.</summary>
        public int ExitLossDays { get; set; } = 84;
        /// <summary>Share of full equipment that the opening firms start with.</summary>
        public int StartingEquipmentBp { get; set; } = 6000;
    }

    public sealed class GoodDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Price per unit when the market holds exactly its target stock.</summary>
        public long BasePrice { get; set; }
        /// <summary>Share of stock that spoils every day (food rots, ore does not).</summary>
        public int SpoilPerDayBp { get; set; }
    }

    public sealed class RecipeDefinition
    {
        public string Id { get; set; }
        public Dictionary<string, int> Inputs { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> Outputs { get; set; } = new Dictionary<string, int>();
        /// <summary>Worker-minutes needed per batch.</summary>
        public int Minutes { get; set; }
        /// <summary>Peak seasonal swing of output, in bp (0 = none). Uses a deterministic triangle wave over a 360-day year.</summary>
        public int SeasonalityBp { get; set; }
        /// <summary>Day of year when output peaks.</summary>
        public int PeakDay { get; set; }
        /// <summary>Random daily yield noise, +/- this many bp (seeded).</summary>
        public int YieldVarianceBp { get; set; }
    }

    /// <summary>An essential good every resident consumes each day.</summary>
    public sealed class NeedDefinition
    {
        public string Good { get; set; }
        /// <summary>Thousandths of a unit per resident per day (1000 = one unit).</summary>
        public int PerHeadMilli { get; set; }
        /// <summary>Goods that can fill this need instead, with how many thousandths of a unit replace one unit. People switch when a substitute is at least 10% cheaper per unit of need.</summary>
        public List<SubstituteDefinition> Substitutes { get; set; }
    }

    public sealed class SubstituteDefinition
    {
        public string Good { get; set; }
        /// <summary>Thousandths of a unit of this good that replace one unit of the need (1500 = 1.5 units).</summary>
        public int UnitsMilli { get; set; } = 1000;
    }

    /// <summary>A discretionary good households buy from their spending envelope, split by weight.</summary>
    public sealed class WantDefinition
    {
        public string Good { get; set; }
        public int Weight { get; set; } = 1;
        /// <summary>How the weight changes with wealth: positive for luxuries (the rich buy more), negative for staples the poor lean on. Bp of extra weight per 100% of cash per head above the town average.</summary>
        public int LuxuryBp { get; set; }
    }

    public sealed class NationDefinition
    {
        /// <summary>Unique id that towns refer to (optional for the legacy single nation).</summary>
        public string Id { get; set; }
        public string Name { get; set; } = "Nation";
        /// <summary>Tariff on goods traders bring in from another nation, as a share of the sale, paid to the selling town.</summary>
        public int TariffBp { get; set; }
        /// <summary>Whether people may migrate to and from other nations (both sides must be open).</summary>
        public bool OpenBorders { get; set; } = true;
        /// <summary>Default needs for this nation's towns (overrides the world list).</summary>
        public List<NeedDefinition> Needs { get; set; }
        /// <summary>Default wants for this nation's towns (overrides the world list).</summary>
        public List<WantDefinition> Wants { get; set; }
        public long Treasury { get; set; }
        /// <summary>Share of every town tax receipt passed up to the nation.</summary>
        public int TaxShareBp { get; set; }
        /// <summary>Cash the nation keeps; everything above is granted to towns per head each review.</summary>
        public long Reserve { get; set; }
        /// <summary>The nation's bank (optional): takes deposits, lends to firms.</summary>
        public BankDefinition Bank { get; set; }
    }

    public sealed class BankDefinition
    {
        public string Name { get; set; }
        /// <summary>Opening capital (cash).</summary>
        public long Cash { get; set; }
        /// <summary>Policy interest rate per year: deposits earn it, loans pay it plus the spread.</summary>
        public int PolicyRateBp { get; set; } = 500;
        /// <summary>Who receives the bank's profit: "town:stratum", or empty for the nation's treasury.</summary>
        public string Owner { get; set; }
    }

    public sealed class TownDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>Opening wage per worked hour.</summary>
        public long Wage { get; set; }
        public long MinWage { get; set; }
        public int IncomeTaxBp { get; set; }
        public int SalesTaxBp { get; set; }
        public long Treasury { get; set; }
        /// <summary>Public-service worker-minutes per resident per day (clerks, wardens, upkeep).</summary>
        public int PublicMinutesPerHead { get; set; }
        public MarketDefinition Market { get; set; } = new MarketDefinition();
        public List<HouseholdDefinition> Households { get; set; } = new List<HouseholdDefinition>();
        public List<FirmDefinition> Firms { get; set; } = new List<FirmDefinition>();
        /// <summary>Nation id (optional).</summary>
        public string Nation { get; set; }
        /// <summary>Needs for this town (overrides nation and world).</summary>
        public List<NeedDefinition> Needs { get; set; }
        public List<WantDefinition> Wants { get; set; }
        /// <summary>Recipes new firms may be founded with here, besides those already in the town.</summary>
        public List<string> CanBuild { get; set; }
    }

    public sealed class MarketDefinition
    {
        public long Cash { get; set; }
        /// <summary>Owner of the till's profits: a household id in this town, or "town".</summary>
        public string Owner { get; set; } = "town";
        public Dictionary<string, long> Stock { get; set; } = new Dictionary<string, long>();
    }

    /// <summary>A household cohort: one social stratum of a town.</summary>
    public sealed class HouseholdDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Population { get; set; }
        public int Workforce { get; set; }
        public long Cash { get; set; }
        /// <summary>Scales this stratum's discretionary appetite (10000 = normal).</summary>
        public int TasteBp { get; set; } = 10000;
        /// <summary>Needs for this stratum only (overrides town, nation and world).</summary>
        public List<NeedDefinition> Needs { get; set; }
        public List<WantDefinition> Wants { get; set; }
    }

    public sealed class FirmDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Recipe { get; set; }
        public int MaxWorkers { get; set; }
        public long Cash { get; set; }
        /// <summary>A household id in this town, or "town" (profits go to the treasury).</summary>
        public string Owner { get; set; } = "town";
    }

    public sealed class RouteDefinition
    {
        public string From { get; set; }
        public string To { get; set; }
        public int DistanceKm { get; set; }
    }

    public sealed class TraderDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Home { get; set; }
        public long Cash { get; set; }
        public int Capacity { get; set; }
        public int SpeedKmPerDay { get; set; } = 40;
        /// <summary>"townId:householdId" or "townId:town".</summary>
        public string Owner { get; set; }
    }
}

namespace Econoline
{
    /// <summary>
    /// A scheduled shock or policy change, applied at the start of <see cref="Day"/>. Types:
    /// "yield" (recipe output x bp for days; drought, blight, boom), "tax" (new income/sales tax in a town),
    /// "stimulus" (new money issued per head to a town's households, logged), "closeRoute" (from/to blocked for days),
    /// "minWage" (new wage floor; the wage is lifted to it), "wage" (set the wage now), "publicService" (minutes per head),
    /// "population" (town population x bp: plague or baby boom), "tariff" (nation tariff bp), "borders" (nation open = amount 1, closed = 0), "interestRate" (nation policy rate bp), "productivity" (output x bp, permanently; optional recipe).
    /// </summary>
    public sealed class EventDefinition
    {
        public int Day { get; set; }
        public string Type { get; set; }
        /// <summary>Optional label shown in reports.</summary>
        public string Label { get; set; }
        /// <summary>Nation id for "tariff" and "borders".</summary>
        public string Nation { get; set; }
        /// <summary>Town id; for "yield" and "stimulus" leave empty to mean every town.</summary>
        public string Town { get; set; }
        public string Recipe { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public int Days { get; set; }
        /// <summary>Multiplier in bp for "yield" (5000 = half output).</summary>
        public int Bp { get; set; } = 10000;
        public int? IncomeTaxBp { get; set; }
        public int? SalesTaxBp { get; set; }
        /// <summary>Money per head for "stimulus"; wage per hour for "minWage"/"wage"; minutes for "publicService".</summary>
        public long Amount { get; set; }
    }
}

namespace Econoline
{
    /// <summary>A scenario file: a named list of events layered onto any world (see <see cref="WorldJson.ApplyScenario"/>).</summary>
    public sealed class ScenarioDefinition
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public System.Collections.Generic.List<EventDefinition> Events { get; set; } = new System.Collections.Generic.List<EventDefinition>();
    }
}
