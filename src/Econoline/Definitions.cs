using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Econoline
{
    // Plain data classes that mirror the world JSON. See docs/world-format.md for every field.
    // Money fields are long minor units (100 = 1 credit). Rates ending in "Bp" are basis points (10000 = 100%).
    // RLife (v0.4): strata, firms and markets in the file are templates; the engine generates individual
    // people, families and firms from them, and every outcome comes from those agents' decisions.

    /// <summary>Root of a world file.</summary>
    public sealed class WorldDefinition
    {
        public string Name { get; set; } = "Unnamed world";
        public ulong Seed { get; set; } = 1;
        /// <summary>Optional free text: where the data came from, what the world represents.</summary>
        public string Description { get; set; }
        /// <summary>Calendar year of day 1 (optional, used for date labels, e.g. 1972).</summary>
        public int StartYear { get; set; }
        public CurrencyDefinition Currency { get; set; } = new CurrencyDefinition();
        public SettingsDefinition Settings { get; set; } = new SettingsDefinition();
        public List<GoodDefinition> Goods { get; set; } = new List<GoodDefinition>();
        public List<RecipeDefinition> Recipes { get; set; } = new List<RecipeDefinition>();
        public List<NeedDefinition> Needs { get; set; } = new List<NeedDefinition>();
        public List<WantDefinition> Wants { get; set; } = new List<WantDefinition>();
        /// <summary>Legacy single nation (v0.1). Prefer <see cref="Nations"/>; if set, towns without a nation join it.</summary>
        public NationDefinition Nation { get; set; }
        public List<NationDefinition> Nations { get; set; } = new List<NationDefinition>();
        public List<TownDefinition> Towns { get; set; } = new List<TownDefinition>();
        public List<RouteDefinition> Routes { get; set; } = new List<RouteDefinition>();
        public List<TraderDefinition> Traders { get; set; } = new List<TraderDefinition>();
        public List<EventDefinition> Events { get; set; } = new List<EventDefinition>();
        /// <summary>Things to aim for in this world (optional). See <see cref="GoalDefinition"/>.</summary>
        public List<GoalDefinition> Goals { get; set; }
    }

    public sealed class CurrencyDefinition
    {
        public string Name { get; set; } = "credit";
        public string Symbol { get; set; } = "cr";
        public int MinorPerMajor { get; set; } = 100;
    }

    /// <summary>
    /// World settings. Only physical facts, institutions (taxes, notice periods, loan terms) and the spreads of
    /// human traits live here; no setting says when a firm opens, grows or closes.
    /// </summary>
    public sealed class SettingsDefinition
    {
        // ---- time and work
        public int WorkMinutesPerDay { get; set; } = 480;
        /// <summary>Real people each agent stands for (for reports and calibration; the simulation is unaffected).</summary>
        public int PeoplePerAgent { get; set; } = 1;
        /// <summary>Home production: what an adult with no job grows, forages or makes for the family's own table each day (null = none).</summary>
        public SubsistenceDefinition Subsistence { get; set; }

        // ---- modules (all on by default; switch off for a simpler or more controlled world)
        public bool PopulationDynamics { get; set; } = true;
        public bool FirmDynamics { get; set; } = true;
        public bool Migration { get; set; } = true;
        /// <summary>Random world events (droughts, fires, epidemics, discoveries, floods).</summary>
        public RandomEventsDefinition RandomEvents { get; set; } = new RandomEventsDefinition();

        // ---- markets
        /// <summary>Most a seller moves a price in one day (scaled by a random draw), as a share of the price.</summary>
        public int PriceStepBp { get; set; } = 150;
        /// <summary>Sellers each buyer knows per good; buyers buy from the cheapest known seller with stock.</summary>
        public int KnownSellers { get; set; } = 4;
        /// <summary>How much dearer a seller can seem to a family for being out of its way or not to its taste (basis points; each family and seller draws its own between 0 and this). 0 = every family buys from the cheapest seller it knows.</summary>
        public int SellerPreferenceBp { get; set; } = 2500;
        /// <summary>Margin a shop or trader wants over its purchase cost before it restocks.</summary>
        public int MerchantMarginBp { get; set; } = 1500;
        /// <summary>Daily sales value one shop worker can handle.</summary>
        public long ShopSalesPerWorker { get; set; } = 80000;
        public int HaulMinutesPer100UnitKm { get; set; } = 2;
        /// <summary>The good that trucks, trains and boats burn (none if empty). Carriers buy it before each trip; without it they cannot move.</summary>
        public string TransportFuel { get; set; }
        /// <summary>Thousandths of a unit of transport fuel burnt per 100 units of cargo per km (an empty vehicle burns as for a quarter load).</summary>
        public int TransportFuelPer100UnitKmMilli { get; set; } = 20;
        /// <summary>Capacity of a new ship when a family starts a shipping line in a port (0: no new shipping lines).</summary>
        public int ShipCapacity { get; set; }
        public int ShipSpeedKmPerDay { get; set; } = 450;
        /// <summary>Fuel a ship burns per unit-km, in basis points of a lorry's.</summary>
        public int ShipFuelUseBp { get; set; } = 1500;

        // ---- labour (institutions)
        /// <summary>Most a firm moves its wage offer in one week (scaled by a random draw).</summary>
        public int WageStepBp { get; set; } = 150;
        /// <summary>Share of surplus staff a healthy firm lets go per week. Hiring and firing costs make real firms adjust slowly (labour hoarding); a firm short of cash cuts at 50% a week.</summary>
        public int LayoffShareBp { get; set; } = 1200;
        /// <summary>Share of local inflation a firm that can afford it adds to its pay each year (cost-of-living clauses and wage expectations); halved when local unemployment is above 10%.</summary>
        public int WageIndexationBp { get; set; } = 5000;
        /// <summary>Days of full output a mine or well (a resource recipe whose good keeps) can store before it cuts production.</summary>
        public int CommodityStorageDays { get; set; } = 15;
        /// <summary>A worker changes job only for an offer this much above their current pay.</summary>
        public int SwitchCostBp { get; set; } = 1000;
        /// <summary>Employers an unemployed person can apply to per day.</summary>
        public int ApplicationsPerDay { get; set; } = 3;
        public int SkillGrowthPerYearBp { get; set; } = 300;
        public int SkillDecayPerYearBp { get; set; } = 500;

        // ---- households
        /// <summary>Share of income above the cost of needs that a family spends (the rest is saved).</summary>
        public int SpendSurplusBp { get; set; } = 8500;
        /// <summary>Share of wealth above (or below) its target a family spends down (or saves up) per month.</summary>
        public int WealthAdjustPerMonthBp { get; set; } = 1500;
        /// <summary>Days of spending a family keeps as cash; the rest goes to the bank.</summary>
        public int CashBufferDays { get; set; } = 20;
        /// <summary>Average family size used when generating families from strata (thousandths).</summary>
        public int FamilySizeMilli { get; set; } = 2600;

        // ---- firms
        public int FirmReserveDays { get; set; } = 30;
        public int DividendDays { get; set; } = 30;
        /// <summary>Months of costs a founder plans as working capital.</summary>
        /// <summary>Cargo of a newly started carrier, in units. 0 stops carriers being started or wound up.</summary>
        public int CarrierCapacity { get; set; } = 3000;
        /// <summary>Road speed of a newly started carrier.</summary>
        public int CarrierSpeedKmPerDay { get; set; } = 40;
        /// <summary>Monthly chance that a long-unemployed adult starts working on their own account (scaled by the family's entrepreneurship). US data: about 2% a month. 0 turns it off.</summary>
        public int SelfEmploymentPerMonthBp { get; set; } = 200;
        /// <summary>Most workers a new firm hires at once; it grows after that by hiring. Real start-ups average about six employees.</summary>
        public int StartupMaxWorkers { get; set; } = 30;
        public int StartupMonths { get; set; } = 2;

        // ---- capital and technology
        public string CapitalGood { get; set; }
        public int CapitalPerWorker { get; set; } = 1;
        public int CapitalBoostBp { get; set; } = 5000;
        public int DepreciationPerYearBp { get; set; } = 1500;
        public int StartingEquipmentBp { get; set; } = 7000;
        public int ProductivityGrowthPerYearBp { get; set; }

        // ---- finance
        public int LoanSpreadBp { get; set; } = 300;
        public int LoanTermDays { get; set; } = 720;
        public int LoanGraceDays { get; set; } = 45;
        public int BankReserveRatioBp { get; set; } = 1000;
        /// <summary>When a town in a slump (see BorrowAboveUnemploymentBp) falls below about four months of spending, it borrows the shortfall from the bank's spare reserves (and repays in good times), as real governments do in a slump. Off: spending must be cut instead.</summary>
        public bool PublicBorrowing { get; set; } = true;
        /// <summary>A town borrows only while its unemployment is above this: deficits in slumps, not in booms.</summary>
        public int BorrowAboveUnemploymentBp { get; set; } = 800;
        /// <summary>Share of a defaulted loan the bank expects to lose.</summary>
        public int LossGivenDefaultBp { get; set; } = 6000;
        /// <summary>Extra yearly interest per unit of estimated default probability.</summary>
        public int RiskPremiumBp { get; set; } = 3000;
        /// <summary>Central bank sets the policy rate from inflation and unemployment.</summary>
        public bool AutomaticRate { get; set; }
        public int InflationTargetBp { get; set; } = 200;
        public int NeutralRateBp { get; set; } = 400;
        /// <summary>New money the central bank creates per year as a share of the money stock, remitted to the national treasury as seigniorage (logged as issued).
        /// With AutomaticRate on it also leans against inflation: more when prices rise slower than the target, less (down to none) when faster.</summary>
        public int MoneyGrowthPerYearBp { get; set; }

        // ---- people and demography
        public int LifeExpectancyYears { get; set; } = 72;
        public int InfantMortalityBp { get; set; } = 200;
        /// <summary>Children per woman over a lifetime when needs are met (x100: 250 = 2.5).</summary>
        public int FertilityX100 { get; set; } = 250;
        public int AdultAge { get; set; } = 18;
        public int RetirementAge { get; set; } = 65;
        public int SchoolStartAge { get; set; } = 6;
        public int SchoolEndAge { get; set; } = 16;
        public int EducationSkillPerYearBp { get; set; } = 300;
        /// <summary>Single adults under 60 who move in with a partner in a year.</summary>
        public int PairingPerYearBp { get; set; } = 1500;
        /// <summary>Couples who part in a year, married or not (0: never).</summary>
        public int SeparationPerYearBp { get; set; } = 300;
        public int LeaveHomePerYearBp { get; set; } = 2500;
        public int FamineMortalityPerYearBp { get; set; } = 10000;
        public long MovingCostPerKm { get; set; } = 40;

        // ---- nature
        /// <summary>Share of today's good or bad weather still there tomorrow (9950: a spell fades over some seven months).</summary>
        public int WeatherPersistenceBp { get; set; } = 9950;
        /// <summary>Most the weather changes in a day. With the defaults a crop with yieldVarianceBp 2500 varies by about a tenth from year to year, as real national cereal yields do.</summary>
        public int WeatherVolatilityBp { get; set; } = 1000;

        /// <summary>Armies, battles, occupation and war finance.</summary>
        public WarSettingsDefinition War { get; set; } = new WarSettingsDefinition();

        /// <summary>Homes, rents, mortgages and building (off unless given; <c>"housing": {}</c> turns it on with real-world defaults).</summary>
        public HousingSettingsDefinition Housing { get; set; }

        /// <summary>Each nation has its own money and exchange rates move (off unless given; <c>"currencies": {}</c> turns it on).</summary>
        public CurrencySettingsDefinition Currencies { get; set; }

        /// <summary>College, retraining, research and the spread of better ways of working (off unless given; <c>"knowledge": {}</c> turns it on).</summary>
        public KnowledgeSettingsDefinition Knowledge { get; set; }

        /// <summary>Families pool their savings to start, buy and own businesses together (off unless given; <c>"partners": {}</c> turns it on).</summary>
        public PartnerSettingsDefinition Partners { get; set; }

        /// <summary>Approval, elections, strikes and governments that react (off unless given; <c>"politics": {}</c> turns it on).</summary>
        public PoliticsSettingsDefinition Politics { get; set; }

        public TraitsDefinition Traits { get; set; } = new TraitsDefinition();

        /// <summary>Fields this version no longer uses (e.g. v0.3 rule settings); the validator names them.</summary>
        [JsonExtensionData] public Dictionary<string, JsonElement> Unused { get; set; }
    }

    /// <summary>
    /// The housing module. The shares describe the opening stock of homes; after that owners, tenants, buyers, builders and banks decide.
    /// Defaults are typical of rich countries: about two thirds own their home, rent takes about a quarter of income, gross yields are near 6%.
    /// </summary>
    public sealed class HousingSettingsDefinition
    {
        public bool Enabled { get; set; } = true;
        /// <summary>The good that repairs and new homes are made of. If the world has none with this id, a labour-only building trade is added.</summary>
        public string Good { get; set; } = "building";
        /// <summary>Share of each town's workers that start in the building trade, when it is added.</summary>
        public int BuildersBp { get; set; } = 450;
        /// <summary>Opening rent of an average home, as a share of the average family's income.</summary>
        public int RentShareBp { get; set; } = 2500;
        /// <summary>Opening yearly rent as a share of a home's price.</summary>
        public int RentYieldBp { get; set; } = 600;
        /// <summary>Opening share of families who own the home they live in (richer and older families more often).</summary>
        public int OwnersBp { get; set; } = 6500;
        /// <summary>Opening share of those owners who still have a mortgage.</summary>
        public int MortgagedBp { get; set; } = 5000;
        /// <summary>Homes owned and let by the town, as a share of families; they go to the poorest tenants.</summary>
        public int SocialBp { get; set; } = 1000;
        /// <summary>Rent of a town-owned home: at most this share of the tenant's income.</summary>
        public int SocialRentBp { get; set; } = 2500;
        /// <summary>Opening share of homes that stand empty, and the share at which landlords neither raise nor cut what they ask.</summary>
        public int VacancyBp { get; set; } = 500;
        /// <summary>Units of building work in an average home (0: enough to make building cost about 65% of the opening price).</summary>
        public long WorkPerHome { get; set; }
        /// <summary>Days it takes to build a home.</summary>
        public int BuildDays { get; set; } = 180;
        /// <summary>Repairs a home needs each year, as a share of the work in it.</summary>
        public int RepairsPerYearBp { get; set; } = 150;
        /// <summary>Profit builders of homes want over the cost of the work.</summary>
        public int BuilderMarginBp { get; set; } = 1000;
        /// <summary>Homes a family views before it chooses.</summary>
        public int Viewings { get; set; } = 8;
        /// <summary>Most that what is asked for an empty home moves in a week.</summary>
        public int AskStepPerWeekBp { get; set; } = 20;
        /// <summary>Most that a seller's asking price moves in a month.</summary>
        public int SaleStepPerMonthBp { get; set; } = 100;
        /// <summary>Months of sales usually on the market: with more than this unsold, asking prices come down.</summary>
        public int MonthsOnSale { get; set; } = 6;
        /// <summary>How far a sitting tenant's rent moves toward the going rent at each yearly review.</summary>
        public int SittingTenantBp { get; set; } = 5000;
        /// <summary>Share of the rent a poor family cannot carry that a town with family support pays (up to the going rent of an ordinary home).</summary>
        public int RentSupportBp { get; set; } = 8000;
        /// <summary>Days of unpaid rent before a tenant is evicted.</summary>
        public int EvictionDays { get; set; } = 90;
        /// <summary>Days of missed payments before a bank takes the home.</summary>
        public int RepossessionDays { get; set; } = 150;
        /// <summary>Mortgage interest over the central bank's rate.</summary>
        public int MortgageSpreadBp { get; set; } = 150;
        /// <summary>Length of a new mortgage.</summary>
        public int MortgageMonths { get; set; } = 300;
        /// <summary>Most a bank lends against a home, as a share of its price; the rest is the buyer's deposit.</summary>
        public int MaxLoanToValueBp { get; set; } = 8500;
        /// <summary>Most of a family's income a bank lets debt payments take.</summary>
        public int MaxPaymentShareBp { get; set; } = 3300;
        /// <summary>Interest on a personal loan, over the central bank's rate.</summary>
        public int PersonalSpreadBp { get; set; } = 800;
        /// <summary>Share of renting families who look at homes to buy in a month.</summary>
        public int HouseHuntPerMonthBp { get; set; } = 1000;
        /// <summary>Share of well-off owners who consider buying a home to let in a month.</summary>
        public int InvestPerMonthBp { get; set; } = 500;
        /// <summary>How much more than the rent of the same home families will pay to own it.</summary>
        public int OwningWorthBp { get; set; } = 2500;
        /// <summary>How much of last year's price change buyers expect to go on (people extrapolate; this is what makes booms and slumps).</summary>
        public int TrendBeliefBp { get; set; } = 2500;
        /// <summary>Share of what it could spend on comforts that a family saving for a home puts aside.</summary>
        public int HomeSavingBp { get; set; } = 2000;
        /// <summary>How many times likelier a person without a home is to die than others their age.</summary>
        public int HomelessMortalityX100 { get; set; } = 300;
    }

    /// <summary>The currencies module (settings.currencies). Needs nations.</summary>
    public sealed class CurrencySettingsDefinition
    {
        public bool Enabled { get; set; } = true;
        /// <summary>Size of the exchange market: what it holds of each currency, as a share of an average nation's money. A smaller market swings more.</summary>
        public int MarketDepthBp { get; set; } = 2000;
        /// <summary>Most of a bank's assets it will hold in foreign money when that looks cheap or pays better interest.</summary>
        public int BankAbroadBp { get; set; } = 2000;
        /// <summary>How fast banks expect a currency to return to where prices at home and abroad match, a year.</summary>
        public int ReturnPerYearBp { get; set; } = 2000;
        /// <summary>How fast they expect a short swing away from the last months' rate to pass, a year (20000: within half a year).</summary>
        public int SwingReturnBp { get; set; } = 20000;
        /// <summary>Foreign money a central bank with a fixed rate starts with, as a share of what the exchange market holds (10000 with the default market: a fifth of the nation's money, the usual yardstick for safe reserves).</summary>
        public int ReservesBp { get; set; } = 10000;
        /// <summary>How far a fixed rate may stray before the central bank steps in.</summary>
        public int PegBandBp { get; set; } = 100;
        /// <summary>Change in a currency's value over a year, in percent, that makes the news.</summary>
        public int NewsMovePct { get; set; } = 10;
    }

    /// <summary>The education and technology module (settings.knowledge).</summary>
    public sealed class KnowledgeSettingsDefinition
    {
        public bool Enabled { get; set; } = true;
        /// <summary>Share of the public staff who teach (about a quarter in most rich countries).</summary>
        public int TeacherShareBp { get; set; } = 2500;
        /// <summary>Children one teacher can teach well; with more, they learn less.</summary>
        public int PupilsPerTeacher { get; set; } = 15;
        /// <summary>Years of study after coming of age (0: nobody studies on).</summary>
        public int CollegeYears { get; set; } = 4;
        /// <summary>Pay and output gained by each year of it (studies of many countries find 8-10%).</summary>
        public int CollegeSkillPerYearBp { get; set; } = 900;
        /// <summary>Yearly fee as a share of a year's average pay. Events can change it.</summary>
        public int CollegeFeeBp { get; set; } = 1500;
        /// <summary>Adults with a degree at the start.</summary>
        public int OpeningGraduatesBp { get; set; } = 3000;
        /// <summary>People out of work for three months who take a month's course, of those who can afford it.</summary>
        public int RetrainPerMonthBp { get; set; } = 1000;
        /// <summary>How much firms differ at the start in how well they work.</summary>
        public int OpeningSpreadBp { get; set; } = 1000;
        /// <summary>Share of its work a business with a 10% profit margin puts into research (more with more profit, up to three times this).</summary>
        public int ResearchBp { get; set; } = 200;
        /// <summary>Smallest staff with which a business does research.</summary>
        public int ResearchMinWorkers { get; set; } = 5;
        /// <summary>Chance in a year that such research finds a better way of working.</summary>
        public int IdeasPerYearBp { get; set; } = 2000;
        /// <summary>What an idea adds to output on average.</summary>
        public int IdeaGainBp { get; set; } = 350;
        /// <summary>Ideas that turn out to be five times as good, and make the news.</summary>
        public int BreakthroughBp { get; set; } = 300;
        /// <summary>How much of the gap to the best business in town a firm closes in a year by copying (half that for the towns it trades with).</summary>
        public int DiffusionPerYearBp { get; set; } = 1500;
    }

    /// <summary>The partners module (settings.partners).</summary>
    public sealed class PartnerSettingsDefinition
    {
        public bool Enabled { get; set; } = true;
        /// <summary>Most families that own one business together.</summary>
        public int MaxPartners { get; set; } = 5;
        /// <summary>Families a founder asks, relatives first.</summary>
        public int Asked { get; set; } = 20;
        /// <summary>Extra yearly return a partner wants over what a business of its own would have to earn, since somebody else runs it.</summary>
        public int PartnerPremiumBp { get; set; } = 300;
        /// <summary>Most of its savings a family puts into somebody else's business (less for the cautious).</summary>
        public int MostOfSavingsBp { get; set; } = 2500;
        /// <summary>Smallest part of the money needed that a partner brings.</summary>
        public int SmallestStakeBp { get; set; } = 500;
        /// <summary>Least the family in charge must put up itself before others trust it with their money.</summary>
        public int LeadStakeBp { get; set; } = 2000;
        /// <summary>Businesses with at least this many workers belong to several families from the start.</summary>
        public int OpeningSharedFrom { get; set; } = 20;
    }

    /// <summary>The politics module (settings.politics). Needs nations.</summary>
    public sealed class PoliticsSettingsDefinition
    {
        public bool Enabled { get; set; } = true;
        /// <summary>The parties, the same in every nation (null: a workers', a centre and an enterprise party).</summary>
        public List<PartyDefinition> Parties { get; set; }
        /// <summary>Governments change policy by themselves; false leaves only approval, elections and strikes.</summary>
        public bool Reacts { get; set; } = true;
        /// <summary>Days between elections.</summary>
        public int TermDays { get; set; } = 1440;
        /// <summary>Day of the first election.</summary>
        public int FirstElectionDay { get; set; } = 720;
        /// <summary>Youngest age at which people vote.</summary>
        public int VotingAge { get; set; } = 18;
        /// <summary>Share of adults who vote.</summary>
        public int TurnoutBp { get; set; } = 7000;
        /// <summary>Approval of the government at the start, and what a new government is given the benefit of.</summary>
        public int OpeningApprovalBp { get; set; } = 5000;
        /// <summary>Approval of a family with nothing to complain about.</summary>
        public int ContentApprovalBp { get; set; } = 6500;
        /// <summary>How far a family's opinion moves in a month toward what its life now suggests.</summary>
        public int MemoryBp { get; set; } = 1500;
        /// <summary>Approval below which a government is in danger of falling.</summary>
        public int FallApprovalBp { get; set; } = 2500;
        /// <summary>Months of such low approval before an early election (0: never).</summary>
        public int FallMonths { get; set; } = 6;
        /// <summary>Approval in a town below which its workers may strike (0: never).</summary>
        public int StrikeApprovalBp { get; set; } = 3000;
        /// <summary>Chance of a strike in a month of such low approval.</summary>
        public int StrikeChanceBp { get; set; } = 1500;
        /// <summary>Days before a government changes the same policy again.</summary>
        public int PolicyDays { get; set; } = 180;

        /// <summary>The parties used when the file names none.</summary>
        public static List<PartyDefinition> UsualParties() => new List<PartyDefinition>
        {
            new PartyDefinition { Id = "workers", Name = "Workers' Party", Jobs = 8, Prices = 3, Food = 8, Housing = 7, Taxes = 1, Peace = 5, Protection = 6 },
            new PartyDefinition { Id = "centre", Name = "Centre Union", Jobs = 5, Prices = 5, Food = 5, Housing = 4, Taxes = 5, Peace = 5, Protection = 3 },
            new PartyDefinition { Id = "enterprise", Name = "Enterprise Party", Jobs = 5, Prices = 7, Food = 1, Housing = 2, Taxes = 9, Peace = 3, Protection = 2 },
        };
    }

    /// <summary>A party: how much it cares about each issue, 0 to 10. This decides who votes for it and what it does in office.</summary>
    public sealed class PartyDefinition
    {
        /// <summary>Short id.</summary>
        public string Id { get; set; }
        /// <summary>Name in the news (default: the id).</summary>
        public string Name { get; set; }
        /// <summary>Unemployment.</summary>
        public int Jobs { get; set; } = 5;
        /// <summary>The cost of living.</summary>
        public int Prices { get; set; } = 5;
        /// <summary>Families going without; support for the poor.</summary>
        public int Food { get; set; } = 5;
        /// <summary>Rents and homelessness (6 or more: in favour of rent caps).</summary>
        public int Housing { get; set; } = 5;
        /// <summary>Low taxes.</summary>
        public int Taxes { get; set; } = 5;
        /// <summary>Ending wars.</summary>
        public int Peace { get; set; } = 5;
        /// <summary>Keeping foreign goods out (6 or more: raises tariffs to save jobs; 3 or more: answers others' tariffs).</summary>
        public int Protection { get; set; } = 3;
    }

    /// <summary>A trait's average and how widely people differ (triangular spread of +/- spreadBp around the mean).</summary>
    public sealed class TraitDefinition
    {
        public int Mean { get; set; }
        public int SpreadBp { get; set; } = 5000;
        public TraitDefinition() { }
        public TraitDefinition(int mean, int spreadBp) { Mean = mean; SpreadBp = spreadBp; }
    }

    /// <summary>Human traits. Every person and firm draws its own value from each spread.</summary>
    public sealed class TraitsDefinition
    {
        public TraitDefinition PatienceMonths { get; set; } = new TraitDefinition(2, 7000);
        public TraitDefinition RiskAversionBp { get; set; } = new TraitDefinition(6000, 5000);
        public TraitDefinition PriceSearchBp { get; set; } = new TraitDefinition(400, 8000);
        public TraitDefinition MobilityBp { get; set; } = new TraitDefinition(10000, 8000);
        public TraitDefinition AdaptationBp { get; set; } = new TraitDefinition(800, 6000);
        public TraitDefinition EntrepreneurshipBp { get; set; } = new TraitDefinition(60, 9000);
        public TraitDefinition ReservationDecayBp { get; set; } = new TraitDefinition(300, 6000);
        public TraitDefinition JobSearchBp { get; set; } = new TraitDefinition(500, 8000);
        public TraitDefinition InventoryDays { get; set; } = new TraitDefinition(6, 5000);
        public TraitDefinition MarkupFloorBp { get; set; } = new TraitDefinition(500, 8000);
        /// <summary>The most a firm marks up its normal unit cost, however short supply is (cost-plus pricing).</summary>
        public TraitDefinition MarkupCeilingBp { get; set; } = new TraitDefinition(8000, 5000);
    }

    public sealed class RandomEventsDefinition
    {
        public bool Enabled { get; set; } = true;
        public int DroughtPerYearBp { get; set; } = 1200;
        public int FirePerYearBp { get; set; } = 2500;
        public int EpidemicPerYearBp { get; set; } = 400;
        public int DiscoveryPerYearBp { get; set; } = 300;
        public int FloodPerYearBp { get; set; } = 600;
    }

    public sealed class GoodDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public long BasePrice { get; set; }
        public int SpoilPerDayBp { get; set; }
    }

    public sealed class RecipeDefinition
    {
        public string Id { get; set; }
        public Dictionary<string, int> Inputs { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, int> Outputs { get; set; } = new Dictionary<string, int>();
        public int Minutes { get; set; }
        public int SeasonalityBp { get; set; }
        public int PeakDay { get; set; }
        /// <summary>Sensitivity to the weather (bp of the weather swing; farming and fishing high, workshops 0).</summary>
        public int YieldVarianceBp { get; set; }
        public ResourceDefinition Resource { get; set; }
        /// <summary>Days a new firm of this recipe spends building (a well, a mine, a mill) before it produces anything. Firms in the world file at day 0 are already built.</summary>
        public int BuildDays { get; set; }
    }

    public sealed class ResourceDefinition
    {
        public long Capacity { get; set; }
        public int RegrowPerDayBp { get; set; }
    }

    public sealed class SubsistenceDefinition
    {
        /// <summary>The good made at home (usually the staple food).</summary>
        public string Good { get; set; }
        /// <summary>Units per idle adult per day, in thousandths.</summary>
        public int PerIdleAdultMilli { get; set; } = 600;
    }

    public sealed class NeedDefinition
    {
        public string Good { get; set; }
        public int PerHeadMilli { get; set; }
        public List<SubstituteDefinition> Substitutes { get; set; }
    }

    public sealed class SubstituteDefinition
    {
        public string Good { get; set; }
        public int UnitsMilli { get; set; } = 1000;
    }

    public sealed class WantDefinition
    {
        public string Good { get; set; }
        public int Weight { get; set; } = 1;
        public int LuxuryBp { get; set; }
    }

    public sealed class NationDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; } = "Nation";
        public int TariffBp { get; set; }
        public bool OpenBorders { get; set; } = true;
        public List<NeedDefinition> Needs { get; set; }
        public List<WantDefinition> Wants { get; set; }
        public long Treasury { get; set; }
        public int TaxShareBp { get; set; }
        public long Reserve { get; set; }
        public BankDefinition Bank { get; set; }
        /// <summary>The nation's army (optional; one is raised when the nation mobilises or goes to war).</summary>
        public ArmyDefinition Army { get; set; }
        /// <summary>With settings.currencies: the id of its money (default: its own; nations that give the same id share it).</summary>
        public string Currency { get; set; }
        /// <summary>What its money is called (default: the nation's name and the world currency's).</summary>
        public string CurrencyName { get; set; }
        /// <summary>Holds its money fixed to this currency (an id) for as long as its reserves last; leave out to let it float.</summary>
        public string PegTo { get; set; }
        /// <summary>The party in office at the start (an id from settings.politics.parties; default: the one people would elect).</summary>
        public string Party { get; set; }
    }


    /// <summary>A nation's army: who commands its supplies and where it is based.</summary>
    public sealed class ArmyDefinition
    {
        public string Name { get; set; }
        /// <summary>Town the army is based in and buys its supplies around (default: the nation's first town).</summary>
        public string Home { get; set; }
        /// <summary>Peacetime army, as a share of the workforce (bp). Most modern nations keep 0.5-1.5% under arms.</summary>
        public int SoldiersBp { get; set; } = 100;
        /// <summary>Opening cash of the army (issued, logged).</summary>
        public long Cash { get; set; }
    }

    /// <summary>A supply an army buys for every soldier each day.</summary>
    public sealed class RationDefinition
    {
        public string Good { get; set; }
        public int PerSoldierMilli { get; set; }
    }

    /// <summary>
    /// How war works. Every figure is a physical or historical rate; see docs/war-design.md for the sources.
    /// Armies, pay and supplies are ordinary agents and money: nothing here creates money or goods.
    /// </summary>
    public sealed class WarSettingsDefinition
    {
        /// <summary>The war module. Off: war events are refused and no army is raised.</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>Share of the workforce both sides call up when a war starts, unless they have already mobilised more (bp). In 1944 the US had about a quarter of its labour force in uniform.</summary>
        public int WarDraftBp { get; set; } = 1000;
        /// <summary>What each soldier uses a day. Empty: the world's needs at <see cref="RationBp"/> of a civilian's.</summary>
        public List<RationDefinition> Rations { get; set; }
        /// <summary>A soldier's use of each need when rations are not listed (bp of a civilian adult's). A WWII soldier needed several times a civilian's supplies.</summary>
        public int RationBp { get; set; } = 15000;
        /// <summary>The good that arms the army (default: the capital good). None: equipment does not count.</summary>
        public string EquipmentGood { get; set; }
        /// <summary>Units of equipment each soldier needs to be fully armed (thousandths).</summary>
        public int EquipmentPerSoldierMilli { get; set; } = 500;
        /// <summary>Equipment used up per soldier per day of fighting (thousandths).</summary>
        public int MunitionsPerBattleDayMilli { get; set; } = 20;
        /// <summary>Soldier's pay as a share of a day's average wage at home (bp), sent to the family. US privates in 1943 earned about a third of a factory wage, plus keep.</summary>
        public int PayBp { get; set; } = 5000;
        /// <summary>Days of rations the army keeps in its depot.</summary>
        public int SupplyDays { get; set; } = 30;
        /// <summary>Days of rations the army carries in the field.</summary>
        public int FieldSupplyDays { get; set; } = 10;
        /// <summary>Most of the peacetime gap to the draft target called up per week (induction takes weeks).</summary>
        public int MobilisePerWeekBp { get; set; } = 1250;
        /// <summary>Share of soldiers above the peacetime army sent home per week after a war. The US took about a year to bring 12 million home after 1945.</summary>
        public int DemobilisePerWeekBp { get; set; } = 500;
        /// <summary>Oldest age called up.</summary>
        public int DraftMaxAge { get; set; } = 45;
        /// <summary>Women are called up as well as men.</summary>
        public bool DraftWomen { get; set; }
        public int MarchKmPerDay { get; set; } = 20;
        /// <summary>Strength multiplier for an army defending its own (or its occupied) town. The rule of thumb is that attackers need about three to one.</summary>
        public int DefenceBonusBp { get; set; } = 20000;
        /// <summary>Casualties per day of battle at even strength (bp of the army). Dupuy's divisional data: 1-3% a day.</summary>
        public int CasualtyPerDayBp { get; set; } = 150;
        /// <summary>Share of casualties killed; the rest are wounded and sent home. About 1 in 4 in 20th-century wars.</summary>
        public int KilledShareBp { get; set; } = 2500;
        /// <summary>An army retreats when its morale falls below this.</summary>
        public int RetreatMoraleBp { get; set; } = 3000;
        /// <summary>Daily chance a soldier deserts when the army has no food or pay.</summary>
        public int DesertionPerDayBp { get; set; } = 100;
        /// <summary>Townspeople who take up arms when a town without an army is besieged (bp of its population).</summary>
        public int GarrisonBp { get; set; } = 150;
        /// <summary>Days a town can hold out against a stronger besieger.</summary>
        public int SiegeDays { get; set; } = 45;
        /// <summary>Stock, equipment and pantries destroyed per day of battle in a town (bp).</summary>
        public int DamagePerDayBp { get; set; } = 100;
        /// <summary>Daily chance a firm in a battle is destroyed outright (bp).</summary>
        public int FirmLossPerDayBp { get; set; } = 60;
        /// <summary>Daily chance of death for a civilian in a battle (ppm).</summary>
        public int CivilianDeathPpmPerDay { get; set; } = 150;
        /// <summary>Daily chance a family flees a town under fire (bp); a fifth of this when an enemy army is next door.</summary>
        public int FleePerDayBp { get; set; } = 250;
        /// <summary>Share of a raided town's treasury and stock carried off.</summary>
        public int LootBp { get; set; } = 3000;
        /// <summary>Share of an occupied town's taxes paid to the occupier.</summary>
        public int TributeBp { get; set; } = 4000;
        /// <summary>Share of a defaulting nation's debts written off.</summary>
        public int DefaultHaircutBp { get; set; } = 5000;
        /// <summary>Months of unpaid interest on public debt after which a nation defaults.</summary>
        public int DefaultAfterMonths { get; set; } = 6;
        /// <summary>Share of savings above a few months' spending a family puts into war bonds during a bond drive (per month).</summary>
        public int BondSavingsBp { get; set; } = 1500;
    }

    public sealed class BankDefinition
    {
        public string Name { get; set; }
        public long Cash { get; set; }
        public int PolicyRateBp { get; set; } = 500;
        public string Owner { get; set; }
    }

    public sealed class TownDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public long Wage { get; set; }
        public long MinWage { get; set; }
        public int IncomeTaxBp { get; set; }
        public int SalesTaxBp { get; set; }
        public long Treasury { get; set; }
        public int PublicMinutesPerHead { get; set; }
        public long UnemploymentBenefit { get; set; }
        public long Pension { get; set; }
        public long SchoolFee { get; set; }
        /// <summary>Means-tested support, per head per day: tops up a family that has run out of money to this much income a head.</summary>
        public long FamilySupport { get; set; }
        /// <summary>Raise benefit, pension and support with local prices (default true).</summary>
        public bool IndexBenefits { get; set; } = true;
        public MarketDefinition Market { get; set; } = new MarketDefinition();
        public List<HouseholdDefinition> Households { get; set; } = new List<HouseholdDefinition>();
        public List<FirmDefinition> Firms { get; set; } = new List<FirmDefinition>();
        public string Nation { get; set; }
        public List<NeedDefinition> Needs { get; set; }
        public List<WantDefinition> Wants { get; set; }
        public List<string> CanBuild { get; set; }
        /// <summary>Where the town is drawn on the live map (any units; optional: without positions the map is laid out from the road distances).</summary>
        public double? X { get; set; }
        public double? Y { get; set; }
    }

    public sealed class MarketDefinition
    {
        public long Cash { get; set; }
        public string Owner { get; set; } = "town";
        public Dictionary<string, long> Stock { get; set; } = new Dictionary<string, long>();
        /// <summary>Opening going prices in this town, where they differ from the goods' base prices (an importing town pays the cost of bringing goods in).</summary>
        public Dictionary<string, long> Prices { get; set; }
    }

    public sealed class HouseholdDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Population { get; set; }
        public int Workforce { get; set; }
        public long Cash { get; set; }
        public int CashSpreadBp { get; set; } = 5000;
        public int SkillBp { get; set; } = 10000;
        public int SkillSpreadBp { get; set; } = 3000;
        public int TasteBp { get; set; } = 10000;
        public List<NeedDefinition> Needs { get; set; }
        public List<WantDefinition> Wants { get; set; }
    }

    public sealed class FirmDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Recipe { get; set; }
        public int Workers { get; set; }
        public int MaxWorkers { get; set; }
        public long Cash { get; set; }
        public string Owner { get; set; } = "town";
        public int Count { get; set; } = 1;
    }

    public sealed class RouteDefinition
    {
        public string From { get; set; }
        public string To { get; set; }
        public int DistanceKm { get; set; }
        /// <summary>A sea lane: only ships use it (and lorries only use roads). People can travel either way.</summary>
        public bool Sea { get; set; }
    }

    public sealed class TraderDefinition
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Home { get; set; }
        public long Cash { get; set; }
        public int Capacity { get; set; }
        public int SpeedKmPerDay { get; set; } = 40;
        public string Owner { get; set; }
        /// <summary>Transport fuel burnt, in basis points of the usual rate per unit-km (a tanker ship burns far less than a lorry: about 1500).</summary>
        public int FuelUseBp { get; set; } = 10000;
        /// <summary>A ship: it sails sea lanes only.</summary>
        public bool Sea { get; set; }
        public int Count { get; set; } = 1;
    }

    /// <summary>A scheduled shock or policy change, applied at the start of <see cref="Day"/>. See docs/world-format.md for the types.</summary>
    public sealed class EventDefinition
    {
        public int Day { get; set; }
        public string Type { get; set; }
        public string Label { get; set; }
        public string Nation { get; set; }
        public string Town { get; set; }
        public string Recipe { get; set; }
        public string Good { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public int Days { get; set; }
        public int Bp { get; set; } = 10000;
        public int? IncomeTaxBp { get; set; }
        public int? SalesTaxBp { get; set; }
        public long Amount { get; set; }
        /// <summary>War aim (war, offensive: raid, siege or conquer) or financing method (warFinance: tax, bonds or print).</summary>
        public string Goal { get; set; }
    }

    public sealed class ScenarioDefinition
    {
        public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>Optional: turn random world events on or off for this scenario.</summary>
        public bool? RandomEvents { get; set; }
        public List<EventDefinition> Events { get; set; } = new List<EventDefinition>();
        public List<GoalDefinition> Goals { get; set; }
    }
}
