# Command line and output files

```
econoline studio [world.json] [--port N] [--no-open]     open the Studio
econoline run <world.json> [--days N] [--seed S] [--runs N] [--out DIR] [--scenario FILE [--scenario-start DAY]]
econoline validate <world.json>                           list every problem in a world file
econoline new <dir> [--sample NAME]                       write a sample world and its scenarios (riverland by default; also five-nations, border-war, oil-shock-1973)
```

From a clone, use `dotnet run --project src/Econoline.Cli -- <command>`. To install the command globally:

```bash
dotnet pack src/Econoline.Cli -o nupkg
dotnet tool install -g Econoline.Cli --add-source nupkg
```

`--runs 50` repeats the run with 50 seeds (the first is `--seed`), as many at once as your computer has cores. The report gains the *Likely range* section and `ranges.csv`; everything else describes the run with the first seed.

`econoline run` writes an offline `report.html` (the same charts as the Studio) and one CSV per topic, with one row per day:

| File | Contents |
|---|---|
| `prices.csv` | retail, wholesale and bid price of every good in every town |
| `stock.csv` | stock held for sale, target, units sold |
| `employment.csv` | workforce, employed, unemployed, vacancies, public workers, average pay, CPI and inflation per town |
| `wages.csv` | average pay per hour per town |
| `households.csv` | per class: population, cash, deposits, income, spending, unmet needs, births, deaths, migration and mobility |
| `treasury.csv` | town treasury, taxes, public payroll |
| `nations.csv` | national treasury, population, tariff, borders, tariffs and export levies collected, public debt |
| `firms.csv` | per firm: workers, vacancies, wage offer, price, output, revenue, cost, profit, cash, equipment, productivity, utilisation, debt, founding day, owners, know-how |
| `banks.csv` | each bank's cash, deposits, loans, equity, interest rate, lending, write-offs and defaults |
| `trades.csv` | every carrier purchase and sale |
| `traders.csv` | carrier position, cash, cargo and fuel in the tank |
| `news.csv` | every news story: day, kind, town, nation, text and cause |
| `events.csv` | every event that fired and what it changed |
| `war.csv` | worlds with armies: per nation per day, soldiers, morale, supplies, casualties, civilian deaths, refugees, war bonds, debt, money printed and war spending |
| `ranges.csv` | with `--runs`: per day, for the world and each nation, the 10th percentile, median and 90th percentile of 11 measures and of those of every optional part that is on |
| `modules.csv` | the measures of the optional parts (rents, exchange rates, approval and so on) per day for the world, each nation and each town |
| `conservation.csv` | total money against money issued, and goods checks |

![The offline report: headline numbers and the nations compared](report-screenshot.png)
