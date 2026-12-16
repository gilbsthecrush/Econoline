# World file format

A world is one JSON file. `//` and `/* */` comments and trailing commas are allowed. Property names are case-insensitive. Run `econoline validate world.json` to check a file: it reports every problem with its path (for example `towns[1].firms[2].recipe: unknown recipe 'smelt'`).

**Units.** Money is in *minor units* (`long`): with `minorPerMajor: 100`, `1250` means 12.50 credits. Rates ending in `Bp` are basis points: `10000` = 100%, `500` = 5%. Time is in days and worker-minutes.

## Root

| Field | Type | Default | Meaning |
|---|---|---|---|
| `name` | string | "Unnamed world" | shown in reports |
| `seed` | integer | 1 | RNG seed (yield noise). The CLI's `--seed` overrides it |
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

## currency

| Field | Default | Meaning |
|---|---|---|
| `name` | "credit" | singular name |
| `symbol` | "cr" | used when formatting |
| `minorPerMajor` | 100 | minor units per major unit |

## settings

| Field | Default | Meaning |
|---|---|---|
| `workMinutesPerDay` | 480 | minutes one worker can work per day |
| `retailMarkupBp` | 800 | retail price above mid |
| `bidDiscountBp` | 800 | bid price below mid |
| `handlingFeeBp` | 200 | wholesale price above mid |
| `targetCoverDays` | 4 | days of sales a till aims to hold |
| `targetStepBp` | 1000 | max daily change of a target stock |
| `salesTrendDays` | 7 | smoothing window of the sales trend |
| `priceElasticityBp` | 10000 | how strongly stock pressure moves price |
| `minPriceBp` / `maxPriceBp` | 3000 / 40000 | price floor and cap as a share of the reference price |
| `priceDriftBp` | 200 | weekly reference-price drift when a till stays short or glutted |
| `reviewDays` | 7 | length of the wage, price-drift and population cycle |
| `payoutDays` | 1 | days between dividends, rebates and national grants (1 = daily paydays) |
| `wageStepBp` | 200 | wage change per review |
| `targetUnemploymentBp` | 1000 | unemployment the wage authority aims for |
| `savingsDays` | 5 | households' buffer, in days of essential spending |
| `alphaBp` | 8500 | share of surplus income spent |
| `lambdaBp` | 1000 | share of wealth above the buffer spent per day |
| `servicesShareBp` | 3000 | share of the envelope spent on local services (labour) |
| `firmReserveDays` | 3 | days of costs a firm keeps before paying dividends |
| `firmMinMarginBp` | 0 | required margin before a firm produces |
| `tillReserveDays` | 2 | days of purchases a till keeps (at least half its opening cash) |
| `treasuryReserveDays` | 14 | days of public payroll a treasury keeps |
| `rebateShareBp` | 8000 | share of the treasury surplus rebated per review |
| `haulMinutesPer100UnitKm` | 20 | hauling labour per 100 units per km |
| `traderMinMarginBp` | 500 | minimum trade margin over cost |
| `populationDynamics` | true | births, deaths, migration and mobility on or off |
| `birthRatePerYearBp` | 250 | births per resident per year (2.5%), scaled down by unmet needs |
| `deathRatePerYearBp` | 200 | deaths per resident per year (2%) |
| `famineDeathPerYearBp` | 40000 | extra yearly deaths at 100% unmet needs (scales with the unmet share) |
| `migrationBp` | 150 | share of a stratum that moves per review when the prospect gap is large |
| `migrationGapBp` | 1500 | how much better (relative) a town's prospects must be before people move; doubled across a border |
| `mobilityBp` | 20 | share of a stratum that rises or falls per review |
| `mobilityThresholdBp` | 4000 | a stratum rises when its cash per head reaches this share of the stratum above |

**Firms, capital and credit (v0.3).**

| Field | Default | Meaning |
|---|---|---|
| `firmDynamics` | true | entrepreneurs open firms, firms grow, shrink and close |
| `entryMarginBp` | 2500 | profit margin a recipe needs before a new firm opens (raised by dear credit) |
| `entryCoverBp` | 8000 | the good must be short: till stock below this share of its target |
| `newFirmWorkers` | 10 | size of a new firm |
| `founderEquityBp` | 5000 | share of the start-up cost the founding stratum pays; a bank loan covers the rest |
| `maxFirmsPerRecipe` | 4 | per town |
| `expandUtilisationBp` / `shrinkUtilisationBp` | 9000 / 3000 | busy share (batches vs capacity over a review) at which a firm grows or shrinks |
| `expandStepBp` | 2000 | growth per review (shrinking is half this) |
| `exitLossDays` | 84 | days of losses (or near-idleness) before a private firm closes; town-owned firms never close voluntarily |
| `capitalGood` | null | good used as equipment; leave out to switch capital off |
| `capitalPerWorker` | 1 | equipment units a firm needs per worker for the full boost |
| `capitalBoostBp` | 5000 | extra output with full equipment (+50%), scaled by how much it holds |
| `depreciationPerYearBp` | 2000 | equipment wear per year |
| `startingEquipmentBp` | 6000 | share of full equipment firms start with |
| `productivityGrowthPerYearBp` | 0 | steady technology growth for all output |
| `depositShareBp` | 3000 | share of spare cash households deposit per payday (scaled by the rate) |
| `loanSpreadBp` | 300 | loan rate above the policy rate |
| `loanTermDays` | 360 | loans repay in equal parts over this many days |
| `loanGraceDays` | 30 | days in arrears before the bank forces bankruptcy |
| `bankReserveRatioBp` | 2000 | share of deposits a bank keeps in cash |
| `loanCoverBp` | 15000 | daily profit must cover loan payments this many times (more when rates are high) |

**Transport, construction, commodities and pay (v0.4 RLife).**

| Field | Default | Meaning |
|---|---|---|
| `transportFuel` | null | good that lorries and ships burn by the km (oil, diesel). Leave out and transport needs no fuel. Carriers fill up before loading, keep a reserve for the way home, and stay put when none is for sale |
| `transportFuelPer100UnitKmMilli` | 20 | thousandths of a fuel unit burnt per 100 units of cargo per km (an empty vehicle burns a quarter of a full one) |
| `shipCapacity` | 0 | size of a ship a port starts when sea freight pays; 0 = ports start no ships |
| `shipSpeedKmPerDay` | 450 | speed of a started ship |
| `shipFuelUseBp` | 1500 | a ship's fuel use per unit-km against a lorry's (10000 = the same) |
| `commodityStorageDays` | 15 | a mine or well (a recipe with a `resource`, no inputs and a good that keeps) runs at capacity and keeps every built well manned until it holds this many days of full output; 0 = it produces to orders like any firm |
| `wageIndexationBp` | 5000 | share of local inflation a firm that is not losing money adds to pay each year (halved when unemployment is over 10%) |
| `pairingPerYearBp` / `separationPerYearBp` | 1500 / 300 | share of single adults who find a partner, and of couples who part, in a year |
| `sellerPreferenceBp` | 2500 | how much dearer a seller can seem to a family for being out of its way or not to its taste; each family and seller draws its own between 0 and this. 0 = every family buys from the cheapest seller it knows |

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
| `reservesBp` | 3000 | foreign money a central bank with a fixed rate starts with, as a share of what the exchange market holds |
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
| `basePrice` | starting reference price per unit; must be positive |
| `spoilPerDayBp` | share of every stock of this good (tills, firms, cargo) that rots per day; 0 = keeps |

## recipes[]

| Field | Meaning |
|---|---|
| `id` | unique id |
| `inputs` | `{ "good": units }` consumed per batch (may be empty) |
| `outputs` | `{ "good": units }` produced per batch; the first is the firm's main good |
| `minutes` | worker-minutes per batch |
| `seasonalityBp` | output swing over a 360-day year (0 = none). At `peakDay` output is ×(1 + swing), half a year later ×(1 − swing) |
| `peakDay` | day of year of peak output |
| `yieldVarianceBp` | seeded random daily yield noise, ± this much |
| `buildDays` | days a newly founded firm of this recipe spends being built (wells, mines, plants) before it produces. It hires its crew and pays them meanwhile, and owners count the wait in the start-up cost. Opening firms are already built |

## needs[] and wants[]

| Field | Meaning |
|---|---|
| `needs[].good` | an essential good |
| `needs[].perHeadMilli` | thousandths of a unit per resident per day (1000 = 1 unit) |
| `wants[].good` | a discretionary good |
| `needs[].substitutes` | optional `[{ "good", "unitsMilli" }]`: other goods that can fill the need, with thousandths of a unit per unit of need. Households switch when a substitute is at least 10% cheaper per unit of need, or when the need good runs out |
| `wants[].weight` | relative share of the goods part of the envelope |
| `wants[].luxuryBp` | Engel tilt: positive = a richer-than-average stratum spends more of its envelope on it, negative = a staple of the poor |

Needs and wants are **layered**: a stratum uses its own `needs`/`wants` if given, else its town's, else its nation's, else the world's. A list replaces the one above it (it is not merged), so repeat the goods you want to keep.

## nations[]

| Field | Meaning |
|---|---|
| `id` | identity, referenced by `towns[].nation` and by `tariff`/`borders` events |
| `name` | display name |
| `treasury` | opening cash |
| `taxShareBp` | share of every town tax receipt sent to the nation |
| `reserve` | cash kept; the rest is granted to towns per head each review |
| `tariffBp` | duty on goods a trader bought in another nation and sells here, paid to the selling town's treasury (0..50000) |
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
| `minWage` | wage floor (default: a third of `wage`) |
| `incomeTaxBp` | withheld from every wage |
| `salesTaxBp` | added to every retail sale |
| `treasury` | opening treasury cash |
| `publicMinutesPerHead` | public-service minutes the town hires per resident per day |
| `needs`, `wants` | override the nation's or world's lists for this town |
| `market` | the town's merchant till, see below |
| `households` | at least one stratum, see below |
| `firms` | producers, see below |
| `canBuild` | extra recipe ids entrepreneurs may open firms for here (recipes of existing firms are always allowed) |

### towns[].market

| Field | Meaning |
|---|---|
| `cash` | opening till cash |
| `owner` | `"town"` or a household id in this town; receives the till's surplus |
| `stock` | `{ "good": units }` opening stock; also the opening target |
| `prices` | `{ "good": price }` opening going prices (default: the base price). Set them to start a world with the price gaps trade has already settled into, such as dearer oil far from the wells |

### towns[].households[] (strata)

| Field | Meaning |
|---|---|
| `id`, `name` | identity (`id` unique in the town; `"town"` is reserved) |
| `population` | residents |
| `workforce` | residents who can work (≤ population) |
| `cash` | opening wallet |
| `tasteBp` | appetite for services and luxuries (10000 = normal) |
| `needs`, `wants` | override the lists for this stratum only (e.g. status goods for the rich) |

List strata **poorest first**: social mobility moves people between neighbouring entries. Wages are split across strata in proportion to workforce; profits go to whichever stratum owns the business. When population changes, workforce keeps its opening share of the stratum.

### towns[].firms[]

| Field | Meaning |
|---|---|
| `id`, `name` | identity (`id` unique across the world) |
| `recipe` | recipe id |
| `maxWorkers` | capacity, in workers |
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
| `cash` | opening cash (kept as working capital; profit above it goes to the owner weekly) |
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
| `minWage` | `town`, `amount` | new wage floor; the wage is raised to it if lower |
| `wage` | `town`, `amount` | set the wage now |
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
