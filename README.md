# Econoline

**An economy you can open up and watch: a small, deterministic simulation where every coin has an owner.**

Econoline simulates towns full of people from different social strata (labourers, artisans, proprietors, or any you define). They work in firms, earn wages, pay taxes, buy food and comforts from a town market, save, and spend. Traders carry goods between towns. Each day, money flows from households to markets, on to firms, back to workers as wages, up to treasuries as taxes and back down as public wages and rebates. Nothing is faked: no money appears or vanishes outside a logged channel, and no job exists without real work behind it.

It is a C# library (no dependencies, `net8.0`, plain C# 9), a command-line runner, and a self-contained HTML report.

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
- **Trade and comparative advantage:** traders buy where goods are cheap and sell where they are dear, but only when the spread beats the cost of hauling.
- **Shocks and scenarios:** schedule droughts, stimulus payments, tax changes, minimum wages and blocked trade routes, then compare the outcome with the baseline.

## Quickstart (30 seconds)

You need the [.NET 8 SDK or newer](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/gilbsthecrush/Econoline.git
cd Econoline
dotnet run --project src/Econoline.Cli -- run samples/three-towns/world.json --days 365 --out out
```

Open `out/report.html` in any browser (works offline). The same folder holds the CSVs.

Try a shock:

```bash
dotnet run --project src/Econoline.Cli -- run samples/three-towns/world.json --scenario samples/three-towns/scenarios/drought.json --out out-drought
```

Compare `out/report.html` and `out-drought/report.html`: food prices double during the drought, trade reroutes, and the relief payment shows up as a step in total money.

## How to use it

### 1. Play with the sample world (no code)

1. Run the sample (see Quickstart) and open the report.
2. Open `samples/three-towns/world.json` in any text editor. It is commented.
3. Change something and run again. Ideas:
   - Double a town's `incomeTaxBp` and watch the treasury, public service and household cash.
   - Set `"maxWorkers"` of a farm to a small number and watch food prices and imports.
   - Give the proprietors far more `cash` and see where the money goes.
   - Add a fourth town and a route to it.
4. Check your file at any time with `econoline validate world.json`. It lists every problem with its location.

Start your own world from the sample with `econoline new my-world`.

### 2. Run scenarios (shocks and policies)

A scenario is a small JSON file with a list of events, layered onto any world with `--scenario`:

```json
{
  "name": "Drought",
  "events": [
    { "day": 120, "type": "yield", "recipe": "grow-grain", "bp": 3500, "days": 60, "label": "Drought" },
    { "day": 150, "type": "stimulus", "amount": 3000, "label": "Relief payment" }
  ]
}
```

Event types: `yield` (harvests, blights, booms), `tax`, `stimulus` (new money per head, logged), `closeRoute` (embargo, flood, war), `minWage`, `wage`, `publicService`. Events can also live in the world file under `"events"`. See [docs/world-format.md](docs/world-format.md#events).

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
- **Strata:** each household cohort is one social class with its own population, workforce, wallet and taste for luxuries. Add as many as you like per town.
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
| `households.csv` | cash, income, spending, unmet needs per stratum |
| `treasury.csv` | town treasury, taxes, public payroll, market cash, national treasury |
| `firms.csv` | batches, output, minutes worked, revenue, cost, cash per firm |
| `trades.csv` | every trader purchase, sale and move |
| `traders.csv` | trader position, cash and cargo per day |
| `conservation.csv` | total money vs issued, and goods checks, per day |

## CLI reference

```
econoline run <world.json> [--days N] [--seed S] [--out DIR] [--scenario FILE]
econoline validate <world.json>
econoline new <dir>
```

From a clone, use `dotnet run --project src/Econoline.Cli -- <command>`. To install it as a command: `dotnet pack src/Econoline.Cli -o nupkg` then `dotnet tool install -g Econoline.Cli --add-source nupkg`.

## How it works (in one minute)

Each day runs in a fixed order: events → public service → firm plans → labour shared out → production (raw materials first) → traders → households buy needs, then services and wants → markets review targets → weekly wage review, dividends, investment, rebates and grants → conservation check. Details: [docs/design.md](docs/design.md).

- **Markets:** a merchant till per town holds stock and cash. Prices come from stock against a target that follows recent sales.
- **Firms:** plan `min(demand, profit, funds, capacity, inputs)` batches, hire from the town's workforce, buy inputs, pay wages, sell output, and pay profit above a reserve to their owners each week (or get topped up by them when short).
- **Households:** buy an essential basket per head, keep a savings buffer, then spend a discretionary envelope on local services (real labour) and luxuries.
- **Labour:** one wage per town, reviewed weekly from vacancies and unemployment.
- **Government:** income and sales tax, public-service workers, rebates of surplus, and an optional nation that redistributes per head.

## World file at a glance

```jsonc
{
  "name": "My world", "seed": 1,
  "goods":   [ { "id": "grain", "basePrice": 300 } ],
  "recipes": [ { "id": "grow-grain", "outputs": { "grain": 20 }, "minutes": 480 } ],
  "needs":   [ { "good": "food", "perHeadMilli": 1000 } ],
  "wants":   [ { "good": "ale", "weight": 4 } ],
  "towns": [ {
      "id": "fairfield", "wage": 600, "incomeTaxBp": 1000, "salesTaxBp": 500, "treasury": 400000,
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

`samples/three-towns` is a farming town (Fairfield), a mining and smithing town (Ironridge) and a weaving trade hub (Crossway), each with three strata, 7 firms and 8 goods. A 365-day run takes about 0.3 seconds:

```
money conserved: yes   goods conserved: yes
total money: 310,800.00   trader trips: 704
Fairfield      employment  96.3%   wage 4.08/h   cash/head 123.75   unmet needs 0.0%
Ironridge      employment  75.5%   wage 4.41/h   cash/head 112.65   unmet needs 0.0%
Crossway       employment 100.0%   wage 3.00/h   cash/head 118.11   unmet needs 0.0%
```

## Project layout

```
src/Econoline        the library (World, Ledger, markets, firms, households, traders, events, Report)
src/Econoline.Cli    the econoline command
tests/               xUnit tests (conservation, determinism, trades, validation, CLI)
samples/three-towns  the demo world and scenarios
docs/                design notes and the world format reference
```

Build and test: `dotnet build` and `dotnet test`.

## Status and roadmap

v0.1 is deliberately small. Not yet included: population growth and migration, credit and banks, firm entry and exit, housing, a Unity editor window, UPM and NuGet packages. Ideas and pull requests are welcome.

## License

MIT, see [LICENSE](LICENSE).
