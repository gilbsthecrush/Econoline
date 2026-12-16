# Econoline

**A society you can open up and watch: an agent-based economy where every person, family and firm makes its own choices, and every coin has an owner.**

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![.NET 8+](https://img.shields.io/badge/.NET-8%2B-512bd4.svg)
![C# 9](https://img.shields.io/badge/C%23-9-239120.svg)
![Version 0.5](https://img.shields.io/badge/version-0.5-orange.svg)

![Econoline Studio playing five nations live: a map of towns and trade routes, with news that says why things happened](docs/live-screenshot.png)

Thousands of people work, shop, save, borrow, vote, start businesses, go bust, raise children and move house. Nobody tells the simulation what the wage should be or when a boom ends: prices, jobs, inequality, booms and crises **emerge** from many small decisions. Change a tax, close a border or start a war, and watch what follows and why.

**New in v0.5:** a live mode you can play, news that explains itself, housing, politics, currencies, education and research, shared businesses, war, and an engine several times faster. See the [changelog](CHANGELOG.md).

## Contents

- [Quickstart](#quickstart)
- [What you can do with it](#what-you-can-do-with-it)
- [What it simulates](#what-it-simulates)
- [Sample worlds](#sample-worlds)
- [Scenarios and events](#scenarios-and-events)
- [Building your own world](#building-your-own-world)
- [Using it in a game or program](#using-it-in-a-game-or-program)
- [How close is it to reality?](#how-close-is-it-to-reality)
- [How a day runs](#how-a-day-runs)
- [Limits](#limits)
- [Documentation](#documentation)
- [Contributing](#contributing) and [roadmap](#roadmap)

## Quickstart

You need the [.NET 8 SDK or newer](https://dotnet.microsoft.com/download) (Windows, macOS or Linux).

```bash
git clone https://github.com/gilbsthecrush/Econoline.git
cd Econoline
dotnet run --project src/Econoline.Cli -- studio
```

Your browser opens **Econoline Studio** at `http://localhost:5170` with the Riverland sample. Keep the terminal open while you use it. Nothing leaves your computer.

Three things to try first:

1. Click **Live**, then **Play**. Click a town on the map, and read the *News* tab to see why things happen.
2. In *Act*, pay everyone money or raise the minimum wage, and watch prices and jobs over the next months.
3. Back in **Report**, open **More ▾** and pin the run as a baseline. Then add *Failed harvest* from **Scenarios ▾** and compare.

## What you can do with it

| | |
|---|---|
| **Play a world live** | A map with lorries, ships and armies, four speeds, 34 kinds of order, goals to aim for, and people whose lives you can follow. |
| **Run experiments** | A slider for every lever, ready-made scenarios, a baseline to compare with, and charts for every nation and town. |
| **See the likely range** | Repeat a run with up to 100 seeds at once and chart the band that 8 in 10 runs fall in. |
| **Build worlds** | Add a town or a nation from a population alone, or write the world as one JSON file. |
| **Build on it** | A C# library with no dependencies for games and tools, and a command line that writes CSVs and an offline HTML report. |

It is made for students and teachers, game makers, researchers, local groups and tinkerers. It is a laboratory for *what if*, **not a forecasting tool**.

![The Studio's report: nations compared, with the levers open](docs/studio-screenshot.png)

## What it simulates

**Always there**

- **People and families** have ages, skills, savings and their own temperament. They look for work, shop around, buy what they need first, pair up and part, have children, retire, inherit and move to better prospects.
- **Firms** set their own prices and pay, hire and lay off, borrow, invest in equipment and fail. Families found new ones where they see a gap they can afford to fill, or work for themselves.
- **Banks** take deposits, price each loan by its risk and write off what fails. Bank runs can happen.
- **Trade** runs on real lorries and ships that burn fuel, pay tariffs and only sail when the price gap is worth it.
- **Government**: towns tax, pay benefits and pensions, hire public staff and borrow in slumps.
- **Nature**: harvests follow seasons and weather, deposits run out, and droughts, fires and epidemics strike.

**Optional parts.** Each is one block in the world file and one switch in the Studio. An empty block, such as `"housing": {}`, turns it on with real-world defaults.

| Part | What it adds |
|---|---|
| **Housing** | Renting, mortgages, landlords and builders; late rent, evictions and repossessions; rent caps, property tax and public housing. |
| **Politics** | Families judge their government by their own lives, vote and strike. Governments change taxes, tariffs and benefits within what they can pay for, answer a neighbour's tariff, and say why. |
| **Currencies** | Each nation has its own money. Rates follow trade, prices and interest; a fixed rate holds only while the reserves last. |
| **Knowledge** | Schools as good as their staffing, college, retraining, research, and better ways of working that spread between firms and along trade routes. |
| **Partners** | Families pool savings to start or rescue businesses none could pay for alone. |
| **War** | Armies drafted from the population; war paid by taxes, bonds or printing; sieges, occupation, blockades, refugees, reparations and default. Does nothing until a nation has an army. |

**What it holds itself to**

- **Realistic, not artificially stable.** Slumps, shortages and bankruptcies are allowed to happen. Every limit has a real-world basis, such as hours, stock, money, build time or a documented habit.
- **Every coin accounted for.** Money enters or leaves only through logged channels such as bank lending. Goods are made, moved and used up, never conjured. The books are checked every day, in each currency.
- **Repeatable.** The same world, seed and orders give exactly the same run, on any machine and any number of processor cores.
- **Open to inspection.** The decision rules and the real-world patterns behind them are written down in [docs/rlife-design.md](docs/rlife-design.md).

## Sample worlds

| Sample | What it is | Lessons |
|---|---|---|
| **`riverland`** (opens first) | One nation, four towns, 12,500 people | money printing, easy money, minimum wage, failed harvest, plague, industrial revolution, rent cap or building, knowledge economy |
| **`five-nations`** | Five nations with their own currencies, 16 towns, 64,500 people, roads and sea lanes | oil shock, drought, trade war, currency crisis |
| **`border-war`** | Two rivals and a neutral port, 27,000 people | guns versus butter, three ways to pay for a war, blockade, refugees, attrition, recovery |
| **`oil-shock-1973`** | The 1973 oil shock, scaled down: the benchmark world, with the optional parts left off | embargo, embargo with price controls, price rise alone |

All of them are in the Studio's **World** menu. Details: [samples/README.md](samples/README.md).

**Speed.** On a 12-core computer, a year with its full report takes about 6 seconds in Riverland, 9 in Border War and 14 in Five Nations.

## Scenarios and events

A scenario is a small JSON file of scheduled events, layered on top of any world that has what it mentions.

```json
{
  "name": "1973 embargo and price rise",
  "events": [
    { "day": 1006, "type": "exportPrice", "good": "oil", "nation": "sunreach", "amount": 180, "label": "Export price raised 70%" },
    { "day": 1007, "type": "embargo", "from": "sunreach", "to": "westland", "days": 152, "label": "Oil embargo" }
  ]
}
```

Add one in the Studio's **Scenarios** menu, or with `--scenario FILE` on the command line.

<details>
<summary><b>All event types</b></summary>

| Type | What it does |
|---|---|
| `yield` | changes how much a recipe produces for a while: harvests, blights, booms |
| `productivity` | permanently raises or lowers output of one recipe or of everything |
| `discovery` | adds to a deposit (a new oil or ore find) |
| `tax` | changes a town's income or sales tax |
| `stimulus` | issues new money per head (logged) |
| `minWage`, `wage` | sets a town's minimum wage or opening wage |
| `benefit`, `pension` | sets unemployment benefit or the pension |
| `publicService` | changes how much public service a town hires |
| `population` | multiplies a town's population: plague, baby boom |
| `closeRoute` | blocks a route: flood, war |
| `embargo` | stops all trade between two nations for a while |
| `tariff` | sets a nation's tariff |
| `borders` | opens or closes a nation's borders to migrants and foreign traders |
| `interestRate` | sets a nation's bank policy rate |
| `exportPrice` | an exporting state sets the price abroad and keeps the difference (an oil cartel) |
| `priceCap`, `priceFloor` | caps or floors the price of a good in a nation or town |
| `ration` | limits how much of a good each person may buy a day |
| `familySupport` | tops up families that have run out of money |
| `exchangeRate` | fixes a nation's money to another's, or lets it float |
| `election`, `govern` | holds an election now; lets you take policy out of the government's hands |
| `rentCap`, `propertyTax`, `buildHomes` | housing policy |
| `collegeFee`, `researchSupport` | what college costs, and the state's share of firms' research |
| `randomEvents` | switches random world events on or off |
| `mobilize`, `demobilize` | calls up a share of a nation's workforce, or sends it home |
| `war`, `offensive`, `peace` | declares war on a nation with an objective (raid, siege or conquer), orders a new offensive, or makes peace with reparations and ceded towns |
| `blockade` | seizes a share of the cargoes running into a nation |
| `warFinance`, `warBonds`, `default` | how a nation pays for war, a bond drive, a debt write-off |

</details>

All fields are in [docs/world-format.md](docs/world-format.md#events). A world or scenario can also set **goals**, such as keeping unemployment under 8% for two years.

**For teachers:** one routine works for every scenario. Run a baseline and pin it; add one shock; ask students to predict what will happen; compare. Then try another seed. If the story holds across seeds it is a result; if it doesn't, that is a lesson about uncertainty too.

## Building your own world

Start from a sample. A world is one JSON file, and comments are allowed.

```bash
dotnet run --project src/Econoline.Cli -- new my-world                        # Riverland and its scenarios
dotnet run --project src/Econoline.Cli -- new my-world2 --sample five-nations
dotnet run --project src/Econoline.Cli -- studio my-world/world.json
```

- **In the Studio:** move the levers, add towns and nations by population, then **More ▾ → Save world.json**.
- **By hand:** goods, recipes, needs, nations, towns, routes and carriers are all plain lists. `validate world.json` names every mistake and where it is.
- Money is in minor units (100 = 1.00) and rates in basis points (10000 = 100%).

[docs/world-format.md](docs/world-format.md) documents every field and has a [minimal world](docs/world-format.md#a-minimal-world) to copy.

## Using it in a game or program

Copy `src/Econoline` into your project or reference the built `Econoline.dll`.

```csharp
using System;
using Econoline;

var world = World.Load("world.json");
var player = world.OpenHolder("player", 50_000);          // 500.00 credits, logged as issued money

world.StepDay();                                          // once per in-game day

long bread = world.Town("millbrook").Market.Price("food");
world.Buy("millbrook", "grain", 20, player);              // real goods, real money
world.Enact(new EventDefinition { Type = "tariff", Nation = "riverland", Bp = 2500 });
foreach (var n in world.News) if (n.Day == world.Day) Console.WriteLine(n.Text + " " + n.Cause);
```

Player trading, goals, life stories, saves, threads and many seeds at once: [docs/library.md](docs/library.md).

## How close is it to reality?

The benchmark is the **1973 oil shock** ([how it is set up](docs/rlife-design.md#10b-historical-replication-the-1973-oil-shock)). In `oil-shock-1973`, Westland pumps most of its oil and imports the rest. In October 1973 its supplier raises the price, stops deliveries for five months and then nearly quadruples the price.

Median of 48 seeds, each compared with the same seed without the shock:

| Measure | United States, 1973–75 | Westland in Econoline |
|---|---|---|
| Oil price | crude about 4×; petrol about +40% in a year | retail oil 1.3× by early 1974, 2.5× by the end of 1974, 2.0× by the end of 1975 |
| Consumer prices | about +11% in 1974 | +10% by the end of 1974 (8 in 10 runs: +4% to +36%), +7% by the end of 1975 (+2% to +24%) |
| Unemployment | from 4.8% to about 9% by May 1975 | no rise in 1974 (about half a point lower late in the year), then about +1 point through 1975 |

The size of the price rise is about right for the typical run, and the rise in unemployment comes at about the right time but is far too small. The baseline rate of 7–8% is also higher than America's was, results vary a lot with luck, and this world runs short of basics more often than the other samples. So the model shows much of the inflation of the 1970s and only a little of the slump.

**Long runs.** Six seeds of six years in each sample, with random events off:

| | Riverland | Five Nations | Border War |
|---|---|---|---|
| Deaths from hunger, per 1,000 people a year | 1.1 | 2.9 | 1.8 |
| Basic needs going unmet, average | 0.8% | 2.3% | 1.0% |
| Basic needs going unmet, worst month | 4.3% | 5.5% | 3.9% |
| Unemployment, average | 7.6% | 10.7% | 7.9% |
| Consumer prices after six years (start = 100) | 97 | 91 | 95 |

## How a day runs

1. scheduled and random events; weather; technology; the draft
2. labour market: applications, offers, hires and quits
3. production (firms plan from their stock and orders, buy inputs, make goods)
4. payroll (taxes withheld)
5. soldiers are paid; shops restock; armies buy supplies; carriers buy, travel and sell
6. families shop: needs (or substitutes), then comforts and services
7. firms review prices, staffing and wage offers (weekly); armies march, fight and besiege towns
8. spoilage; banks collect interest and repayments, take deposits and withdrawals
9. monthly: elections and government decisions, rents and home sales, research, new firms and own-account starts, carriers start or wind up, migration, government budgets, the policy rate
10. demography: ageing, school, pairing, births, deaths, inheritance
11. statistics, a bank-run watch and the conservation check

Work that stays inside one town (2-4, 6, 7, ageing and statistics) runs for all towns side by side. Each town has its own random stream, and what it owes to shared accounts is added up afterwards in a fixed order, so the number of cores never changes the result. Steps that cross town lines run one at a time.

The decision rules and their real-world basis are in [docs/rlife-design.md](docs/rlife-design.md).

## Limits

- **Results vary by seed.** One run is one possible history; use **Runs** or `--runs` to see the range. The range covers luck, not doubt about the model's own settings.
- **Small businesses fail too often**: well over a third of all firms close in a year, against roughly a tenth in real economies. Most are young firms with fewer than ten staff.
- **Shortages are sharper than in rich countries.** A run-down harvest can still leave a town short of bread for a month or two.
- **Slumps are too shallow** after a supply shock, as the 1973 comparison shows.
- **Small worlds exaggerate.** One shipload can move a small country's exchange rate, and a town of 2,000 may have nobody who can fund a mine.
- **Left out:** a shadow economy, stock markets, insurance, land prices, and corruption. Parties are simple, and nations do not form alliances.
- **Not built yet:** calibration from real statistics, ranges that also vary the uncertain settings, and a validation report.

## Documentation

| | |
|---|---|
| [docs/studio.md](docs/studio.md) | the Studio, menu by menu, and playing live |
| [docs/world-format.md](docs/world-format.md) | every field of a world file, every event, goals and measures |
| [docs/command-line.md](docs/command-line.md) | commands and output files |
| [docs/library.md](docs/library.md) | using the C# library |
| [docs/rlife-design.md](docs/rlife-design.md), [docs/war-design.md](docs/war-design.md) | why the model works the way it does |
| [samples/README.md](samples/README.md) | the sample worlds and their lessons |
| [CHANGELOG.md](CHANGELOG.md) | what changed |

## Contributing

```
src/Econoline        the library: people, firms, trade, banks, government, the optional parts, the report
src/Econoline.Cli    the econoline command and the Studio (a small local web server and its page)
tests/               xUnit tests
samples/             the four sample worlds and their scenarios
docs/                guides and design notes
```

Build and test with `dotnet build` and `dotnet test`. Issues, ideas and pull requests are welcome. Please keep the core repeatable, keep money conserved (new flows go through the `Ledger`), give any new limit a real-world basis, and add a test for new behaviour.

## Roadmap

- **v0.5 (now):** live play, explained news, housing, politics, currencies, knowledge, partners and war.
- **v0.4 RLife:** individual people, families and firms; transport fuel; the 1973 replication.
- **v0.1–0.3:** the first engine, with classes instead of people.
- **Next:** deeper slumps after supply shocks, longer-lived small firms, and calibration from real data.

## License

MIT, see [LICENSE](LICENSE).
