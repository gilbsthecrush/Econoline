# Changelog

## 0.2.0 - 2026-12-13

- **Econoline Studio** (`econoline studio [world.json]`): a local, offline web page served from localhost. The *Levers* dropdown has a slider for every important number (global settings, nations, towns, strata, firms, goods, recipes, needs and wants, routes, traders) and a filter box. Changes re-run the simulation automatically. The *Scenarios* dropdown adds any scenario on any start day, stacked and removable. You can pin a baseline to compare runs, save `world.json`, load a world file and download the report.
- **Nations:** `nations[]` with their own treasury, tax share, tariff, border policy and default needs and wants; `towns[].nation`. The v0.1 single `nation` still works.
- **Tariffs:** traders pay a duty to the importing town when they sell goods bought in another nation, and price it into their loads.
- **Layered needs and wants:** world → nation → town → stratum, so cold countries need fuel and the rich can treat status goods as needs.
- **Population:** births and deaths (with famine mortality), migration along routes towards better prospects (borders permitting), and social mobility between strata. Migrants carry their money. All of these can be turned off with `populationDynamics`.
- **Daily paydays** (`payoutDays`, default 1): dividends, rebates and grants flow every day, so money circulates smoothly instead of in weekly lumps.
- New events: `population`, `tariff`, `borders`.
- Lesson scenarios for the new flagship sample `two-nations` (two nations, five towns): money printing, tariff war, minimum wage, famine, plague, border closure.
- CLI: `--scenario` can be repeated, and `--scenario-start DAY` shifts a scenario. `new --sample NAME` writes a sample with its scenarios.
- Report: rewritten as a shared JS renderer (also used by the Studio). It adds population by nation and by stratum, tariff revenue per day, nation sections with tariffs, an event table, and births, deaths, migration and mobility per stratum.
- CSV: new `nations.csv` and `events.csv`; population, migration and mobility columns in `households.csv`; nation in `treasury.csv`; unemployment and service minutes in `employment.csv`.
- Validation for nations, tariffs, town nations, layered needs and wants, and population settings.


## 0.1.0 - 2026-12-13

First public release.

- Library: deterministic daily simulation with conserved money (`Ledger`) and goods (`GoodsLedger`), checked every day.
- Markets per town with Retail / Wholesale / Bid prices from stock vs a sales-driven target, slow reference-price drift.
- Firms with recipes, planning `min(demand, profit, funds, capacity, inputs)`, weekly dividends and owner investment.
- Household strata with needs, savings buffer, discretionary envelope, local services and wants.
- Town wage authority, income and sales tax, public service, rebates; optional nation with per-head grants.
- Traders moving goods along routes with real hauling labour and travel time.
- Scheduled events and scenario files: yield shocks, tax, stimulus, route closures, minimum wage, wage, public service.
- Player API: `OpenHolder`, `Buy`, `Sell`, `Pay`, `ApplyEvent`, `Snapshot`, `StateHash`.
- CLI: `econoline run | validate | new`, CSV output and a self-contained offline HTML report.
- Sample world `three-towns` with drought and policy scenarios.
