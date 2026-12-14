# Samples

## v0.4 (RLife, agent-based)

- `oil-shock-1973/world.json` - the 1973 oil shock, scaled down. **Westland** (six towns, 25,500 people) makes about two thirds of its own oil at the Redwell field and imports the rest by tanker from **Sunreach**. **Nordhaven** is a neutral port. Oil has no substitute: households spend about 6% of their budget on it (0.35 units a person a day, for driving and heating), farms and fishing boats burn it, and every lorry and ship runs on it. Day 1 is 1 January 1971; the embargo begins on day 1007 (17 October 1973).
- `oil-shock-1973/scenarios/` - `1-embargo-1973` (Sunreach raises its export price, embargoes Westland for five months, then quadruples the price), `2-embargo-with-controls` (the same, plus a Westland price cap and an allocation of 0.3 a person a day, which caused the real queues), `3-price-rise-only` (the price rise without the embargo).
- `five-nations/world.json` - a sandbox for experiments: five nations, 16 towns, 64,500 people, roads and sea lanes. **Qasira** holds the main oil field; the others trade grain, cloth, tools, fish and coal. Day 1 is 1 January 1980.
- `five-nations/scenarios/` - `1-oil-shock` (Qasira quadruples its export price and embargoes Aldmark), `2-drought` (half a grain harvest in three farming towns), `3-trade-war` (tariffs spread, then are lifted).
- `riverland/world.json` - a 12,500-person, one-nation RLife world, used by the tests.

## v0.3 (stratum model)

- `two-nations/world.json` - **Valley Compact** and **Highland League**, five towns, with eight lessons in `two-nations/scenarios/`.
- `three-towns/world.json` - the Valley towns on their own, with `drought` and `policy` scenarios.

These run on the current engine, but they were tuned for v0.3 and are not maintained for RLife.

```bash
dotnet run --project src/Econoline.Cli -- studio
dotnet run --project src/Econoline.Cli -- run samples/oil-shock-1973/world.json --scenario samples/oil-shock-1973/scenarios/1-embargo-1973.json --days 1800 --out out-embargo
dotnet run --project src/Econoline.Cli -- new my-world --sample five-nations
```
