# Changelog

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
