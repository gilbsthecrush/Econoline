# Econoline

**An economy you can open up and watch: a small, deterministic simulation where every coin has an owner.**

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![.NET 8+](https://img.shields.io/badge/.NET-8%2B-512bd4.svg)
![C# 9](https://img.shields.io/badge/C%23-9-239120.svg)
![Version 0.3.0](https://img.shields.io/badge/version-0.3.0-orange.svg)

Econoline simulates nations made of towns full of people from different social strata (labourers, artisans, proprietors, or any classes you define).

- They work in firms, earn wages, pay taxes, buy food and comforts from their town's market, save and spend.
- Entrepreneurs open firms where goods are short, firms buy equipment, grow, borrow from banks, and go bust.
- Traders carry goods between towns and pay tariffs at borders.
- People are born and die, migrate to towns with better prospects, and rise or fall between classes.
- Food rots, people switch to cheaper substitutes, and a news feed tells you what just happened.

Every day, money flows from households to markets, on to firms, back to workers as wages, and up to governments as taxes. It comes back down as public wages, rebates and grants. Nothing is faked: no money appears or vanishes outside a logged channel, and no job exists without real work behind it.

Econoline comes in four parts:

- **A C# library**: no dependencies, targets `net8.0`, plain C# 9, so it runs in Unity, Godot, MonoGame or on a server.
- **Econoline Studio**: a page in your browser with a slider for every lever and ready-made lesson scenarios. It runs on your own computer and needs no internet.
- **A command-line tool**: runs a world and writes CSVs.
- **A self-contained HTML report** of every run, which works offline.

![Econoline Studio with the Levers dropdown open](docs/studio-screenshot.png)

## Contents

- [What you can use it for](#what-you-can-use-it-for)
- [What it simulates](#what-it-simulates)
- [Quickstart](#quickstart)
- [Using the Studio](#using-the-studio)
- [Lessons and scenarios](#lessons-and-scenarios)
- [Building your own world](#building-your-own-world)
- [Using it in a game](#using-it-in-a-game)
- [Command line and output](#command-line-and-output)
- [How it works](#how-it-works)
- [Sample worlds](#sample-worlds)
- [Project layout and contributing](#project-layout-and-contributing)
- [Roadmap](#roadmap)

## What you can use it for

| You are... | Use Econoline to... |
|---|---|
| **A game developer** | Give your game a living economy: prices that respond to scarcity, towns that boom and bust, social classes with real budgets, traders that move goods, nations with borders and tariffs, and player trades that move real money. Call `world.StepDay()` from your game loop. |
| **A student or teacher** | See economics happen instead of reading about it. Move one slider (a tax rate, a harvest, a tariff, the minimum wage) and watch inflation, unemployment, trade, migration, inequality between classes and fiscal policy play out over a simulated year. Eight ready-made lessons are included. |
| **A designer, modder or tinkerer** | Just mess around: build a famine, a gold rush, a trade war, a welfare state, or a world of your own in plain JSON. |
| **A researcher or analyst** | Run reproducible what-if experiments with an agent-based model that conserves money and goods exactly. The same input and seed always give the same result, so runs can be compared and shared. |

## What it simulates

- **Supply and demand:** each town market prices goods from its stock against a moving target. Shortages raise prices; gluts lower them.
- **Inflation and deflation:** reference prices drift when shortages or gluts persist, and wages follow vacancies and unemployment.
- **The circular flow of income:** households → markets → firms → wages, dividends and taxes → households.
- **Inequality between classes:** profits go to owners and wages to workers, so you can watch wealth concentrate or spread.
- **Fiscal policy:** income and sales tax, public-service jobs, rebates to residents, and national treasuries that redistribute between towns.
- **Nations and tariffs:** each nation has its own treasury, tariff, border policy and needs (people in a cold country also need fuel). Tariffs make imports dearer and raise government revenue.
- **Population, migration and social mobility:** births and deaths respond to hardship, people migrate towards better prospects unless borders are closed, and families rise or fall between classes as their wealth changes.
- **Business cycles and competition:** firms open where a good is short and profitable, expand when busy, shrink when idle and close after long losses. Better-equipped firms undercut the rest and win customers.
- **Capital and productivity:** firms buy tools as equipment that raises output and wears out, so investment is real demand. Technology can grow steadily or jump (an industrial revolution).
- **Banks, interest and credit:** each nation can have a bank that takes deposits and lends to firms. Cut the interest rate and borrowing, investment and new firms boom; raise it and firms pay down debt, lending dries up, and weak firms go bankrupt with their loans written off.
- **Perishable goods and substitutes:** food and fish spoil on shelves and in traders' carts; when food runs short people switch to fish; luxuries take a bigger share of a rich family's spending than a poor one's (Engel's law).
- **Trade and comparative advantage:** traders buy where goods are cheap and sell where they are dear, but only when the price gap beats the cost of hauling and the tariff.
- **Shocks and policy:** droughts, money printing, tariff wars, minimum wages, plagues, famines, border closures and blocked routes, scheduled on any day and compared with a normal year.

## Quickstart

You need the [.NET 8 SDK or newer](https://dotnet.microsoft.com/download) (Windows, macOS or Linux).

```bash
git clone https://github.com/gilbsthecrush/Econoline.git
cd Econoline
dotnet run --project src/Econoline.Cli -- studio
```

Your browser opens Econoline Studio at `http://localhost:5170` with the 1973 oil-shock sample loaded. Keep the terminal open while you use it; press Enter there to stop it.

## Using the Studio

Start it with `econoline studio` (or `econoline studio path/to/world.json` to open your own world). The page only talks to your own computer.

**The top bar**

- **World**: choose a sample, or your own file if you opened one.
- **Days**: how long to simulate (30 to 1,095).
- **Seed**: a different seed gives different harvest luck.
- **Run**: re-runs the simulation. With **Auto-run: on**, every change re-runs it by itself (a year takes well under a second).

**Levers ▾**

This dropdown has a slider for every important number. Labels turn blue when a value differs from the loaded world, and **Reset all levers** undoes your changes. Type in the filter box to find a lever quickly ("tax", "wage", "Saltmere", "grain").

| Group | What you can change |
|---|---|
| Global settings | prices and markups, how fast prices react, wage rules, how households save and spend, business reserves, firm entry, growth and exit, equipment and technology, banking and credit rules, government rebates, hauling cost, birth, death, migration and mobility rates |
| Nations | tax share, tariff, open or closed borders, reserve, bank interest rate and capital, needs and wants |
| Towns | wage, minimum wage, income and sales tax, public service, treasury, market cash and stock |
| Strata (classes) | population, workforce, savings, appetite for comforts |
| Firms | workers and cash |
| Goods, recipes | base prices and spoilage per day; production time, outputs, inputs, seasons, randomness |
| Needs, wants, trade | daily needs per person, substitutes, spending weights, luxury tilt, route distances, trader capacity, speed and cash |

**Scenarios ▾**

This dropdown lists the lessons for the loaded world.

1. Choose a lesson.
2. Set **Start on day**.
3. Click **Add to this run**.

You can stack several lessons, and remove any event with **×** under *Active events*. Each event appears as a dashed line on every chart. If you opened your own world, the Studio also lists the files in a `scenarios` folder next to it.

**More ▾**

- **Pin this run as baseline**: later runs show a comparison table against it. With several nations, it also compares each nation's unemployment, inflation, output per head and public debt. For example, pin a normal year, then add *Famine*.
- **Save world.json**: keeps your slider changes as a file.
- **Load a world file**: opens a world you saved earlier.
- **Download report.html**: a standalone report you can share.

**Reading the page**

- **Tiles** at the top: whether money and goods were conserved, total money, output, population, trader trips, employment, the share of essential needs met, firms in business (opened and closed) and wealth inequality (Gini).
- **Jump to** (with two or more nations): a bar that stays at the top as you scroll, with links to each section and each nation.
- **Nations compared** (with two or more nations): a scorecard with one row per nation. For each measure it shows the final-day value, the change since day 1 and a small trend line. The measures are unemployment, inflation, consumer prices, wage, output per head, savings per head, unmet needs, public debt, firms and inequality. The best nation on each measure is in green and the worst in red; for inflation, best means closest to 2%. Below it, one chart per measure has one line per nation, and each nation keeps its colour everywhere. Click a nation's button to hide or show it.
- **Headlines**: the latest news (new firms, closures, bankruptcies, hunger, bank runs, policy changes), with every story one click away.
- **World** charts: money, output, trade, population per nation, tariff revenue, inequality and the number of firms.
- **One section per nation**: the bank's deposits and loans, its interest rate, and a table of its towns (unemployment, inflation, wage, unmet needs, firms, and a trend line).
- **One section per town**, folded away when the world has more than three towns (click a town's name in the table or its bar to open it): unemployment and inflation, prices, employment, wage, cash per head and population for each class, the town treasury, unmet needs and the number of firms.
- Hover over any chart to read exact values. *Final-day tables* under each town list prices, every firm (workers, equipment, how busy it is, cash, debt, founding day), and births, deaths, migration and mobility for each class.

## Lessons and scenarios

A scenario is a small JSON file of scheduled events, layered on top of a world. The two-nations sample comes with eight lessons, and each file explains what to watch:

| Lesson | What happens | What to watch |
|---|---|---|
| **Money printing** | three handouts of new money, a month apart | total money steps up, prices and wages climb, real output barely moves |
| **Tariff war** | the Valley raises its tariff, the Highlands retaliate, then a truce | cross-border trade falls, import prices rise, tariff revenue spikes |
| **Minimum wage** | a high wage floor in one town, a moderate one in another | employment, labourers' income and migration in each town |
| **Famine** | the fishing season fails and the peat bogs flood | food prices double, unmet needs, deaths, migration to the Valley |
| **Plague** | two towns lose a third and a quarter of their people | labour becomes scarce, wages and survivors' wealth per head rise |
| **Border closure** | the famine again, but the Valley shuts its border | people are trapped, goods still flow, more deaths than in the plain famine |
| **Easy money, then a squeeze** | the Valley bank cuts its rate to 0.5%, then raises it to 15% | loans and new firms swell, then firms rush to repay, lending dries up |
| **Industrial revolution** | power looms double weaving output, then steam lifts all output by a quarter | cloth gets cheaper, output rises, weavers lose jobs until demand catches up |

The `three-towns` sample also has *Drought* and *Policy* (a tax rise, a minimum wage and a flooded route).

**For teachers:** one simple routine works for every lesson.

1. Run a normal year and pin it as the baseline.
2. Add one lesson.
3. Ask students to predict what will happen before they look.
4. Compare the two runs.

Then let them move one lever (for example the tariff, or the migration speed) and explain the difference. Every number can be exported as CSV for spreadsheet work.

**Write your own** (from the command line, `--scenario FILE` adds one; `--scenario-start DAY` moves it so its first event lands on that day):

```json
{
  "name": "Drought",
  "description": "Grain at 35% for two months, then a relief payment.",
  "events": [
    { "day": 120, "type": "yield", "recipe": "grow-grain", "bp": 3500, "days": 60, "label": "Drought" },
    { "day": 150, "type": "stimulus", "amount": 3000, "label": "Relief payment" }
  ]
}
```

**Event types:**

| Type | What it does |
|---|---|
| `yield` | changes how much a recipe produces: harvests, blights, booms |
| `tax` | changes a town's income or sales tax |
| `stimulus` | issues new money per head (logged) |
| `closeRoute` | blocks a route: embargo, flood, war |
| `minWage` | sets a town's minimum wage |
| `wage` | sets a town's wage |
| `publicService` | changes how much public service a town hires |
| `population` | multiplies a town's population: plague, baby boom |
| `tariff` | sets a nation's tariff |
| `borders` | opens or closes a nation's borders to migrants and foreign traders |
| `interestRate` | sets a nation's bank policy rate |
| `productivity` | permanently raises (or lowers) output of one recipe or of everything |
| `exportPrice` | an exporting state sets the price abroad and keeps the difference (an oil cartel) |

All fields are in [docs/world-format.md](docs/world-format.md#events).

## Building your own world

A world is one JSON file (comments allowed). Start from a sample:

```bash
dotnet run --project src/Econoline.Cli -- new my-world                 # the 1973 oil shock plus its scenarios
dotnet run --project src/Econoline.Cli -- new my-world --sample five-nations
dotnet run --project src/Econoline.Cli -- studio my-world/world.json
```

Edit it in any text editor, or move the Studio's sliders and use **Save world.json**. Check it at any time with `econoline validate world.json`, which lists every problem with its location.

```jsonc
{
  "name": "My world", "seed": 1,
  "goods":   [ { "id": "grain", "basePrice": 300 }, { "id": "food", "basePrice": 1050 } ],
  "recipes": [ { "id": "grow-grain", "outputs": { "grain": 20 }, "minutes": 480 } ],
  "needs":   [ { "good": "food", "perHeadMilli": 1000 } ],          // 1 unit per person per day
  "wants":   [ { "good": "ale", "weight": 4 } ],
  "nations": [ { "id": "valley", "name": "Valley Compact", "taxShareBp": 1500, "tariffBp": 500, "openBorders": true } ],
  "towns": [ {
      "id": "fairfield", "nation": "valley", "wage": 600, "incomeTaxBp": 1000, "salesTaxBp": 500, "treasury": 400000,
      "market":     { "cash": 1500000, "owner": "proprietors", "stock": { "grain": 2400 } },
      "households": [ { "id": "labourers", "population": 300, "workforce": 170, "cash": 2400000 },
                      { "id": "proprietors", "population": 30, "workforce": 10, "cash": 1800000, "tasteBp": 13000 } ],
      "firms":      [ { "id": "farm", "recipe": "grow-grain", "maxWorkers": 30, "cash": 300000, "owner": "proprietors" } ]
  } ],
  "routes":  [ { "from": "fairfield", "to": "crossway", "distanceKm": 60 } ],
  "traders": [ { "id": "barge", "home": "fairfield", "cash": 300000, "capacity": 600, "owner": "fairfield:proprietors" } ]
}
```

Things to know:

- **Money** is in minor units (100 = 1.00 credit). Rates are in basis points (`bp`: 10000 = 100%).
- **Strata** are listed poorest first; social mobility moves people between neighbouring entries. Give them any names you like.
- **Needs and wants are layered**: a stratum's own list, else its town's, else its nation's, else the world's. So a cold nation can need fuel, and the rich can treat fine cloth as a need.
- **Nations** group towns. Each one takes a share of its towns' taxes, charges tariffs on goods from other nations, grants its surplus back per head, and opens or closes its borders. (A v0.1 world with a single `nation` still works.)
- **Banks** are optional, one per nation: `"bank": { "name": "Valley Savings Bank", "cash": 800000, "policyRateBp": 500 }`.
- **Capital** is off until you name an equipment good: `"settings": { "capitalGood": "tools" }`.
- **Perishables and substitutes:** `{ "id": "fish", "basePrice": 260, "spoilPerDayBp": 600 }`; `{ "good": "food", "perHeadMilli": 1000, "substitutes": [ { "good": "fish", "unitsMilli": 4000 } ] }`; `{ "good": "cloth", "weight": 4, "luxuryBp": 6000 }`.
- **New industries:** `"canBuild": [ "smoke-fish" ]` on a town lets entrepreneurs open firms for recipes the town does not have yet.

Every field is documented in [docs/world-format.md](docs/world-format.md).

## Using it in a game

Reference the library: copy `src/Econoline` into your project, or reference the built `Econoline.dll`. Then drive it from your game loop:

```csharp
using System.Linq;
using Econoline;

var world = World.Load("world.json");            // or World.FromJson(text)
var player = world.OpenHolder("player", 50_000); // 500.00 credits, logged as issued money

// once per in-game day
world.StepDay();

// read the economy
var town = world.Town("fairfield");
long bread = town.Market.Price("food", PriceKind.Retail); // minor units: 1150 = 11.50
long stock = town.Market.StockOf("food");
int employed = town.EmploymentBp(world.Settings.WorkMinutesPerDay); // 9600 = 96%
foreach (var stratum in town.Households)
    Console.WriteLine($"{stratum.Name}: {stratum.Population} people, {world.Money(stratum.CashPerHead)} per head");
foreach (var nation in world.Nations)
    Console.WriteLine($"{nation.Name}: tariff {nation.TariffBp / 100}%, treasury {world.Money(nation.Treasury.Balance)}");
foreach (var bank in world.Banks)
    Console.WriteLine(: deposits {world.Money(bank.Deposits)}, loans {world.Money(bank.LoansOutstanding)}");
foreach (var item in world.News.Where(n => n.Day == world.Day))
    Console.WriteLine(item.Text);                 // "Saltmere Food Works 1 went bankrupt..."

// the player trades with real money and real goods
TradeReceipt r = world.Buy("fairfield", "grain", 20, player);
world.Sell("crossway", "grain", r.Quantity, player);

// world events from gameplay
world.ApplyEvent(new EventDefinition { Type = "closeRoute", From = "fairfield", To = "crossway", Days = 10 });
world.ApplyEvent(new EventDefinition { Type = "tariff", Nation = "valley", Bp = 2500 });
world.ApplyEvent(new EventDefinition { Type = "interestRate", Nation = "valley", Bp = 200 });

// for UIs and saves
DaySnapshot snap = world.Snapshot();
string hash = world.StateHash(); // identical across machines for the same inputs
```

Tips:

- **Time:** one `StepDay()` is one day. Call it on a timer, at sleep, or when the player travels.
- **Formatting money:** use `world.Money(x)`.
- **Player wealth:** `OpenHolder` issues the starting cash. After that, the player only gains money by selling to markets, or by being paid with `world.Pay(...)` from a real account (for example a town treasury paying a quest reward).
- **People:** population changes run every review period. Turn them off with `"populationDynamics": false` if your game manages people itself.
- **Firms:** `town.Firms` changes as firms open and close (closed ones stay in `world.ClosedFirms`). Turn the lifecycle off with `"firmDynamics": false` if your game places businesses itself.
- **Determinism:** the same JSON, seed and sequence of calls always give the same state. That helps with lockstep multiplayer, replays and tests.
- **Engines:** the core is plain C# 9 that depends only on `System.Text.Json`, so it compiles in Unity and Godot.

## Command line and output

```
econoline studio [world.json] [--port N] [--no-open]     open the Studio
econoline run <world.json> [--days N] [--seed S] [--out DIR] [--scenario FILE [--scenario-start DAY]]
econoline validate <world.json>                           list every problem in a world file
econoline new <dir> [--sample NAME]                       write a sample world and its scenarios (default oil-shock-1973; also five-nations, riverland, two-nations, three-towns)
```

`--scenario` may be given several times. From a clone, use `dotnet run --project src/Econoline.Cli -- <command>`. To install the command globally:

```bash
dotnet pack src/Econoline.Cli -o nupkg
dotnet tool install -g Econoline.Cli --add-source nupkg
```

`econoline run` writes an offline `report.html` (the same charts as the Studio) and one CSV per topic, with one row per day. Open them in a spreadsheet, Python/pandas, R or Excel:

| File | Contents |
|---|---|
| `prices.csv` | retail, wholesale and bid price of every good in every town |
| `stock.csv` | market stock, target, units sold and bought |
| `employment.csv` | employment, public-service staffing, unemployment, service minutes |
| `wages.csv` | wage per hour per town |
| `households.csv` | population, cash, bank deposit, income, spending, unmet needs, births, deaths, migration and mobility per class |
| `treasury.csv` | town treasury, taxes, public payroll, market cash |
| `nations.csv` | national treasury, population, tariff, border policy, tariffs collected |
| `firms.csv` | batches, output, minutes worked, revenue, cost, cash, workers, equipment, productivity, how busy, debt and founding day per firm |
| `banks.csv` | each bank's cash, deposits, loans, equity, interest rate, new lending, write-offs and defaults |
| `news.csv` | every news story: day, kind, town, nation and text |
| `trades.csv` | every trader purchase, sale and move |
| `traders.csv` | trader position, cash, cargo and transport fuel in the tank per day |
| `events.csv` | every event that fired and what it changed |
| `conservation.csv` | total money against money issued, and goods checks, per day |

![Econoline report for the easy-money scenario: headlines, firms and inequality](docs/report-screenshot.png)

## How it works

Each day runs in a fixed order:

1. scheduled events
2. public service
3. firms plan production
4. labour is shared out
5. production, raw materials first
6. traders buy, travel and sell
7. households buy needs (or substitutes), then services, then wants
8. perishables spoil
9. markets update their targets
10. banks collect interest and repayments; equipment wears out
11. paydays: firms invest, borrow or repay, then dividends; savings deposits and withdrawals; rebates and grants
12. every review period: wage review, firms grow, shrink, close or open, births, deaths, migration and mobility
13. conservation check

- **Markets:** each town has a merchant till that holds stock and cash. It prices goods from stock against a target that follows recent sales.
- **Firms:** each firm runs one recipe and plans `min(demand, profit, funds, capacity, inputs)` batches. It hires from the town's workforce, buys inputs, pays wages and sells its output. Profit above a reserve goes to its owners every payday; when short, the owners top it up.
- **Firm lifecycle:** busy, profitable firms hire more; idle ones shed workers; long losses close a firm, and missed loan payments bankrupt it. Where a good is short and profitable, the town's richest class founds a new firm, often with a bank loan.
- **Capital:** equipment (any good you choose) raises a firm's output by up to half and wears out, so firms keep buying it.
- **Banks:** households deposit spare cash and draw on it when short; banks lend to creditworthy firms at the policy rate plus a spread, and write off what bankrupt firms cannot repay.
- **Households:** each class buys its essential needs per head (switching to substitutes when cheaper or when the shelf is bare), keeps a savings buffer, then spends the rest on local services (real labour) and comforts, the rich tilting towards luxuries.
- **Labour:** each town has one wage, reviewed from vacancies and unemployment and never below the minimum wage.
- **Government:** towns collect income and sales tax, hire public-service workers and rebate their surplus. Nations take a tax share, charge tariffs on imports from other nations and grant their surplus to towns per head.
- **People:** births fall and deaths rise when needs go unmet.
  - People migrate along routes to the same class in a town with clearly better prospects (income against the cost of their needs).
  - Crossing a border needs both nations' borders open and twice the gap.
  - Within a town, people rise to the class above when they are nearly as rich as it.
  - Movers always take their share of the money with them.

The details and formulas are in [docs/design.md](docs/design.md).

## Sample worlds

**v0.4 (RLife, in development).** See [samples/README.md](samples/README.md).

- **`samples/oil-shock-1973`** (the default): the 1973 embargo on a scaled-down oil importer (Westland, 25,500 people, most of its oil home-grown from a finite reserve, the rest shipped from Sunreach at a posted price). Oil has no substitute for driving, farm machinery, boats, lorries and tankers. Scenarios: embargo, embargo with price controls and rationing, and price rise only. Averaged over six seeds, the baseline holds steady (oil about 140–160, CPI within about 5% of its start) and the embargo raises the oil price about 1.4 times by early 1974, 2.7 times by the end of 1974 and 3.5 times by the end of 1975, as domestic wells take 18 months to add capacity and the posted price stays high. Unemployment rises by under a point. The CPI effect is about 3%: oil is a small share of the basket, so it is lost in seed-to-seed noise. That is weaker than 1974 (about 11%), so treat these as work-in-progress results, not a replication.
- **`samples/five-nations`**: a 16-town, 64,500-person sandbox with roads and sea lanes, one oil-rich nation, and oil-shock, drought and trade-war scenarios. 1080 days take about 6 minutes.

**v0.3 samples**, kept as they were:

**`samples/two-nations`**:

- The **Valley Compact** has a farming town (Fairfield), a mining and smithing town (Ironridge) and a weaving trade hub (Crossway).
- The **Highland League** has a fishing port (Saltmere) and a peat-and-wool town (Stonegate). Its people also need peat to keep warm.
- Each town has three classes. It starts with 33 firms, 10 goods (food, fish and ale spoil; tools are the equipment good) and 9 traders, two border crossings with tariffs, and a bank in each nation.

A 365-day run takes about half a second:

```
money conserved: yes   goods conserved: yes
total money: 471,700.00   trader trips: 1452
Fairfield      employment 100.0%   wage 10.62/h   cash/head 99.75   unmet needs 0.0%
Ironridge      employment 100.0%   wage 5.98/h   cash/head 95.80   unmet needs 0.0%
Crossway       employment  47.4%   wage 3.00/h   cash/head 36.80   unmet needs 1.9%
Saltmere       employment  74.8%   wage 3.00/h   cash/head 41.93   unmet needs 0.0%
Stonegate      employment  70.9%   wage 6.89/h   cash/head 79.93   unmet needs 0.0%
```

**`samples/three-towns`** is the smaller one-nation world: the three Valley towns on their own.

## Project layout and contributing

```
src/Econoline        the library: World, Ledger, markets, firms, households, traders, population, banks, events, Report
src/Econoline.Cli    the econoline command and the Studio (a small local web server and page)
tests/               xUnit tests: conservation, determinism, nations, population, firms, banks, spoilage, scenarios, validation, CLI, Studio
samples/             oil-shock-1973 and five-nations (v0.4), riverland, two-nations and three-towns (v0.3), with their scenarios
docs/                design notes and the world format reference
```

Build and test with `dotnet build` and `dotnet test`. Issues, ideas and pull requests are welcome. Please keep the core deterministic, keep money conserved (new flows go through the `Ledger`), and add a test for new behaviour.

## Roadmap

- **v0.1:** the conserved-money engine, markets, firms, classes, traders, events, CLI and HTML report.
- **v0.2:** the Studio, nations, tariffs, layered needs, population, migration, social mobility, daily paydays and six lesson scenarios. See [CHANGELOG.md](CHANGELOG.md).
- **v0.3:** firm entry, growth and bankruptcy, capital and technology, banks and credit, spoilage, substitutes and luxuries, a news feed, inequality (Gini) and two new lessons.
- **Later:** housing and land, exchange rates between nations, household borrowing, and Unity and NuGet packages.

## License

MIT, see [LICENSE](LICENSE).
