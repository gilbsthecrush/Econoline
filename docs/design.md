# The v0.3 engine (history)

> This page describes the first engine, which v0.4 replaced. The current model is in [rlife-design.md](rlife-design.md).

## Principles

1. **Conserved money.** Every unit of money is a `long` in exactly one account: a household stratum's wallet, a firm, a market till, a town treasury, the nation, a trader or a player. Money moves only by `Ledger.Transfer(from, to, amount, memo)`, which refuses overdrafts. Money enters only by `Ledger.Issue`, which is logged (`Ledger.IssueLog`): opening balances, player accounts and `stimulus` events. Money is never destroyed.
2. **Every coin has an owner.** Profits are not abstract: a firm's surplus is paid to its owning stratum (or the town), a till's to its owner, a trader's to its owner. Taxes go to a treasury, which spends them on public wages and rebates. There are no sinks.
3. **Conserved goods.** Goods are integer units in stockpiles (till, firm, trader, player, household pantry). They appear only by production (`GoodsLedger.Produce`) and disappear only by consumption (`GoodsLedger.Consume`). Nothing teleports: traders carry cargo for the days a trip takes.
4. **No fake jobs.** Employment is worker-minutes actually used: firm batches, public service, hauling for traders, and household services. Every minute is paid at the town wage from a real account.
5. **Deterministic integer simulation.** Fixed daily steps, integer arithmetic (decimal only inside a few ratios, floored back to integers), a seeded SplitMix64 RNG, and lists iterated in file order. The same JSON, seed and calls give the same `World.StateHash()` on any machine.
6. **Checked every day.** At the end of each step the ledgers are recounted: sum of balances must equal money issued, no balance or stockpile may be negative, and held goods must equal opening + produced − consumed. A fault throws `ConservationException` (or is recorded when `ThrowOnViolation = false`).

## Actors

| Actor | Holds | Does |
|---|---|---|
| **Market (till)** | cash, stock | quotes Retail / Wholesale / Bid from stock vs target; buys output from firms and traders, sells to households, firms, traders and players |
| **Firm** | cash, unsold output | runs one recipe; hires labour; buys inputs; sells output to the till |
| **Household stratum** | wallet, population | supplies labour; buys needs, services and wants; owns firms and tills; is born, dies, migrates and moves between strata |
| **Town** | treasury, wage | collects tax; pays public-service workers; sets the wage weekly; rebates surplus |
| **Nation** (any number) | treasury, tariff, border policy, default needs | takes a share of every tax receipt; collects tariffs on imports from other nations; grants the surplus back to its towns per head; opens or closes its borders to migrants |
| **Trader** | cash, cargo | buys where cheap, pays haulers, travels, sells where dear |
| **Holder** (player) | cash, goods | buys and sells through the public API |

## Prices

For each good a till keeps a *target stock* and a *reference price* (starts at the good's `basePrice`).

```
pressure  = (target − stock) / (target + stock)          // +1 empty, 0 at target, → −1 glutted
mid       = reference × clamp(1 + pressure × elasticity, minPrice, maxPrice)
retail    = mid × (1 + retailMarkup)        // households and players, plus sales tax
wholesale = mid × (1 + handlingFee)         // firms buying inputs, traders buying cargo
bid       = mid × (1 − bidDiscount)         // what the till pays sellers
```

The spread between bid and retail is the merchant's margin. Each day the till's *sales trend* (an exponential average of units sold plus demand it could not serve) is updated, and the target moves toward `trend × targetCoverDays`, by at most `targetStepBp` per day. Each week, a good whose stock stayed below 70% of target nudges its reference price up by `priceDriftBp`; one above 130% nudges it down (bounded to ¼–4× base). That slow drift is what produces inflation and deflation.

## Firms

Each day every firm plans

```
B = min( demand, profit, funds, capacity, inputs )
demand   = share of (target + expected sales − stock − unsold output) for its main good
profit   = 0 if bid revenue per batch < wholesale inputs + wages per batch
funds    = cash / cost per batch
capacity = maxWorkers × workMinutesPerDay / recipe minutes
inputs   = (till stock + own stock) / input per batch
```

Unmet input needs are recorded as lost demand at the till, so input prices and targets rise. Labour left after public service is shared pro rata to planned minutes. Firms then produce in tier order (raw materials first, so a kitchen can buy the grain a farm sold minutes earlier), paying wages through the town (income tax withheld; the net split across strata by workforce). Output yield can vary by season (a triangle wave over a 360-day year) and by seeded noise. Output is offered to the till at bid, limited by the till's cash and room (2 × target).

Weekly, a firm keeps a reserve of `firmReserveDays` × its average daily cost and pays the rest to its owner. If it is below its reserve, its owner invests up to a quarter of the owner's own cash. Tills do the same with `tillReserveDays` of purchases.

**Competition.** When several firms make the same good in a town, half of the demand is shared by capacity (loyal customers) and the other half goes to the cheapest producer per unit first, so better-equipped firms win market share.

## Capital and technology

With `capitalGood` set (the samples use tools), each firm holds an equipment pile. Output per batch is multiplied by `1 + capitalBoost × held / needed` (needed = `maxWorkers × capitalPerWorker`) and by the world technology level, which grows by `productivityGrowthPerYearBp` and jumps on `productivity` events. Equipment wears out at `depreciationPerYearBp` (the worn units are consumed). Each payday a firm short of equipment buys it from the till out of its surplus before paying dividends; when it is far enough short it borrows. Equipment is a real good, so investment is demand for the toolmakers.

## Firm lifecycle

Each review period:

- **Grow:** a firm busy at least `expandUtilisationBp` of its capacity, profitable and with half its reserve in cash adds `expandStepBp` workers (up to a third of the town's workforce). If it lacks the cash it may borrow it. Cheap credit lowers the threshold, dear credit raises it.
- **Shrink:** below `shrinkUtilisationBp` it sheds half a step.
- **Exit:** a private firm that loses money while half idle (or sits almost idle) for `exitLossDays` closes. Liquidation sells its stock and equipment to the till at half the bid (only from cash the till can spare), repays the bank, writes off the rest of the debt and pays anything left to the owner.
- **Entry:** for each recipe the town can build (its firms' recipes plus `canBuild`) whose good is short (till below `entryCoverBp` of target), whose existing firms are busy, and whose margin beats `entryMarginBp` (plus the credit tilt), the town's richest stratum founds a firm of `newFirmWorkers`. It pays `founderEquityBp` of the start-up cost (working capital plus equipment) and the bank lends the rest if the firm looks creditworthy. Without enough unemployment only a very profitable gap attracts a newcomer.

## Banks and credit

A nation may have a bank. Every payday each stratum keeps a few days of spending (at least its savings buffer) in its wallet and deposits part of the rest (more when the policy rate is high), up to about a month of spending. It withdraws when its wallet falls below half the buffer; if the bank lacks the cash, the refused withdrawal is news (a bank run). Loans run for `loanTermDays` at the policy rate plus `loanSpreadBp`. Interest accrues daily (fractions carried), principal falls due in equal parts, and `loanGraceDays` in arrears forces bankruptcy. Savers earn the policy rate on the share of deposits that is lent out. A bank lends only cash above `bankReserveRatioBp` of deposits, and only when the firm's smoothed daily profit covers its payments `loanCoverBp` times (more when rates are high). When money is cheaper than normal (8%), owners borrow for equipment first and keep profit as dividends; when it is dearer, they pay debt down early out of profit. The bank's profit above its capital goes to its owner. All of these are ledger transfers, so money stays conserved.

## Goods: spoilage and substitution

Goods with `spoilPerDayBp` rot in tills, firm stocks and trader cargo (worn and spoiled units are consumed and logged). Traders subtract expected spoilage on the way when pricing a load, and never haul more than the destination till can pay for. A need may list substitutes; households fill it from the cheapest acceptable good per unit of need (a substitute must be 10% cheaper to be chosen first) and switch when the shelf runs out. A want's `luxuryBp` tilts spending by wealth (Engel's law): positive goods take more of a rich stratum's envelope, negative ones more of a poor one's. Households budget their savings buffer at no more than twice the base price of their needs, so a price spike makes them buy less instead of hoarding for it.

## News

The world keeps a feed of what happened: firms opened, grown, closed or bankrupt, hunger and recovery, bank runs, and every applied event. It is in `World.News`, `news.csv`, the report's headlines and the Studio.

## Households

Each stratum, each day:

1. **Needs.** Buy `population × perHeadMilli / 1000` units of each essential good (fractions carry over). If the till is short, all strata are rationed pro rata. Anything not bought is *unmet need*.
2. **Envelope.** With `P` = today's cost of needs, `W` = cash after needs, `I` = smoothed income, `buffer = P × savingsDays`:

   ```
   ramp     = clamp((W − P) / 2P, 0, 1)
   envelope = ramp × (alpha × max(0, I − P) + lambda × max(0, W − buffer)) × taste
   envelope ≤ W − P   (always keep tomorrow's needs)
   ```

   Alpha is the share of surplus income spent; lambda the share of excess wealth spent per day. Richer strata with higher `tasteBp` spend more on comforts.
3. **Services.** `servicesShareBp` of the envelope hires local labour directly (domestic help, entertainment, repairs), limited by idle workers.
4. **Wants.** The rest is split across `wants` by weight and spent on those goods at retail plus sales tax. A small carry lets dear goods be bought every few days.

## Labour and the wage

Every town has one workforce (sum of its strata's `workforce`) and one wage. Each review period (`reviewDays`):

- if vacancies exceeded 1% and unemployment was below target, or unemployment was below half the target: wage up `wageStepBp`;
- if unemployment was above twice the target: wage down `wageStepBp`, not below `minWage`.

## Government

- **Income tax** is withheld from every wage payment; **sales tax** is added to every retail sale.
- With a nation, `taxShareBp` of each receipt goes to the national treasury; each payday the nation grants everything above its `reserve` to its towns in proportion to population.
- **Tariffs:** a trader remembers which nation its cargo was bought in. Selling it in a town of another nation costs `tariffBp` of the sale value, paid to that town's treasury (and counted as tax, so the nation takes its share). Traders subtract the tariff when choosing loads, so high tariffs cut cross-border trade.
- **Public service:** each day the town hires `population × publicMinutesPerHead` minutes (if it can pay and workers are free).
- **Rebate:** each payday (scaled to the payday length), `rebateShareBp` of the treasury above `treasuryReserveDays` of public payroll is paid to residents per head.

## Trade

Routes join two towns with a distance. A trader in a town picks the single most profitable load over every route out of it: units × (destination bid − origin wholesale − hauling cost), only if the margin beats `traderMinMarginBp`, without draining the origin below half its target or overfilling the destination. Hauling hires origin labour: `distance × haulMinutesPer100UnitKm / 100` minutes per unit. The trip takes `ceil(distance / speed)` days; on arrival the trader sells to the till at bid (as much as the till can pay for). If nothing pays where it stands, the trader travels empty toward the neighbour with the best load. Each payday, trader profit above its opening cash goes to its owner.

## Events

Scheduled events (in the world or a scenario file) apply at the start of their day; `World.ApplyEvent` applies one immediately. Yield shocks multiply recipe output for a number of days; tax, wage and public-service events change town policy; `stimulus` issues new money per head (logged); `closeRoute` blocks a route for traders (and migrants); `population` scales a town's people; `tariff` and `borders` change a nation's policy.

## Population

Run each review period when `populationDynamics` is on. Integer people with fractional carries (thousandths), so results stay deterministic and small strata still change.

- **Births** = population × `birthRatePerYearBp` × days/360 × (1 − unmet share).
- **Deaths** = population × (`deathRatePerYearBp` + `famineDeathPerYearBp` × unmet share) × days/360.
- **Prospects** of a stratum = income EMA ÷ daily cost of its needs (bp) − 2 × unmet bp.
- **Migration:** along every open route, for each stratum id present in both towns, if the better town's prospects beat the other's by more than `migrationGapBp` (relative; twice that across a border), `migrationBp` × the excess of the population moves, at most a quarter. Migrants carry their per-head share of the wallet (a ledger transfer). Crossing a border needs both nations' `openBorders`.
- **Mobility:** for neighbouring strata (listed poorest first), if the lower stratum's cash per head reaches `mobilityThresholdBp` of the upper's, `mobilityBp` of it rises; if the upper's falls below the lower's, `mobilityBp` of it falls. Movers carry their per-head cash.
- Workforce keeps each stratum's opening workforce/population ratio.

## The daily step

```
1. apply scheduled events
2. reset day counters; labour pool = workforce × workMinutesPerDay
3. public service: town hires and pays from its treasury
4. firms plan batches; labour shared pro rata
5. production by tier: buy inputs, consume, pay wages, produce, sell output to the till
6. traders: arrive and sell (or carry unsold cargo to a better market); buy and depart (or reposition empty)
7. households: needs (rationed if short; substitutes; layered per stratum), then services, then wants
8. spoilage in tills, firm stocks and cargo
9. markets: update sales trends and targets; firm cost and profit EMAs
10. banks: interest and loan payments, arrears and bankruptcies; equipment wear; technology growth
11. every payoutDays: firms invest, borrow or repay, then dividends or recapitalisation (firms, tills, traders); deposits and withdrawals; bank dividends; national grants, treasury rebates
12. every reviewDays: wage review, price drift; hunger news; firm growth, shrinking, exit and entry; births, deaths, migration, mobility
13. conservation check; optional snapshot into History
```

## Not modelled (yet)

Housing, land, multiple currencies and exchange rates, stock markets, household borrowing. The design leaves room for each: they only need new accounts and new logged transfers.
