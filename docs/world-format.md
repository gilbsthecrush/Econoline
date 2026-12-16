# World file format

A world is one JSON file. `//` and `/* */` comments and trailing commas are allowed. Property names are case-insensitive. Run `econoline validate world.json` to check a file: it reports every problem with its path (for example `towns[1].firms[2].recipe: unknown recipe 'smelt'`).

**Units.** Money is in *minor units* (`long`): with `minorPerMajor: 100`, `1250` means 12.50 credits. Rates ending in `Bp` are basis points: `10000` = 100%, `500` = 5%. Time is in days and worker-minutes.

## A minimal world

One town, to show the shape of the file:

```jsonc
{
  "name": "My world", "seed": 1,
  "settings": { "transportFuel": "oil" },                  // lorries and ships burn oil by the km
  "goods": [
    { "id": "grain", "basePrice": 100, "spoilPerDayBp": 20 },
    { "id": "food",  "basePrice": 320, "spoilPerDayBp": 300 },
    { "id": "oil",   "basePrice": 150 },
    { "id": "services", "basePrice": 330, "spoilPerDayBp": 10000 }
  ],
  "recipes": [
    { "id": "grow-grain", "inputs": { "oil": 1 }, "outputs": { "grain": 40 }, "minutes": 480 },
    { "id": "bake",       "inputs": { "grain": 30 }, "outputs": { "food": 30 }, "minutes": 480 },
    { "id": "drill",      "outputs": { "oil": 30 }, "minutes": 480, "buildDays": 540, "resource": { "capacity": 5000000 } },
    { "id": "serve",      "outputs": { "services": 12 }, "minutes": 480 }
  ],
  "needs": [ { "good": "food", "perHeadMilli": 1000 }, { "good": "oil", "perHeadMilli": 200 } ],   // per person per day
  "wants": [ { "good": "services", "weight": 1 } ],
  "nations": [ { "id": "valley", "name": "Valley", "bank": { "name": "Valley Bank", "cash": 5000000, "policyRateBp": 500 } } ],
  "towns": [
    { "id": "fairfield", "name": "Fairfield", "nation": "valley", "wage": 400, "incomeTaxBp": 1500, "salesTaxBp": 500, "treasury": 2000000,
      "canBuild": ["bake", "grow-grain", "serve"],
      "market": { "cash": 1000000, "owner": "middle", "stock": { "food": 1500, "oil": 2000 } },
      "households": [
        { "id": "working", "population": 1500, "workforce": 480, "cash": 60000000, "skillBp": 9500 },
        { "id": "middle",  "population": 500,  "workforce": 160, "cash": 50000000, "skillBp": 12000 }
      ],
      "firms": [
        { "id": "farm",     "recipe": "grow-grain", "count": 4,  "workers": 20, "cash": 1500000, "owner": "middle" },
        { "id": "bakery",   "recipe": "bake",       "count": 3,  "workers": 15, "cash": 1000000, "owner": "middle" },
        { "id": "oilfield", "recipe": "drill",      "count": 2,  "workers": 20, "cash": 2000000, "owner": "middle" },
        { "id": "cafe",     "recipe": "serve",      "count": 12, "workers": 30, "cash": 1000000, "owner": "middle" }
      ] }
  ]
}
```

A single town with no trade runs slack (high unemployment, falling prices); real worlds need several towns, routes and carriers. The samples are better starting points.

## Root

| Field | Type | Default | Meaning |
|---|---|---|---|
| `name` | string | "Unnamed world" | shown in reports |
| `seed` | integer | 1 | starting point of all chance in the world; the CLI's `--seed` overrides it |
| `description` | string | none | free text: what the world represents, where its data came from |
| `startYear` | integer | none | calendar year of day 1, for date labels |
| `currency` | object | | see below |
| `settings` | object | | global tuning, see below; every field optional |
| `goods` | array | **required** | tradeable goods |
| `recipes` | array | [] | how goods are made |
| `needs` | array | [] | essentials every resident consumes daily |
| `wants` | array | [] | discretionary goods, bought from the spending envelope |
| `nations` | array | [] | nations that group towns, see below |
| `nation` | object | none | v0.1 form: a single nation every town belongs to (still supported) |
| `towns` | array | **required** | towns with markets, households and firms |
| `routes` | array | [] | links between towns |
| `traders` | array | [] | carriers that move goods along routes |
| `events` | array | [] | scheduled shocks and policy changes |
| `goals` | array | [] | things to aim for, see [goals](#goals) |

## currency

| Field | Default | Meaning |
|---|---|---|
| `name` | "credit" | singular name |
| `symbol` | "cr" | used when formatting |
| `minorPerMajor` | 100 | minor units per major unit |

## settings

Everything here is optional. Settings hold physical facts, institutions (notice periods, loan terms) and the spread of human traits; none says when a firm opens, grows or closes. `econoline validate` names any field this version does not use.

**Optional modules.** Leave the block out and the module is off; an empty block (`"housing": {}`) switches it on with real-world defaults; any field inside changes one default.

| Block | Adds |
|---|---|
| [`housing`](#settingshousing) | homes, rents, mortgages, building, evictions |
| [`currencies`](#settingscurrencies) | a currency for each nation, exchange rates |
| [`knowledge`](#settingsknowledge) | school staffing, college, research, know-how that spreads |
| [`partners`](#settingspartners) | businesses owned by several families |
| [`politics`](#settingspolitics) | approval, elections, strikes, governments that react |
| [`war`](#settingswar) | armies and war finance; on by default, does nothing until a nation has an army |

**Time and modules**

| Field | Default | Meaning |
|---|---|---|
| `workMinutesPerDay` | 480 | minutes one person works a day |
| `peoplePerAgent` | 1 | real people each agent stands for (for reports and calibration; the simulation is unaffected) |
| `populationDynamics` | true | births, ageing, deaths and couples |
| `firmDynamics` | true | businesses open and close |
| `migration` | true | families move between towns |
| `randomEvents` | on | droughts, fires, epidemics, discoveries and floods, see below |
| `subsistence` | none | what an adult with no job grows or forages for the family table: `{ "good": "food", "perIdleAdultMilli": 600 }` (thousandths of a unit a day; leave out for none) |

**Markets**

| Field | Default | Meaning |
|---|---|---|
| `priceStepBp` | 150 | most a seller moves a price in one day (scaled by a random draw), as a share of the price |
| `knownSellers` | 4 | sellers each buyer knows per good; buyers buy from the cheapest known seller with stock |
| `sellerPreferenceBp` | 2500 | how much dearer a seller can seem to a family for being out of its way or not to its taste (basis points; each family and seller draws its own between 0 and this). 0 = every family buys from the cheapest seller it knows |
| `merchantMarginBp` | 1500 | margin a shop or trader wants over its purchase cost before it restocks |
| `shopSalesPerWorker` | 80000 | daily sales value one shop worker can handle |

**Transport**

| Field | Default | Meaning |
|---|---|---|
| `haulMinutesPer100UnitKm` | 2 | hauling labour per 100 units per km |
| `transportFuel` | null | the good that trucks, trains and boats burn (none if empty). Carriers buy it before each trip; without it they cannot move |
| `transportFuelPer100UnitKmMilli` | 20 | thousandths of a unit of transport fuel burnt per 100 units of cargo per km (an empty vehicle burns as for a quarter load) |
| `carrierCapacity` | 3000 | cargo of a newly started carrier, in units; 0 stops carriers being started or wound up |
| `carrierSpeedKmPerDay` | 40 | road speed of a newly started carrier |
| `shipCapacity` | 0 | capacity of a new ship when a family starts a shipping line in a port (0: no new shipping lines) |
| `shipSpeedKmPerDay` | 450 | speed of a newly started ship |
| `shipFuelUseBp` | 1500 | fuel a ship burns per unit-km, in basis points of a lorry's |

**Work and pay**

| Field | Default | Meaning |
|---|---|---|
| `wageStepBp` | 150 | most a firm moves its wage offer in one week (scaled by a random draw) |
| `wageIndexationBp` | 5000 | share of local inflation a firm that can afford it adds to its pay each year (cost-of-living clauses and wage expectations); halved when local unemployment is above 10% |
| `layoffShareBp` | 1200 | share of surplus staff a healthy firm lets go per week. Hiring and firing costs make real firms adjust slowly (labour hoarding); a firm short of cash cuts at 50% a week |
| `switchCostBp` | 1000 | a worker changes job only for an offer this much above their current pay |
| `applicationsPerDay` | 3 | employers an unemployed person can apply to per day |
| `skillGrowthPerYearBp` | 300 | skill gained in a year at work |
| `skillDecayPerYearBp` | 500 | skill lost in a year out of work |
| `selfEmploymentPerMonthBp` | 200 | monthly chance that a long-unemployed adult starts working on their own account (scaled by the family's entrepreneurship). US data: about 2% a month. 0 turns it off |

**Families**

| Field | Default | Meaning |
|---|---|---|
| `familySizeMilli` | 2600 | average family size used when generating families from strata (thousandths) |
| `spendSurplusBp` | 8500 | share of income above the cost of needs that a family spends (the rest is saved) |
| `wealthAdjustPerMonthBp` | 1500 | share of wealth above (or below) its target a family spends down (or saves up) per month |
| `cashBufferDays` | 20 | days of spending a family keeps as cash; the rest goes to the bank |
| `movingCostPerKm` | 40 | cost of moving a family, per km |

**Firms, equipment and technology**

| Field | Default | Meaning |
|---|---|---|
| `firmReserveDays` | 30 | days of costs a firm keeps before it pays its owners |
| `dividendDays` | 30 | days between payouts to owners |
| `startupMonths` | 4 | months of costs a founder sets aside as working capital |
| `startupMaxWorkers` | 30 | most workers a new firm hires at once; it grows after that by hiring. Real start-ups average about six employees |
| `commodityStorageDays` | 15 | days of full output a mine or well (a resource recipe whose good keeps) can store before it cuts production |
| `capitalGood` | null | good used as equipment (tools, say); leave out to switch equipment off |
| `capitalPerWorker` | 1 | units of equipment for a fully equipped worker |
| `capitalBoostBp` | 5000 | extra output with full equipment |
| `depreciationPerYearBp` | 1500 | equipment worn out in a year |
| `startingEquipmentBp` | 7000 | share of full equipment firms start with |
| `productivityGrowthPerYearBp` | 0 | steady growth of all output, on top of anything `knowledge` adds |

**Banks and public money**

| Field | Default | Meaning |
|---|---|---|
| `loanSpreadBp` | 300 | loan rate above the policy rate |
| `loanTermDays` | 720 | loans are repaid in equal parts over this many days |
| `loanGraceDays` | 45 | days in arrears before the bank calls a loan in |
| `bankReserveRatioBp` | 1000 | share of deposits a bank keeps in cash |
| `lossGivenDefaultBp` | 6000 | share of a defaulted loan the bank expects to lose |
| `riskPremiumBp` | 3000 | extra yearly interest per unit of estimated default probability |
| `publicBorrowing` | true | when a town in a slump (see BorrowAboveUnemploymentBp) falls below about four months of spending, it borrows the shortfall from the bank's spare reserves (and repays in good times), as real governments do in a slump. Off: spending must be cut instead |
| `borrowAboveUnemploymentBp` | 800 | a town borrows only while its unemployment is above this: deficits in slumps, not in booms |
| `automaticRate` | false | central bank sets the policy rate from inflation and unemployment |
| `inflationTargetBp` | 200 | inflation the automatic rate aims for |
| `neutralRateBp` | 400 | policy rate when inflation is on target |
| `moneyGrowthPerYearBp` | 0 | with AutomaticRate on it also leans against inflation: more when prices rise slower than the target, less (down to none) when faster |

**Population**

| Field | Default | Meaning |
|---|---|---|
| `lifeExpectancyYears` | 72 | average length of a life |
| `infantMortalityBp` | 200 | share of newborns who die in their first year |
| `fertilityX100` | 250 | children per woman over a lifetime when needs are met (x100: 250 = 2.5) |
| `adultAge` | 18 | age at which people may work and vote |
| `retirementAge` | 65 | age at which people stop work |
| `schoolStartAge` | 6 | age at which school starts |
| `schoolEndAge` | 16 | age at which school ends |
| `educationSkillPerYearBp` | 300 | skill gained in a year at school |
| `pairingPerYearBp` | 1500 | single adults under 60 who move in with a partner in a year |
| `separationPerYearBp` | 300 | couples who part in a year, married or not (0: never) |
| `leaveHomePerYearBp` | 2500 | grown children who leave home in a year |
| `famineMortalityPerYearBp` | 10000 | extra yearly deaths when nothing people need can be had (scales with what is missing) |

**Weather**

| Field | Default | Meaning |
|---|---|---|
| `weatherPersistenceBp` | 9950 | share of today's good or bad weather still there tomorrow (9950: a spell fades over some seven months) |
| `weatherVolatilityBp` | 1000 | most the weather changes in a day. With the defaults a crop with yieldVarianceBp 2500 varies by about a tenth from year to year, as real national cereal yields do |

### settings.randomEvents

Yearly chances in bp. Events are drawn from the world's seed, so a run can be repeated.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | random events on or off |
| `droughtPerYearBp` | 1200 | a drought cuts harvests |
| `firePerYearBp` | 2500 | a fire destroys a firm's stock and equipment |
| `epidemicPerYearBp` | 400 | an epidemic |
| `discoveryPerYearBp` | 300 | a new deposit for a mine or well, or a better way to make something |
| `floodPerYearBp` | 600 | a flood closes a road and damages fields |

### settings.traits

Every family and firm draws its own value: `{ "mean": 400, "spreadBp": 8000 }` spreads values up to 80% either side of 400, most of them near the middle.

| Trait | Mean | Meaning |
|---|---|---|
| `patienceMonths` | 2 | months of spending a family likes to have saved |
| `riskAversionBp` | 6000 | how much of its wealth it keeps out of ventures, and how much more than bank interest it wants from one |
| `priceSearchBp` | 400 | daily chance of looking round for a cheaper seller |
| `mobilityBp` | 10000 | readiness to move to another town (10000 = normal) |
| `adaptationBp` | 800 | how fast expectations follow what happens, a day |
| `entrepreneurshipBp` | 60 | monthly chance of looking for a business to start |
| `reservationDecayBp` | 300 | how far a jobless person lowers the pay they ask, a week |
| `jobSearchBp` | 500 | weekly chance that someone in work looks for a better job |
| `inventoryDays` | 6 | days of sales a firm likes to have in stock |
| `markupFloorBp` | 500 | least a firm likes to add to its unit cost |
| `markupCeilingBp` | 8000 | most a firm adds to its normal unit cost, however short supply is |

### settings.war

The war module (see [war-design.md](war-design.md)). It does nothing until a nation has an `army` or a war event runs.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | false switches the module off; war events are then rejected |
| `warDraftBp` | 1000 | share of the workforce a nation calls up when another declares war on it |
| `rations` | needs | `[{ "good", "perSoldierMilli" }]`: what a soldier eats a day, in thousandths. Default: the world's needs at `rationBp` |
| `rationBp` | 15000 | a soldier's ration against a civilian's (soldiers eat more) |
| `equipmentGood` | `capitalGood` | the good armies buy as arms and munitions; leave both out for armies without equipment |
| `equipmentPerSoldierMilli` | 500 | equipment per soldier, in thousandths |
| `munitionsPerBattleDayMilli` | 20 | equipment used per soldier per day of battle |
| `payBp` | 5000 | a soldier's pay against the local wage, paid to his family |
| `supplyDays` / `fieldSupplyDays` | 30 / 10 | days of supplies held in the depot and with the field army |
| `mobilisePerWeekBp` / `demobilisePerWeekBp` | 1250 / 500 | share of the gap to the target drafted, or sent home, per week |
| `draftMaxAge` | 45 | oldest age called up (the youngest is the adult age) |
| `draftWomen` | false | women are called up too |
| `marchKmPerDay` | 20 | marching speed |
| `defenceBonusBp` | 20000 | strength of a defender in its own town |
| `casualtyPerDayBp` | 150 | daily casualties at even strength, scaled by the enemy's strength over one's own |
| `killedShareBp` | 2500 | share of casualties killed; the rest are wounded and sent home |
| `retreatMoraleBp` | 3000 | morale below which an army retreats |
| `desertionPerDayBp` | 100 | daily desertion in a hungry, unpaid or broken army |
| `garrisonBp` | 150 | share of a town's people who defend it against a siege |
| `siegeDays` | 45 | days a town without an army holds out |
| `damagePerDayBp` | 100 | share of a besieged town's stock and equipment destroyed per day |
| `firmLossPerDayBp` | 60 | chance per day that a firm in a besieged town is destroyed |
| `civilianDeathPpmPerDay` | 150 | civilian deaths per million people per day of siege or battle |
| `fleePerDayBp` | 250 | share of families who flee a threatened or besieged town per day |
| `lootBp` | 3000 | share of a market's stock a raid carries off |
| `tributeBp` | 4000 | share of an occupied town's taxes paid to the occupier |
| `defaultAfterMonths` | 6 | months of unpaid debt interest before a nation defaults |
| `defaultHaircutBp` | 5000 | share of debt and bonds written off in a default |
| `bondSavingsBp` | 1500 | share of savings above a few months' spending a family puts into war bonds each month of a bond drive |

Haulage labour per unit is scaled by the vehicle's size and speed against a 3000-unit, 40-km-a-day cart, so a large lorry or a ship is far cheaper per unit-km than a cart.

**Population model.** Every review period each stratum has births and deaths (fractions carry over, so small towns still change). *Prospects* are income against the cost of the stratum's needs, minus a penalty for unmet needs. People move along open routes to the same stratum id in the neighbouring town when its prospects are clearly better; crossing into another nation needs both nations' borders open. They take their share of the stratum's cash with them (a ledger transfer, so money is conserved). Within a town, people rise to the next stratum (listed poorest first) when they are nearly as rich as it, and fall when the stratum above becomes poorer than theirs.

### settings.housing

Homes, rents, mortgages and household debt. Leave the block out and the world has no housing market; `"housing": {}` switches it on with the defaults below. The opening stock is built from the families in the file: who owns, who rents from whom, who still has a mortgage, and which homes the town lets.

Families pay rent or a mortgage each month, look for another home when theirs no longer suits their means, save for a deposit, buy, sell and inherit. Landlords set rents from how long homes around theirs stand empty; builders start homes when one sells for more than it costs. Unpaid rent ends in eviction and unpaid mortgages in repossession. Everything is paid to someone: rent to a landlord or the town, interest to a bank, repairs to builders.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | false switches the module off |
| `good` | building | the good that repairs and new homes are made of. If the world has none with this id, a labour-only building trade is added |
| `buildersBp` | 450 | share of each town's workers that start in the building trade, when it is added |
| `rentShareBp` | 2500 | opening rent of an average home, as a share of the average family's income |
| `rentYieldBp` | 600 | opening yearly rent as a share of a home's price |
| `ownersBp` | 6500 | opening share of families who own the home they live in (richer and older families more often) |
| `mortgagedBp` | 5000 | opening share of those owners who still have a mortgage |
| `socialBp` | 1000 | homes owned and let by the town, as a share of families; they go to the poorest tenants |
| `socialRentBp` | 2500 | rent of a town-owned home: at most this share of the tenant's income |
| `vacancyBp` | 500 | opening share of homes that stand empty, and the share at which landlords neither raise nor cut what they ask |
| `workPerHome` | 0 | units of building work in an average home (0: enough to make building cost about 65% of the opening price) |
| `buildDays` | 180 | days it takes to build a home |
| `repairsPerYearBp` | 150 | repairs a home needs each year, as a share of the work in it |
| `builderMarginBp` | 1000 | profit builders of homes want over the cost of the work |
| `viewings` | 8 | homes a family views before it chooses |
| `askStepPerWeekBp` | 20 | most that what is asked for an empty home moves in a week |
| `saleStepPerMonthBp` | 100 | most that a seller's asking price moves in a month |
| `monthsOnSale` | 6 | months of sales usually on the market: with more than this unsold, asking prices come down |
| `sittingTenantBp` | 5000 | how far a sitting tenant's rent moves toward the going rent at each yearly review |
| `rentSupportBp` | 8000 | share of the rent a poor family cannot carry that a town with family support pays (up to the going rent of an ordinary home) |
| `evictionDays` | 90 | days of unpaid rent before a tenant is evicted |
| `repossessionDays` | 150 | days of missed payments before a bank takes the home |
| `mortgageSpreadBp` | 150 | mortgage interest over the central bank's rate |
| `mortgageMonths` | 300 | length of a new mortgage |
| `maxLoanToValueBp` | 8500 | most a bank lends against a home, as a share of its price; the rest is the buyer's deposit |
| `maxPaymentShareBp` | 3300 | most of a family's income a bank lets debt payments take |
| `personalSpreadBp` | 800 | interest on a personal loan, over the central bank's rate |
| `houseHuntPerMonthBp` | 1000 | share of renting families who look at homes to buy in a month |
| `investPerMonthBp` | 500 | share of well-off owners who consider buying a home to let in a month |
| `owningWorthBp` | 2500 | how much more than the rent of the same home families will pay to own it |
| `trendBeliefBp` | 2500 | how much of last year's price change buyers expect to go on (people extrapolate; this is what makes booms and slumps) |
| `homeSavingBp` | 2000 | share of what it could spend on comforts that a family saving for a home puts aside |
| `homelessMortalityX100` | 300 | how many times likelier a person without a home is to die than others their age |

### settings.currencies

Each nation has its own money. Leave the block out and the world shares one; `"currencies": {}` switches it on. It needs at least one nation; nations that give the same `currency` id share theirs.

Every currency starts at the same worth. Carriers and people who move change their money when they cross a border, and each order moves the rate: a country that buys more abroad than it sells sees its money fall, which makes its goods cheaper abroad until trade turns. Banks put part of their assets into money that looks cheap against prices there or pays better interest after inflation, which steadies rates and lets an interest rate move them. A nation with `pegTo` holds its rate fixed: its central bank buys its own money back with foreign reserves when it weakens and sells it when it strengthens. When the reserves are gone, so is the fixed rate. Money is conserved separately in every currency.

A family with a mortgage does not emigrate (refugees leave the home to the bank). A town that changes hands keeps its money. Totals for the world are given in the first currency at the day's rates. Debts, taxes and prices are always in the local money.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | false switches the module off |
| `marketDepthBp` | 2000 | size of the exchange market: what it holds of each currency, as a share of an average nation's money. A smaller market swings more |
| `bankAbroadBp` | 2000 | most of a bank's assets it will hold in foreign money when that looks cheap or pays better interest |
| `returnPerYearBp` | 2000 | how fast banks expect a currency to return to where prices at home and abroad match, a year |
| `swingReturnBp` | 20000 | how fast they expect a short swing away from the last months' rate to pass, a year (20000: within half a year) |
| `reservesBp` | 10000 | foreign money a central bank with a fixed rate starts with, as a share of what the exchange market holds (10000 with the default market: a fifth of the nation's money, the usual yardstick for safe reserves) |
| `pegBandBp` | 100 | how far a fixed rate may stray before the central bank steps in |
| `newsMovePct` | 10 | change in a currency's value over a year, in percent, that makes the news |

### settings.knowledge

Education and technology. Leave the block out and everybody leaves school for work at the same age and every firm works equally well; `"knowledge": {}` switches it on.

**Education.** Teachers are part of the public staff, so a town that cuts its services has fuller classes, and its children learn less. At `adultAge` young people weigh `collegeYears` of study against work: the fees and the pay they give up, against better pay for the rest of their working lives, at what their savings could earn and their own dislike of risk. The family must be able to carry it, and those who cannot keep up the fees leave without a degree. People out of work for three months can take courses.

**Technology.** Every producer has its own know-how (10000 at the start, with some spread), which multiplies what its people make. Profitable firms put some of their working time into research, which now and then finds a better way; graduates make that likelier. Others copy what they see working better in town, and half as fast from towns a road or sea lane leads to. A new business starts with the usual practice in town, or with what its founders learnt working in that trade. `productivityGrowthPerYearBp` still adds growth from outside; leave it at 0 to let know-how do the work.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | false switches the module off |
| `teacherShareBp` | 2500 | share of the public staff who teach (about a quarter in most rich countries) |
| `pupilsPerTeacher` | 15 | children one teacher can teach well; with more, they learn less |
| `collegeYears` | 4 | years of study after coming of age (0: nobody studies on) |
| `collegeSkillPerYearBp` | 900 | pay and output gained by each year of it (studies of many countries find 8-10%) |
| `collegeFeeBp` | 1500 | yearly fee as a share of a year's average pay. Events can change it |
| `openingGraduatesBp` | 3000 | adults with a degree at the start |
| `retrainPerMonthBp` | 1000 | people out of work for three months who take a month's course, of those who can afford it |
| `openingSpreadBp` | 1000 | how much firms differ at the start in how well they work |
| `researchBp` | 200 | share of its work a business with a 10% profit margin puts into research (more with more profit, up to three times this) |
| `researchMinWorkers` | 5 | smallest staff with which a business does research |
| `ideasPerYearBp` | 2000 | chance in a year that such research finds a better way of working |
| `ideaGainBp` | 350 | what an idea adds to output on average |
| `breakthroughBp` | 300 | ideas that turn out to be five times as good, and make the news |
| `diffusionPerYearBp` | 1500 | how much of the gap to the best business in town a firm closes in a year by copying (half that for the towns it trades with) |

### settings.partners

Families own businesses together. Leave the block out and every business belongs to one family or to its town; `"partners": {}` switches it on.

A founder who cannot put up enough alone asks relatives and other families in town. They join when the business should earn clearly more than one of their own would have to, put in a limited part of their savings, and get a share in proportion. The founder runs it and needs at least `leadStakeBp` of the money. Groups also buy businesses that would otherwise close, and lorries and ships. Profits, and what is left when a business closes, are paid by share; a share passes to the heir, and when the family in charge dies out the largest partner takes over. From the start the larger businesses and the banks belong to several families.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | false switches the module off |
| `maxPartners` | 5 | most families that own one business together |
| `asked` | 20 | families a founder asks, relatives first |
| `partnerPremiumBp` | 300 | extra yearly return a partner wants over what a business of its own would have to earn, since somebody else runs it |
| `mostOfSavingsBp` | 2500 | most of its savings a family puts into somebody else's business (less for the cautious) |
| `smallestStakeBp` | 500 | smallest part of the money needed that a partner brings |
| `leadStakeBp` | 2000 | least the family in charge must put up itself before others trust it with their money |
| `openingSharedFrom` | 20 | businesses with at least this many workers belong to several families from the start |

### settings.politics

Public opinion, elections, strikes and governments that react. Leave the block out and policy changes only when an event says so; `"politics": {}` switches it on. It needs at least one nation.

Every family judges the government by its own life: whether its members have work, how its real income compares with what it was used to (a loss counts about twice as much as a gain), prices, hunger, housing, taxes and war. Adults vote for the party that cares most about what worries them, with some habit and some chance. Each month the government may change one policy, aimed at what worries most voters and shaped by what its party stands for. It drops a measure that did not help, borrows in lean times, and tightens when the debt grows too large. Every decision appears in the news with its reason. A town that has lost patience may strike, and a government that stays unpopular falls early.

| Field | Default | Meaning |
|---|---|---|
| `enabled` | true | false switches the module off |
| `parties` | null | the parties, the same in every nation (null: a workers', a centre and an enterprise party) |
| `reacts` | true | governments change policy by themselves; false leaves only approval, elections and strikes |
| `termDays` | 1440 | days between elections |
| `firstElectionDay` | 720 | day of the first election |
| `votingAge` | 18 | youngest age at which people vote |
| `turnoutBp` | 7000 | share of adults who vote |
| `openingApprovalBp` | 5000 | approval of the government at the start, and what a new government is given the benefit of |
| `contentApprovalBp` | 6500 | approval of a family with nothing to complain about |
| `memoryBp` | 1500 | how far a family's opinion moves in a month toward what its life now suggests |
| `fallApprovalBp` | 2500 | approval below which a government is in danger of falling |
| `fallMonths` | 6 | months of such low approval before an early election (0: never) |
| `strikeApprovalBp` | 3000 | approval in a town below which its workers may strike (0: never) |
| `strikeChanceBp` | 1500 | chance of a strike in a month of such low approval |
| `policyDays` | 180 | days before a government changes the same policy again |

Each party in `parties`:

| Field | Default | Meaning |
|---|---|---|
| `id` | null | short id |
| `name` | null | name in the news (default: the id) |
| `jobs` | 5 | unemployment |
| `prices` | 5 | the cost of living |
| `food` | 5 | families going without; support for the poor |
| `housing` | 5 | rents and homelessness (6 or more: in favour of rent caps) |
| `taxes` | 5 | low taxes |
| `peace` | 5 | ending wars |
| `protection` | 3 | keeping foreign goods out (6 or more: raises tariffs to save jobs; 3 or more: answers others' tariffs) |

## goods[]

| Field | Meaning |
|---|---|
| `id` | unique id, used everywhere else |
| `name` | display name (defaults to id) |
| `basePrice` | opening price per unit; must be positive. After that, sellers set their own prices |
| `spoilPerDayBp` | share of every stock of this good (firms, shops, pantries, cargo) that rots per day; 0 = keeps |

## recipes[]

| Field | Meaning |
|---|---|
| `id` | unique id |
| `inputs` | `{ "good": units }` consumed per batch (may be empty) |
| `outputs` | `{ "good": units }` produced per batch; the first is the firm's main good |
| `minutes` | worker-minutes per batch |
| `seasonalityBp` | output swing over a 360-day year (0 = none). At `peakDay` output is ×(1 + swing), half a year later ×(1 − swing) |
| `peakDay` | day of year of peak output |
| `yieldVarianceBp` | how far the weather moves output, at its best and worst (farms and fishing high, workshops 0) |
| `resource` | optional `{ "capacity", "regrowPerDayBp" }`: a deposit in each town that has this recipe, in units; it runs out unless it regrows |
| `buildDays` | days a newly founded firm of this recipe spends being built (wells, mines, plants) before it produces. It hires its crew and pays them meanwhile, and owners count the wait in the start-up cost. Opening firms are already built |

## needs[] and wants[]

| Field | Meaning |
|---|---|
| `needs[].good` | an essential good |
| `needs[].perHeadMilli` | thousandths of a unit per resident per day (1000 = 1 unit) |
| `wants[].good` | a discretionary good |
| `needs[].substitutes` | optional `[{ "good", "unitsMilli" }]`: other goods that can fill the need, with thousandths of a unit per unit of need. Families switch when a substitute is at least 10% cheaper per unit of need, or when the need good runs out |
| `wants[].weight` | relative share of what is spent beyond needs |
| `wants[].luxuryBp` | Engel tilt: positive = richer families spend more of it on this, negative = a staple of the poor |

Needs and wants are **layered**: a stratum uses its own `needs`/`wants` if given, else its town's, else its nation's, else the world's. A list replaces the one above it (it is not merged), so repeat the goods you want to keep.

## nations[]

| Field | Meaning |
|---|---|
| `id` | identity, referenced by `towns[].nation` and by `tariff`/`borders` events |
| `name` | display name |
| `treasury` | opening cash |
| `taxShareBp` | share of every town tax receipt sent to the nation |
| `reserve` | cash kept; the rest is granted to towns per head |
| `tariffBp` | duty on goods a trader bought in another nation and sells here, paid to this nation's treasury (0..50000) |
| `openBorders` | true: people may migrate in and out (both sides must be open) |
| `needs`, `wants` | defaults for every town in this nation |
| `bank` | optional `{ "name", "cash", "policyRateBp", "owner" }`: the nation's bank. It takes household deposits, lends to firms at the policy rate plus `loanSpreadBp`, pays savers interest and its profit to `owner` (`"town:stratum"`, default the nation treasury) |
| `army` | optional `{ "name", "home", "soldiersBp", "cash" }`: a standing army raised on day 0 from `soldiersBp` of the workforce (default 100 = 1%), based at the town `home`, with `cash` taken from the treasury. A nation pays for war with war loans until a `warFinance` event says otherwise |
| `currency`, `currencyName` | with `settings.currencies`: the id of its money (default: its own; the same id in two nations makes a shared currency) and what it is called |
| `pegTo` | with `settings.currencies`: the currency id its money is held fixed to for as long as its reserves last (default: it floats) |
| `party` | optional: id of the party in office at the start (`settings.politics.parties`); default, the one people would elect |

A town with no `nation` belongs to no nation (no national tax share, grants or tariffs). The v0.1 single `nation` object still works: its id is `"nation"` and every town without a `nation` field joins it.

You rarely need to write a town by hand: the Studio's **Nations & towns** dropdown (and `WorldGenerator` in C#) adds a town or a nation from a population alone, as a scaled copy of the closest town in size, with its roads, carriers and bank, and removes one together with every route, carrier and event that refers to it.

## towns[]

| Field | Meaning |
|---|---|
| `id`, `name` | identity |
| `nation` | id of the nation this town belongs to |
| `wage` | opening wage per worked hour |
| `minWage` | wage floor, per hour (0: none) |
| `incomeTaxBp` | withheld from every wage |
| `salesTaxBp` | added to every retail sale |
| `treasury` | opening treasury cash |
| `publicMinutesPerHead` | public-service minutes the town hires per resident per day |
| `unemploymentBenefit`, `pension` | paid per person per day |
| `familySupport` | tops up a family that has run out of money to this much a head per day |
| `schoolFee` | cost of a child's school per day |
| `indexBenefits` | benefit, pension and support rise with local prices (default true) |
| `x`, `y` | where the town is on the live map (any units; without them the map is laid out from the road distances) |
| `needs`, `wants` | override the nation's or world's lists for this town |
| `market` | the town's opening shop, see below |
| `households` | at least one stratum, see below |
| `firms` | producers, see below |
| `canBuild` | extra recipe ids entrepreneurs may open firms for here (recipes of existing firms are always allowed) |

### towns[].market

| Field | Meaning |
|---|---|
| `cash` | opening cash |
| `owner` | `"town"` or a household id in this town; receives the profit |
| `stock` | `{ "good": units }` opening stock |
| `prices` | `{ "good": price }` opening going prices (default: the base price). Set them to start a world with the price gaps trade has already settled into, such as dearer oil far from the wells |

### towns[].households[] (strata)

| Field | Meaning |
|---|---|
| `id`, `name` | identity (`id` unique in the town; `"town"` is reserved) |
| `population` | residents |
| `workforce` | residents who can work (≤ population) |
| `cash` | opening savings, shared out between the families |
| `cashSpreadBp` | how unequally (default 5000) |
| `skillBp`, `skillSpreadBp` | average skill (10000 = normal) and how far people differ (default 3000) |
| `tasteBp` | appetite for spending beyond needs (10000 = normal) |
| `needs`, `wants` | override the lists for this stratum only (e.g. status goods for the rich) |

A stratum is a template: the engine makes individual people and families from it, and from day 1 each lives its own life. List strata **poorest first**.

### towns[].firms[]

| Field | Meaning |
|---|---|
| `id`, `name` | identity (`id` unique across the world) |
| `recipe` | recipe id |
| `workers` | opening staff |
| `count` | how many separate firms to make from this entry (default 1); each gets its own `workers` and `cash` |
| `cash` | opening cash |
| `owner` | `"town"` or a household id in this town |

## routes[]

| Field | Meaning |
|---|---|
| `from`, `to` | town ids (routes work both ways) |
| `distanceKm` | sets travel time and hauling cost |
| `sea` | true for a sea lane: only ships use it, and ships use nothing else |

## traders[]

| Field | Meaning |
|---|---|
| `id`, `name` | identity |
| `home` | starting town |
| `cash` | opening cash |
| `count` | how many carriers to make from this entry (default 1) |
| `capacity` | max units per trip |
| `speedKmPerDay` | travel speed |
| `sea` | true for a ship (needs a sea lane from its home port) |
| `fuelUseBp` | transport fuel burnt against the standard rate (10000 = standard) |
| `owner` | `"townId:householdId"` or `"townId:town"` |

## events[]

Applied at the start of `day`. Also usable in a separate scenario file (`{ "name", "description", "events": [...] }`) passed with `--scenario` (`--scenario-start DAY` shifts all its events so the first lands on DAY) or added from the Studio's Scenarios menu.

| `type` | Fields | Effect |
|---|---|---|
| `yield` | `recipe`, `bp`, `days`, optional `town` | multiply that recipe's output by `bp`/10000 for `days` (all towns if no `town`) |
| `tax` | `town`, `incomeTaxBp` and/or `salesTaxBp` | change tax rates from now on |
| `stimulus` | `amount`, optional `town` | issue `amount` of new money per resident (logged; total money rises) |
| `closeRoute` | `from`, `to`, `days` | traders cannot use the route |
| `minWage` | `amount`, optional `town`/`nation` | new wage floor; lower offers are raised to it |
| `wage` | `amount`, optional `town`/`nation` | same as `minWage` |
| `benefit`, `pension` | `amount`, optional `town`/`nation` | unemployment benefit or pension, per person per day |
| `priceCap`, `priceFloor` | `good`, `amount`, optional `town`/`nation` | most or least the good may cost; `0` lifts it |
| `ration` | `good`, `amount`, optional `town`/`nation` | most each person may buy a day, in thousandths of a unit; `0` lifts it |
| `embargo` | `from`, `to`, `days` | stops all trade between two nations |
| `discovery` | `recipe`, `amount`, optional `town`/`nation` | adds units to a deposit |
| `randomEvents` | `amount` | `0` switches random world events off, `1` on |
| `publicService` | `town`, `amount` | public-service minutes per resident per day |
| `population` | `town`, `bp` | multiply every stratum's population by `bp`/10000 (plague, famine, baby boom); wallets stay with the survivors |
| `tariff` | `nation`, `bp` | set the nation's tariff |
| `borders` | `nation`, `amount` | `0` closes the nation's borders to migrants and foreign traders, `1` opens them |
| `interestRate` | `nation`, `bp` | set the nation's bank policy rate (bp per year) |
| `productivity` | `bp`, optional `recipe`, optional `town` | permanent output multiplier `bp`/10000: for one recipe, or for all production |
| `exportPrice` | `nation`, `good`, `amount` | merchants shipping `good` out of `nation` pay at least `amount` a unit; the state keeps the difference over the seller's price (logged as `export levy`). `0` lifts it |
| `familySupport` | `amount`, optional `town`/`nation` | support for poor families, per person per day |
| `collegeFee` | `town`/`nation`, `bp` | a year at college costs `bp` of a year's average pay (0: free). Needs `settings.knowledge` |
| `researchSupport` | `town`/`nation`, `bp` (up to 8000) | town treasuries pay this share of what firms' research costs, and firms do more of it (needs `settings.knowledge`) |
| `exchangeRate` | `nation`, `goal` (`peg` or `float`), for a peg `to` (a nation) and `bp` | holds the nation's money fixed to another's at `bp` of today's rate (10000: today's; 8000: a devaluation of a fifth), or lets it float (needs `settings.currencies`) |
| `election` | optional `nation` | holds an election now (needs `settings.politics`) |
| `govern` | `nation`, `amount` | `0`: policy changes only by events and your orders; `1`: the government decides for itself again (needs `settings.politics`) |
| `rentCap` | `amount`, optional `town`/`nation` | most a sitting tenant's rent may rise in a year, in bp; `-1` lifts it. New lettings are free, as under most real caps (needs `settings.housing`) |
| `propertyTax` | `bp`, optional `town`/`nation` | yearly tax on the value of homes, paid by owners to the town (needs `settings.housing`) |
| `buildHomes` | `amount`, optional `town`/`nation` | each town orders `amount` homes, paid from its treasury as they are built, and lets them (needs `settings.housing`) |
| `mobilize` | `nation`, `bp` | call up `bp` of the workforce (0..5000); raises an army if the nation has none |
| `demobilize` | `nation` | send soldiers home down to the peacetime army |
| `war` | `from`, `to`, optional `town`, optional `goal` | `from` declares war on `to` and marches on `town` (default: the nearest). `goal` is `raid`, `siege` (occupy, the default) or `conquer` (annex). The defender calls up `warDraftBp`; the border closes |
| `offensive` | `nation`, `town`, optional `goal` | the nation's army marches on another objective |
| `peace` | `from`, `to`, optional `town`, `amount`, `days` | ends the war; `town` passes to `to`; `from` pays `amount` in reparations over `days` (default 360) |
| `blockade` | `from`, `to`, `bp`, `days` | `from` blockades every route into `to`; carriers who run it lose `bp` of their cargo (10000 = nothing gets through) |
| `warFinance` | `nation`, `goal` | how the nation pays for war: `tax`, `bonds` or `print` |
| `warBonds` | `nation`, `amount`, `days` | a bond drive: families buy up to `amount` of war bonds from their savings over `days` |
| `default` | `nation`, `bp` | the nation writes off `bp` of its debts and bonds |

Every event may have a `label`, shown as a marker on the report's charts. Applied events also appear in the news feed.

## goals[]

Something to aim for, in a world or a scenario. The live Studio shows how each one is going.

| Field | Default | Meaning |
|---|---|---|
| `label` | made from the rest | what the player reads |
| `kind` | "keep" | `keep`: stay inside the limits until the last day. `reach`: get inside them before the last day and stay there for `days` days |
| `measure` | **required** | one of the measures below |
| `nation`, `town` | the world | where it is measured |
| `min`, `max` | none | the limits; give one or both |
| `from`, `until` | 1, 360 | first and last day that count |
| `days` | 30 | `reach`: days in a row inside the limits needed to win. `keep`: days in a row outside them that are forgiven |

**Measures:** `population`, `unemployment`, `inflation`, `cpi`, `wage`, `unmet`, `wealthPerHead`, `outputPerHead`, `firms`, `treasury`, `publicDebt`, `soldiers`; with housing `rent`, `homePrice`, `owners`, `homeless`, `emptyHomes`, `householdDebt`; with knowledge `knowHow`, `graduates`, `schools`; with partners `businessOwners`, `sharedJobs`; with currencies `exchangeRate`; with politics `approval`.

```json
"goals": [
  { "label": "Keep unemployment under 8%", "measure": "unemployment", "max": 8, "until": 720 },
  { "label": "Bring inflation back to 3%", "kind": "reach", "measure": "inflation", "max": 3, "until": 1080, "days": 60 }
]
```
