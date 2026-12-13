# Econoline

**An economy you can open up and watch: a small, deterministic simulation where every coin has an owner.**

Econoline simulates nations of towns full of people from different social strata (labourers, artisans, proprietors, or any you define). They work in firms, earn wages, pay taxes, buy food and comforts from a town market, save, and spend. Traders carry goods between towns. Each day, money flows from households to markets, on to firms, back to workers as wages, up to treasuries as taxes and back down as public wages and rebates. Nothing is faked: no money appears or vanishes outside a logged channel, and no job exists without real work behind it.

It is a C# library (no dependencies, `net8.0`, plain C# 9), a command-line runner, a self-contained HTML report, and **Econoline Studio**: a local, offline web page with a slider for every lever and ready-made lesson scenarios you can drop in on any day.

![Econoline report: the drought scenario, Fairfield](docs/report-screenshot.jpg)

## What you can use it for

| You are... | Use Econoline to... |
|---|---|
| **A game developer** | Give your game a living economy: prices that respond to scarcity, towns that boom and bust, NPC strata with real budgets, traders that move goods, and player buy/sell that moves real money. Drop the library into Unity, Godot (C#), MonoGame or a server and call `world.StepDay()`. |
| **A student or teacher** | See economics happen instead of reading about it. Change one number (a tax rate, a harvest, the wage floor) and watch inflation, unemployment, trade imbalances, inequality between strata, and fiscal policy play out over a simulated year. Everything is in plain JSON and CSV. |
| **A designer, modder or tinkerer** | Just mess around: edit the JSON, run, open `report.html`. Build a famine, a gold rush, a trade embargo, a welfare state. |
| **A researcher or analyst** | Run reproducible what-if experiments with an agent-style model that conserves money and goods exactly. Same input and seed always give the same result, so runs can be compared and shared. |

### Dynamics it shows

- **Supply and demand:** each market prices goods from stock against a moving target. Shortages raise prices; gluts lower them.
- **Inflation and deflation:** reference prices drift when shortages or gluts persist, and wages follow vacancies and unemployment.
- **The circular flow of income:** households → markets → firms → wages, dividends and taxes → households.
- **Inequality between strata:** profits go to owners, wages to workers; you can watch wealth concentrate or spread.
- **Fiscal policy:** income and sales tax, public-service jobs, rebates to residents, a national treasury that redistributes between towns.
- **Nations and tariffs:** several nations, each with its own treasury, tariff, border policy and needs (a cold country also needs fuel). Tariffs make imports dearer and fill the treasury.
- **Population, migration and social mobility:** births and deaths respond to hardship, people migrate towards better prospects (unless borders are closed), and families rise or fall between strata as their wealth changes.
- **Trade and comparative advantage:** traders buy where goods are cheap and sell where they are dear, but only when the spread beats the cost of hauling.
- **Shocks and scenarios:** schedule droughts, money printing, tariff wars, minimum wages, plagues, famines, border closures and blocked trade routes, then compare the outcome with the baseline.

## Quickstart (30 seconds)

You need the [.NET 8 SDK or newer](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/gilbsthecrush/Econoline.git
cd Econoline
dotnet run --project src/Econoline.Cli -- studio
```

Your browser opens **Econoline Studio** at `http://localhost:5170`. It runs on your computer only and needs no internet.

![Econoline Studio with the Levers dropdown open](docs/studio-screenshot.png)

- **Levers ▾** opens a panel with a slider for every important number: global settings, each nation, each town, each stratum, firm, good, recipe, need, route and trader. Every change re-runs the year and redraws the charts. Use the filter box to find a lever ("tax", "Saltmere", "grain").
- **Scenarios ▾** lists ready-made lessons. Pick a start day and click *Add to this run*; add several, remove any.
- **More ▾** pins a run as a baseline (the next runs are compared with it), saves your edited `world.json`, loads another world file, and downloads the HTML report.

Prefer the command line? Run a year and get CSVs plus an offline report:

```bash
dotnet run --project src/Econoline.Cli -- run samples/two-nations/world.json --out out
dotnet run --project src/Econoline.Cli -- run samples/two-nations/world.json --scenario samples/two-nations/scenarios/famine.json --out out-famine
```

Compare `out/report.html` and `out-famine/report.html`: Highland food prices jump by half, hunger appears, deaths rise, and people migrate to the Valley.

## How to use it

### 1. Play with the sample world (no code)

1. Open the Studio (see Quickstart) and move some levers, or run the sample and open the report.
2. Open `samples/two-nations/world.json` in any text editor. It is commented. (`samples/three-towns` is a smaller one-nation world.)
3. Change something and run again. Ideas:
   - Double a town's `incomeTaxBp` and watch the treasury, public service and household cash.
   - Set `"maxWorkers"` of a farm to a small number and watch food prices and imports.
   - Give the proprietors far more `cash` and see where the money goes.
   - Add a fourth town and a route to it.
4. Check your file at any time with `econoline validate world.json`. It lists every problem with its location.

Start your own world from a sample with `econoline new my-world` (add `--sample three-towns` for the smaller one), then `econoline studio my-world/world.json`.

### 2. Run scenarios (shocks and policies)

A scenario is a small JSON file with a list of events, layered onto any world with `--scenario` (or added from the Studio's Scenarios menu). `--scenario-start DAY` moves it so its first event lands on that day.

Bundled lessons for `samples/two-nations` (each file explains what to watch):

| Scenario | What it teaches |
|---|---|
| `money-printing` | three handouts of new money: prices and wages rise, real output barely moves |
| `tariff-war` | a tariff and a retaliation: cross-border trade falls, import prices rise, treasuries collect tariffs |
| `minimum-wage` | a high and a moderate wage floor in two towns: employment, wages and migration react |
| `famine` | the fishing season fails: food prices spike, hunger, deaths, migration to the neighbour |
| `plague` | a sudden loss of people: labour becomes scarce, wages and survivors' wealth per head rise |
| `border-closure` | the famine again, but the neighbour shuts its border: people are trapped, goods still flow |

A scenario file looks like this:

```json
{
  "name": "Drought",
  "events": [
    { "day": 120, "type": "yield", "recipe": "grow-grain", "bp": 3500, "days": 60, "label": "Drought" },
    { "day": 150, "type": "stimulus", "amount": 3000, "label": "Relief payment" }
  ]
}
```

Event types: `yield` (harvests, blights, booms), `tax`, `stimulus` (new money per head, logged), `closeRoute` (embargo, flood, war), `minWage`, `wage`, `publicService`, `population` (plague, baby boom), `tariff` and `borders`. Events can also live in the world file under `"events"`. See [docs/world-format.md](docs/world-format.md#events).

### 3. Use it as your game's economy

Reference the library (copy `src/Econoline` into your project, or reference the built `Econoline.dll`), then drive it from your game loop:

```csharp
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
    Console.WriteLine($"{stratum.Name}: {world.Money(stratum.CashPerHead)} per head");

// the player trades with real money and real goods
TradeReceipt r = world.Buy("fairfield", "grain", 20, player);
world.Sell("crossway", "grain", r.Quantity, player);

// world events from gameplay
world.ApplyEvent(new EventDefinition { Type = "closeRoute", From = "fairfield", To = "crossway", Days = 10 });

// for UIs and saves
DaySnapshot snap = world.Snapshot();
string hash = world.StateHash(); // identical across machines for the same inputs
```

Tips for games:

- **Time:** one `StepDay()` is one day. Call it on a timer, at sleep, or when the player travels.
- **Money units:** all money is `long` minor units (100 = 1 credit). Use `world.Money(x)` to format.
- **Player wealth:** `OpenHolder` issues the starting cash. Afterwards, the player only gains money by selling to markets or being paid with `world.Pay(...)` from a real account (for example, a town treasury paying a quest reward).
- **Strata:** each household cohort is one social class with its own population, workforce, wallet, needs and taste for luxuries. List them poorest first; people move between neighbouring strata as their wealth changes. Add as many as you like per town.
- **Nations:** group towns into nations with `"nations"` and each town's `"nation"`. Each nation sets its tax share, tariff, border policy and default needs and wants. Read them with `world.Nations` and `town.Nation`.
- **Population:** births, deaths, migration and mobility run each review period; switch them off with `"populationDynamics": false` if your game manages people itself.
- **Determinism:** the same JSON, seed and sequence of calls always produce the same state, which is handy for lockstep multiplayer, replays and tests.
- **Engines:** the core is plain C# 9 with no dependencies beyond `System.Text.Json`, so it compiles in Unity and Godot. (A Unity package and NuGet release are planned.)

### 4. Analyse the output

`econoline run` writes one CSV per topic, one row per day (and per town, good, stratum, firm or trader). Load them in a spreadsheet, Python/pandas, R or Excel:

| File | Contents |
|---|---|
| `prices.csv` | retail, wholesale and bid price of every good in every town |
| `stock.csv` | market stock, target, units sold and bought |
| `employment.csv` | employment and public-service staffing |
| `wages.csv` | wage per hour per town |
| `households.csv` | population, cash, income, spending, unmet needs, births, deaths, migration and mobility per stratum |
| `treasury.csv` | town treasury, taxes, public payroll, market cash |
| `nations.csv` | national treasury, population, tariff, border policy, tariffs collected |
| `events.csv` | every event that fired and what it changed |
| `firms.csv` | batches, output, minutes worked, revenue, cost, cash per firm |
| `trades.csv` | every trader purchase, sale and move |
| `traders.csv` | trader position, cash and cargo per day |
| `conservation.csv` | total money vs issued, and goods checks, per day |

## CLI reference

```
econoline studio [world.json] [--port N] [--no-open]
econoline run <world.json> [--days N] [--seed S] [--out DIR] [--scenario FILE [--scenario-start DAY]]
econoline validate <world.json>
econoline new <dir> [--sample two-nations|three-towns]
```

`--scenario` may be repeated. The Studio also lists scenario files from a `scenarios` folder next to the world file you open.

From a clone, use `dotnet run --project src/Econoline.Cli -- <command>`. To install it as a command: `dotnet pack src/Econoline.Cli -o nupkg` then `dotnet tool install -g Econoline.Cli --add-source nupkg`.

## How it works (in one minute)

Each day runs in a fixed order: events → public service → firm plans → labour shared out → production (raw materials first) → traders → households buy needs, then services and wants → markets review targets → daily dividends, rebates and grants → periodic wage review, births, deaths, migration and mobility → conservation check. Details: [docs/design.md](docs/design.md).

- **Markets:** a merchant till per town holds stock and cash. Prices come from stock against a target that follows recent sales.
- **Firms:** plan `min(demand, profit, funds, capacity, inputs)` batches, hire from the town's workforce, buy inputs, pay wages, sell output, and pay profit above a reserve to their owners every payday (or get topped up by them when short).
- **Households:** buy an essential basket per head, keep a savings buffer, then spend a discretionary envelope on local services (real labour) and luxuries.
- **Labour:** one wage per town, reviewed weekly from vacancies and unemployment.
- **Government:** income and sales tax, public-service workers, rebates of surplus, and nations that take a tax share, charge tariffs on imports from other nations and redistribute per head.
- **People:** births fall and deaths rise when needs go unmet; people migrate along routes to the same stratum in a town with clearly better prospects (income against the cost of their needs), and cross a border only when both nations' borders are open and the gap is twice as large.

## World file at a glance

```jsonc
{
  "name": "My world", "seed": 1,
  "goods":   [ { "id": "grain", "basePrice": 300 } ],
  "recipes": [ { "id": "grow-grain", "outputs": { "grain": 20 }, "minutes": 480 } ],
  "needs":   [ { "good": "food", "perHeadMilli": 1000 } ],
  "wants":   [ { "good": "ale", "weight": 4 } ],
  "nations": [ { "id": "valley", "name": "Valley Compact", "taxShareBp": 1500, "tariffBp": 500, "openBorders": true } ],
  "towns": [ {
      "id": "fairfield", "nation": "valley", "wage": 600, "incomeTaxBp": 1000, "salesTaxBp": 500, "treasury": 400000,
      "market":     { "cash": 1500000, "owner": "proprietors", "stock": { "grain": 2400 } },
      "households": [ { "id": "labourers", "population": 300, "workforce": 170, "cash": 2400000 } ],
      "firms":      [ { "id": "farm", "recipe": "grow-grain", "maxWorkers": 30, "cash": 300000, "owner": "proprietors" } ]
  } ],
  "routes":  [ { "from": "fairfield", "to": "crossway", "distanceKm": 60 } ],
  "traders": [ { "id": "barge", "home": "fairfield", "cash": 300000, "capacity": 600, "owner": "fairfield:proprietors" } ],
  "events":  [ { "day": 120, "type": "yield", "recipe": "grow-grain", "bp": 3500, "days": 60 } ]
}
```

Every field is documented in [docs/world-format.md](docs/world-format.md).

## Sample results

`samples/two-nations` has two nations. The **Valley Compact** has a farming town (Fairfield), a mining and smithing town (Ironridge) and a weaving trade hub (Crossway). The **Highland League** has a fishing port (Saltmere) and a peat-and-wool town (Stonegate), whose people also need peat to keep warm. Each town has three strata. There are 33 firms and 10 goods, and two border crossings with tariffs. A 365-day run takes about half a second:

```
money conserved: yes   goods conserved: yes
total money: 459,700.00   trader trips: 1212
Fairfield      employment 100.0%   wage 7.10/h   cash/head 120.77   unmet needs 0.0%
Ironridge      employment  81.0%   wage 8.17/h   cash/head 133.99   unmet needs 0.0%
Crossway       employment  78.2%   wage 3.83/h   cash/head 85.40   unmet needs 0.0%
Saltmere       employment  73.2%   wage 3.00/h   cash/head 31.50   unmet needs 0.0%
Stonegate      employment  92.2%   wage 3.82/h   cash/head 103.18   unmet needs 0.0%
```

## Project layout

```
src/Econoline        the library (World, Ledger, markets, firms, households, traders, events, Report)
src/Econoline.Cli    the econoline command and the Studio (local web server + page)
tests/               xUnit tests (conservation, determinism, nations, population, scenarios, validation, CLI, Studio)
samples/two-nations  the flagship world and its lesson scenarios
samples/three-towns  a smaller one-nation world
docs/                design notes and the world format reference
```

Build and test: `dotnet build` and `dotnet test`.

## Status and roadmap

v0.2 added the Studio, nations, tariffs, layered needs, population, migration, social mobility and lesson scenarios (see [CHANGELOG.md](CHANGELOG.md)). Planned next: credit and banks (v0.3), then firm entry and exit, housing, and Unity and NuGet packages. Ideas and pull requests are welcome.

## License

MIT, see [LICENSE](LICENSE).
