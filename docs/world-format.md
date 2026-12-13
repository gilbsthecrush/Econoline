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
| `nation` | object | none | optional national treasury |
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
| `reviewDays` | 7 | length of the wage / dividend / rebate cycle |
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

## goods[]

| Field | Meaning |
|---|---|
| `id` | unique id, used everywhere else |
| `name` | display name (defaults to id) |
| `basePrice` | starting reference price per unit; must be positive |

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

## needs[] and wants[]

| Field | Meaning |
|---|---|
| `needs[].good` | an essential good |
| `needs[].perHeadMilli` | thousandths of a unit per resident per day (1000 = 1 unit) |
| `wants[].good` | a discretionary good |
| `wants[].weight` | relative share of the goods part of the envelope |

## nation

| Field | Meaning |
|---|---|
| `name` | display name |
| `treasury` | opening cash |
| `taxShareBp` | share of every town tax receipt sent to the nation |
| `reserve` | cash kept; the rest is granted to towns per head each review |

## towns[]

| Field | Meaning |
|---|---|
| `id`, `name` | identity |
| `wage` | opening wage per worked hour |
| `minWage` | wage floor (default: a third of `wage`) |
| `incomeTaxBp` | withheld from every wage |
| `salesTaxBp` | added to every retail sale |
| `treasury` | opening treasury cash |
| `publicMinutesPerHead` | public-service minutes the town hires per resident per day |
| `market` | the town's merchant till, see below |
| `households` | at least one stratum, see below |
| `firms` | producers, see below |

### towns[].market

| Field | Meaning |
|---|---|
| `cash` | opening till cash |
| `owner` | `"town"` or a household id in this town; receives the till's surplus |
| `stock` | `{ "good": units }` opening stock; also the opening target |

### towns[].households[] (strata)

| Field | Meaning |
|---|---|
| `id`, `name` | identity (`id` unique in the town; `"town"` is reserved) |
| `population` | residents |
| `workforce` | residents who can work (≤ population) |
| `cash` | opening wallet |
| `tasteBp` | appetite for services and luxuries (10000 = normal) |

Wages are split across strata in proportion to workforce; profits go to whichever stratum owns the business.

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

## traders[]

| Field | Meaning |
|---|---|
| `id`, `name` | identity |
| `home` | starting town |
| `cash` | opening cash (kept as working capital; profit above it goes to the owner weekly) |
| `capacity` | max units per trip |
| `speedKmPerDay` | travel speed |
| `owner` | `"townId:householdId"` or `"townId:town"` |

## events[]

Applied at the start of `day`. Also usable in a separate scenario file (`{ "name", "description", "events": [...] }`) passed with `--scenario`.

| `type` | Fields | Effect |
|---|---|---|
| `yield` | `recipe`, `bp`, `days`, optional `town` | multiply that recipe's output by `bp`/10000 for `days` (all towns if no `town`) |
| `tax` | `town`, `incomeTaxBp` and/or `salesTaxBp` | change tax rates from now on |
| `stimulus` | `amount`, optional `town` | issue `amount` of new money per resident (logged; total money rises) |
| `closeRoute` | `from`, `to`, `days` | traders cannot use the route |
| `minWage` | `town`, `amount` | new wage floor; the wage is raised to it if lower |
| `wage` | `town`, `amount` | set the wage now |
| `publicService` | `town`, `amount` | public-service minutes per resident per day |

Every event may have a `label`, shown as a marker on the report's charts.
