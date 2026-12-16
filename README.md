# Econoline

**A society you can open up and watch: an agent-based economy where every person, family and firm makes its own choices, and every coin has an owner.**

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![.NET 8+](https://img.shields.io/badge/.NET-8%2B-512bd4.svg)
![C# 9](https://img.shields.io/badge/C%23-9-239120.svg)
![Version 0.5](https://img.shields.io/badge/version-0.5-orange.svg)

> **Status:** this is v0.5. It adds a war system to v0.4 **RLife**, the agent-based engine. The engine runs, conserves money and goods exactly and passes its tests. Its results are still being checked against history, so treat them as work in progress (see [How close is it to reality?](#how-close-is-it-to-reality)). Releases before v0.4 had a simpler stratum-based engine.

## Contents

- [What RLife is](#what-rlife-is)
- [Who it is for](#who-it-is-for)
- [What it simulates](#what-it-simulates)
- [How close is it to reality?](#how-close-is-it-to-reality)
- [Quickstart](#quickstart)
- [Using the Studio](#using-the-studio)
- [Scenarios and events](#scenarios-and-events)
- [Building your own world](#building-your-own-world)
- [Using it in a game](#using-it-in-a-game)
- [Command line and output](#command-line-and-output)
- [How a day runs](#how-a-day-runs)
- [Sample worlds](#sample-worlds)
- [Limits](#limits)
- [Project layout and contributing](#project-layout-and-contributing)
- [Roadmap](#roadmap)

## What RLife is

RLife is a **what-if laboratory for real socioeconomics**. A world holds thousands of individual people in families, living in towns that belong to nations. They work, shop, save, borrow, start businesses, go bust, have children, inherit, retire and move. Nobody tells the simulation what the wage should be, how many firms a town needs, or when a boom ends. Prices, jobs, firms, inequality, cycles and crises **emerge** from many small decisions made with limited money and limited information.

The goals:

- **Realistic, not artificially stable.** When a shock hits, the economy should react the way real ones do, including slumps, shortages, queues, bankruptcies and stagflation. There are no hidden clamps that keep things calm. Every limit in the model has a real-world basis: a physical limit (hours, stock, money, build time) or a documented human habit.
- **No outcome rules.** No threshold says "open a firm when stock is 80% short". Firms open because a family sees a gap and can fund it; they close because they run out of money.
- **Exactly conserved.** Money only enters or leaves through logged channels (banks lending, loans repaid, scheduled stimulus). Goods are produced, moved and consumed, never conjured. Every day is checked.
- **Deterministic.** Integer money, a seeded random generator and a fixed order. The same world, seed and events always give the same run, on any machine and with any number of processor cores.
- **Inspectable.** Each decision is a few lines of plain C#, described in one sentence in [docs/rlife-design.md](docs/rlife-design.md#7a-mechanisms-that-keep-slumps-and-shortages-realistic-built), with the real-world pattern it is based on.
- **Honest about uncertainty.** Results differ from seed to seed, as real history could have. Compare a policy with a baseline on the same seeds, and run many seeds at once (`--runs`, or **Runs** in the Studio) to see the likely range before drawing a conclusion. RLife is not a forecasting tool.

Econoline comes in four parts:

- **A C# library**: no dependencies beyond `System.Text.Json`, targets `net8.0`, plain C# 9, so it also runs in Unity, Godot, MonoGame or on a server.
- **Econoline Studio**: a page in your browser with a slider for every lever, scenarios you can add on any day, nations and towns you can add or remove by population alone, and charts that compare whole nations. It runs on your own computer and needs no internet.
- **A command-line tool**: runs a world and writes CSVs.
- **A self-contained HTML report** of every run, which works offline.

![Econoline Studio with the Levers dropdown open](docs/studio-screenshot.png)

## Who it is for

| You are... | Example question |
|---|---|
| **A student or teacher** | "If oil quadruples in price, who loses first, and why do prices and unemployment rise together?" |
| **A local council or NGO** | "What happens to jobs and prices if the factory closes, or if we pay a higher benefit?" |
| **A small business or co-op** | "Is there room for another bakery here, and what happens to prices if we open?" |
| **A researcher or analyst** | "How sensitive is inequality to credit access, or a recession to how sticky wages are?" |
| **A game maker** | "I want a believable living economy that reacts to the player." Call `world.StepDay()` from your game loop. |
| **A tinkerer** | Build a famine, a gold rush, a trade war, a welfare state, or a world of your own in plain JSON. |

## What it simulates

**People and families**

- Each person has an age, a family, a town, skills that grow with experience, a reservation wage and personal traits (patience, risk appetite, price sensitivity, mobility, how fast they adapt, entrepreneurial drive). No two agents are alike.
- Families share one wallet and one bank deposit. They buy essential needs first (switching to substitutes when the staple runs out or costs too much), keep a savings buffer, then spend on comforts, the rich tilting towards luxuries.
- Children go to school (a fee in some towns), adults pair up and leave home, people retire on a pension, die, and leave their wealth to heirs.
- People migrate to towns with better prospects, across borders only when both nations allow it.

**Work and pay**

- There is no town-wide wage. Firms post vacancies and wage offers; the unemployed apply and lower their reservation wage week by week; employed people sometimes switch jobs.
- Firms bid up pay only while another worker still earns them more than they cost, hoard labour in a dip, and lay off fast only when cash runs out.
- Pay follows local inflation at firms that can afford it, and offers to new staff drift down in a slack market.
- Long-unemployed adults can start one-person businesses.

**Firms, shops and production**

- Each firm runs a recipe (inputs, outputs, minutes of work), posts its own prices, smooths production against its stock, and passes dearer costs on to its prices.
- Shops are firms too: they buy wholesale and sell at the going price.
- Families with savings found firms where a good is visibly short and profitable, often with a bank loan. Firms fail when they cannot pay, and a viable failing firm is sold to a new owner instead of closing.
- Mines and wells draw on finite or regrowing deposits, run at capacity and store their output. New capacity takes months to build (`buildDays`); shut-in wells can be reopened quickly.
- Equipment raises output and wears out; technology can improve over time.

**Money, banks and government**

- Each nation can have a bank that takes deposits, prices each loan from the borrower's record, and writes off what failed firms cannot repay. Bank runs can happen.
- Towns collect income and sales tax and pay public-service wages, unemployment benefit, pensions and family support. Towns in a slump borrow and repay in good times.
- Nations take a share of taxes, charge tariffs, open or close borders, set a policy interest rate, and can cap prices, ration goods or tax exports.

**Trade and transport**

- Hauliers and shipping lines buy where goods are cheap and sell where they are dear, but only when the price gap beats haulage, fuel, spoilage and tariffs.
- Lorries keep to roads and ships to sea lanes. With a transport fuel set (oil, say), every vehicle burns it by the kilometre, fills up before loading, and never sets out without fuel to come home. No fuel means no trade: there is no substitute for oil in a lorry.
- Carriers start up when freight pays and wind up when idle or broke.

**Nature and shocks**

- Harvests vary with persistent weather and seasons; food and fish spoil.
- Random world events (drought, fire, epidemic, discovery, flood) are on by default and repeatable from the seed; they can be switched off.
- Scheduled events let you apply any shock or policy on any day (see [Scenarios and events](#scenarios-and-events)).

**Housing (optional, `"housing": {}`)**

- Families rent, buy with a mortgage, own outright, or go without a home. Landlords set rents by how full the town is; builders build when homes sell for more than they cost.
- Job losses and rate rises turn into late rent, evictions and repossessions. Towns can cap rents, tax property and build homes to let.

**Currencies (optional, `"currencies": {}`)**
- Each nation has its own money, or shares one. Rates follow what people buy and sell across the border.
- A country that imports more than it exports sees its money fall, until its goods are cheap enough to turn trade round.
- Banks chase cheap currencies and better interest. A fixed rate holds only as long as the central bank has reserves.

**Education and technology (optional, `"knowledge": {}`)**
- Schools are as good as their staffing. Young people go to college if it should pay and their family can carry it.
- Firms spend part of their profit on research. Better ways of working spread to competitors and along trade routes, and leave with staff who start up alone.

**Partners (optional, `"partners": {}`)**
- Families pool their savings to start or rescue businesses none could pay for alone, share the profit and leave their share to their children.

**Politics (optional, `"politics": {}`)**

- Families approve or disapprove of their government by what has happened to them, vote for the party that cares about their worries, and strike when they have had enough.
- Governments react: they change taxes, tariffs, benefits, services, rent caps or house building, answer a neighbour's tariff, sue for peace, and say why. You can also run a nation yourself.

**War (v0.5)**

- A nation can raise an army from its own people. Soldiers leave their jobs, are paid (the pay goes to their families) and are fed and armed by an army that buys in the nation's markets like any other buyer. Mobilising empties the labour market and pushes up prices; demobilising does the reverse.
- War is paid for by the treasury, then by taxes, war loans and bond drives, or by printing money. Each leaves a different mark: printing gives the most inflation and the least debt, and unpaid debts can end in default.
- Armies march, fight and besiege towns. Casualties follow the balance of strength and supplies; a cut supply line starves an army; beaten or hungry armies retreat and desert.
- Towns under siege lose stock, firms and people, and their families flee. A town can be raided, occupied (it pays tribute) or annexed. Borders between nations at war close, and a blockade makes smuggling a gamble.
- Peace can cede towns and set reparations. The war module stays inert until it is used. Design: [docs/war-design.md](docs/war-design.md).

## How close is it to reality?

RLife's benchmark is the **1973 oil shock** (design in [docs/rlife-design.md, section 10b](docs/rlife-design.md#10b-historical-replication-the-1973-oil-shock)). The `oil-shock-1973` sample is a scaled-down oil importer: Westland pumps most of its oil from a finite field and imports the rest from Sunreach at a posted price. Households spend about 6% of their budget on oil products, as in the US in 1973. On 16–17 October 1973 Sunreach raises its export price, embargoes Westland for five months, and then quadruples the price.

Current results, the median of 48 seeds, embargo run against the same seeds without it:

| Measure | 1973–75 in the United States | Westland in RLife |
|---|---|---|
| Oil price | crude about 4×; petrol about +40% in a year | retail oil 1.2× the baseline by early 1974, 2.2× by end-1974 and end-1975 |
| Consumer prices | about +11% in 1974 | about +7% above the baseline by end-1974 (8 in 10 seeds: −6% to +26%), +6% by end-1975 (−5% to +23%) |
| Unemployment | 4.8% to about 9% by May 1975 | about +1 point in the first half of 1975, gone by the end of the year; the baseline itself runs at about 8–9% |
| Domestic supply | near its peak, slow to respond | wells already at capacity; new wells take 18 months |

The direction of prices is right, but the rise is smaller than in 1974 and varies a lot with luck. The rise in unemployment comes at about the right time but is far too small, and the baseline rate is too high, so the model shows some of the inflation of the 1970s but little of the slump that came with it. (Earlier versions of this table used 6 and 12 seeds; those were too few, and some of their figures did not hold up.) Work continues.

## Quickstart

You need the [.NET 8 SDK or newer](https://dotnet.microsoft.com/download) (Windows, macOS or Linux).

```bash
git clone https://github.com/gilbsthecrush/Econoline.git
cd Econoline
dotnet run --project src/Econoline.Cli -- studio
```

Your browser opens Econoline Studio at `http://localhost:5170` with the 1973 oil-shock sample loaded. Keep the terminal open while you use it; press Enter there to stop it. To open another world, pass its file: `dotnet run --project src/Econoline.Cli -- studio samples/five-nations/world.json`.

RLife simulates every person, so runs take time: a year of the oil sample (about 35,500 people in three nations) takes around 30 seconds, and the full 1971–75 run about 2.5 minutes. The embargo starts on day 1,007, beyond the Studio's 1,095-day limit, so run the full history from the command line:

```bash
dotnet run --project src/Econoline.Cli -- run samples/oil-shock-1973/world.json --days 1800 --out out-base
dotnet run --project src/Econoline.Cli -- run samples/oil-shock-1973/world.json --days 1800 --scenario samples/oil-shock-1973/scenarios/1-embargo-1973.json --out out-embargo
```

Then open `out-embargo/report.html`.

## Using the Studio

Start it with `econoline studio` (or `econoline studio path/to/world.json` to open your own world). The page only talks to your own computer.

**The top bar**

- **World**: choose a sample, or your own file if you opened one.
- **Days**: how long to simulate (30 to 1,095).
- **Seed**: a different seed gives a different but equally plausible history (harvests, random events, who meets whom).
- **Runs**: repeat the run with 8, 24, 50 or 100 seeds at once. A **Likely range** section then shows, for the world and each nation, the typical (median) path and the band that 8 in 10 runs fall in. A difference smaller than the band can be luck. Many runs of a big world take a minute or more, so turn auto-run off first.
- **Run**: re-runs the simulation. With **Auto-run: on**, every change re-runs it by itself.

**Levers ▾**

This dropdown has a slider for every important number. Labels turn blue when a value differs from the loaded world, and **Reset all levers** undoes your changes. Type in the filter box to find a lever quickly ("tax", "wage", "oil").

| Group | What you can change |
|---|---|
| Global settings | pricing, wage and labour-market habits, saving and spending, firm entry and exit, construction and commodity storage, equipment and technology, banking and credit, transport fuel and haulage, demography and migration |
| Nations | tax share, tariff, borders, bank interest rate and capital, needs and wants |
| Towns | wage, minimum wage, taxes, benefits, pensions, public service, treasury, opening prices and stock |
| Strata (classes) | the templates people are generated from: population, workforce, savings, skill, appetite for comforts |
| Firms | number of firms, workers and cash |
| Goods, recipes | base prices and spoilage; production time, outputs, inputs, build time, deposits, seasons, randomness |
| Needs, wants, trade | daily needs per person, substitutes, spending weights, luxury tilt, route distances, carrier capacity, speed and cash |

**Nations & towns ▾**

This dropdown changes how many nations and towns the world has. Each nation is listed with its towns, their population and their number of firms.

- **Add town**: type a population (at least 100) and, if you like, a name. The Studio copies the nation's town closest in size and scales it: the classes keep their shares of people, workers and savings a head, and the firms, opening market stock and treasury grow with the population. Wage and policies are copied as they are. The new town gets roads to the nation's two largest towns, its own carriers and, if it copied a port, the same sea lane.
- **Add a nation**: give a name and the towns' populations, separated by commas (`Westport=8000, 3000`). The nation copies the tax share, tariff, borders, bank rate and army of the nation chosen under **Copy policies from**. Its treasury, reserve and bank capital scale with its population. Its first town is joined by road to the largest town elsewhere.
- **×** removes a town or a nation, with its roads, carriers and the events aimed at it. An army based there moves to its nation's first town, and a bank owned from there passes to the nation's largest town. A nation that loses its last town goes too.

Everything that was filled in can then be changed under **Levers**. **Save world.json** keeps the new shape. From C#, `WorldGenerator.AddTown`, `AddNation`, `RemoveTown` and `RemoveNation` do the same.

**Scenarios ▾**

This dropdown lists the scenarios for the loaded world. Choose one, set **Start on day**, and click **Add to this run**. You can stack several and remove any event with **×** under *Active events*. Each event appears as a dashed line on every chart. If you opened your own world, the Studio also lists the files in a `scenarios` folder next to it.

**More ▾**

- **Pin this run as baseline**: later runs show a comparison table against it, including each nation's unemployment, inflation, output per head and public debt. Pin a normal run, then add a shock.
- **Save world.json**: keeps your slider changes as a file.
- **Load a world file**: opens a world you saved earlier.
- **Download report.html**: a standalone report you can share.

**Reading the page**

- **Tiles** at the top: whether money and goods were conserved, total money, output, population, trader trips, employment, the share of essential needs met, firms in business (opened and closed) and wealth inequality (Gini).
- **Jump to** (with two or more nations): a bar that stays at the top as you scroll.
- **Nations compared** (with two or more nations): a scorecard with one row per nation, showing the final value, the change since day 1 and a trend line for unemployment, inflation, consumer prices, wage, output per head, savings per head, unmet needs, public debt, firms and inequality. The best nation on each measure is green and the worst red (for inflation, best means closest to 2%). Below it, one chart per measure has one line per nation. Click a nation's button to hide or show it.
- **Headlines**: the latest news (new firms, closures, bankruptcies, hunger, bank runs, policy changes), with every story one click away.
- **World** charts: money, output, trade, population per nation, tariff revenue, inequality and the number of firms.
- **One section per nation**: its bank and a table of its towns.
- **One section per town**, folded away when there are more than three towns: unemployment and inflation, prices, employment, pay, cash per head and population per class, the treasury, unmet needs and firms. *Final-day tables* list prices, every firm and the demography of each class.

### Playing live

Click **Live** next to the Studio's name to play the loaded world day by day. **Play** runs it at four speeds, and the space key pauses. The map shows towns, roads, sea lanes, lorries, ships and armies; click a town to see its numbers and charts. The *News* tab says what happened and why, *Act* orders a policy or a shock that takes effect the next day, and *People* follows one person's life. **Open as report** repeats the same days and orders exactly and shows the full report.

## Scenarios and events

A scenario is a small JSON file of scheduled events, layered on top of a world. From the command line, `--scenario FILE` adds one (it may be repeated), and `--scenario-start DAY` moves it so its first event lands on that day.

```json
{
  "name": "1973 embargo and price rise",
  "events": [
    { "day": 1006, "type": "exportPrice", "good": "oil", "nation": "sunreach", "amount": 180, "label": "Export price raised 70%" },
    { "day": 1007, "type": "embargo", "from": "sunreach", "to": "westland", "days": 152, "label": "Oil embargo" },
    { "day": 1081, "type": "exportPrice", "good": "oil", "nation": "sunreach", "amount": 420, "label": "Export price nearly four times 1972" }
  ]
}
```

**Event types:**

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
| `randomEvents` | switches random world events on or off |
| `mobilize`, `demobilize` | calls up a share of a nation's workforce, or sends it home |
| `war`, `offensive`, `peace` | declares war on a nation with an objective (raid, siege or conquer), orders a new offensive, or makes peace with reparations and ceded towns |
| `blockade` | seizes a share of the cargoes running into a nation |
| `warFinance`, `warBonds`, `default` | how a nation pays for war, a bond drive, a debt write-off |

All fields are in [docs/world-format.md](docs/world-format.md#events).

**For teachers:** one routine works for every scenario. Run a baseline and pin it; add one shock; ask students to predict what will happen; compare. Then try another seed: if the story holds across seeds, it is a result; if it doesn't, that is a lesson about uncertainty too. Every number can be exported as CSV.

## Building your own world

A world is one JSON file (comments allowed). The easiest start is a sample:

```bash
dotnet run --project src/Econoline.Cli -- new my-world                       # the 1973 oil shock and its scenarios
dotnet run --project src/Econoline.Cli -- new my-world --sample five-nations
dotnet run --project src/Econoline.Cli -- studio my-world/world.json
```

Edit it in any text editor, or move the Studio's sliders and use **Save world.json**. Check it at any time with `econoline validate world.json`, which lists every problem with its location.

A minimal one-town world, to show the shape of the file:

```jsonc
{
  "name": "My world", "seed": 1,
  "settings": { "transportFuel": "oil" },                  // lorries and ships burn oil by the km
  "goods": [
    { "id": "grain", "basePrice": 100, "spoilPerDayBp": 20 },
    { "id": "food",  "basePrice": 320, "spoilPerDayBp": 300 },
    { "id": "oil",   "basePrice": 150 },
    { "id": "services", "basePrice": 330, "spoilPerDayBp": 10000 }
  ],
  "recipes": [
    { "id": "grow-grain", "inputs": { "oil": 1 }, "outputs": { "grain": 40 }, "minutes": 480 },
    { "id": "bake",       "inputs": { "grain": 30 }, "outputs": { "food": 30 }, "minutes": 480 },
    { "id": "drill",      "outputs": { "oil": 30 }, "minutes": 480, "buildDays": 540, "resource": { "capacity": 5000000 } },
    { "id": "serve",      "outputs": { "services": 12 }, "minutes": 480 }
  ],
  "needs": [ { "good": "food", "perHeadMilli": 1000 }, { "good": "oil", "perHeadMilli": 200 } ],   // per person per day
  "wants": [ { "good": "services", "weight": 1 } ],
  "nations": [ { "id": "valley", "name": "Valley", "bank": { "name": "Valley Bank", "cash": 5000000, "policyRateBp": 500 } } ],
  "towns": [
    { "id": "fairfield", "name": "Fairfield", "nation": "valley", "wage": 400, "incomeTaxBp": 1500, "salesTaxBp": 500, "treasury": 2000000,
      "canBuild": ["bake", "grow-grain", "serve"],
      "market": { "cash": 1000000, "owner": "middle", "stock": { "food": 1500, "oil": 2000 } },
      "households": [
        { "id": "working", "population": 1500, "workforce": 480, "cash": 60000000, "skillBp": 9500 },
        { "id": "middle",  "population": 500,  "workforce": 160, "cash": 50000000, "skillBp": 12000 }
      ],
      "firms": [
        { "id": "farm",     "recipe": "grow-grain", "count": 4,  "workers": 20, "cash": 1500000, "owner": "middle" },
        { "id": "bakery",   "recipe": "bake",       "count": 3,  "workers": 15, "cash": 1000000, "owner": "middle" },
        { "id": "oilfield", "recipe": "drill",      "count": 2,  "workers": 20, "cash": 2000000, "owner": "middle" },
        { "id": "cafe",     "recipe": "serve",      "count": 12, "workers": 30, "cash": 1000000, "owner": "middle" }
      ] }
  ]
}
```

A single town with no trade runs slack (high unemployment, falling prices); real worlds need several towns, routes and carriers. The samples are better starting points.

Things to know:

- **Money** is in minor units (100 = 1.00 credit). Rates are in basis points (`bp`: 10000 = 100%).
- **Households are templates.** Each stratum (`population`, `workforce`, `cash`, `skillBp`) generates individual people and families with spread-out traits and wealth. List strata poorest first.
- **Needs and wants are layered**: a stratum's own list, else its town's, else its nation's, else the world's. So a cold nation can need fuel, and the rich can treat cloth as a need.
- **`canBuild`** on a town lists recipes its families may start firms for, beyond those already there.
- **Routes** connect towns by road or (`"sea": true`) by sea lane. **Traders** are carriers with a home, capacity, speed and cash; ports can start ships when sea freight pays.
- **Construction and deposits:** `buildDays` delays a new firm's first output; `resource` gives a recipe a finite (or regrowing) deposit per town.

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
long bread = town.Market.Price("food");          // minor units: 320 = 3.20
long stock = town.Market.StockOf("food");
Console.WriteLine($"{town.Name}: {town.Population} people, unemployment {town.UnemploymentBp / 100}%, CPI {town.Cpi / 100}");
foreach (var family in town.Families.Take(3))
    Console.WriteLine($"{family.Id}: {family.Members.Count} people, wealth {world.Money(family.Wealth)}");
foreach (var firm in town.Firms.Take(3))
    Console.WriteLine(firm.Name);
foreach (var item in world.News.Where(n => n.Day == world.Day))
    Console.WriteLine(item.Text);                 // "Fairfield Bakeries went bankrupt..."

// the player trades with real money and real goods
TradeReceipt r = world.Buy("fairfield", "grain", 20, player);

// world events from gameplay
world.ApplyEvent(new EventDefinition { Type = "tariff", Nation = "valley", Bp = 2500 });
world.ApplyEvent(new EventDefinition { Type = "interestRate", Nation = "valley", Bp = 200 });

// for UIs and saves
DaySnapshot snap = world.Snapshot();
string hash = world.StateHash(); // identical across machines for the same inputs
```

Tips:

- **Time:** one `StepDay()` is one day. Call it on a timer, at sleep, or when the player travels.
- **Formatting money:** use `world.Money(x)`.
- **Player wealth:** `OpenHolder` issues the starting cash. After that the player only gains money by selling, or by being paid with `world.Pay(...)` from a real account (for example a town treasury paying a reward).
- **Switches:** in `settings`, `"populationDynamics": false`, `"firmDynamics": false` and `"randomEvents": { "enabled": false }` let your game manage people, businesses or events itself.
- **Determinism:** the same JSON, seed and sequence of calls always give the same state, which helps with lockstep multiplayer, replays and tests.
- **Threads:** towns are worked on side by side, on one thread per core. Set `world.Parallelism = 1` to keep everything on the calling thread; the results are the same.
- **Many futures:** `Ensemble.Run(definition, days, runs: 50)` runs many seeds at once and returns the median and the 10-90% range of each measure.
- **Engines:** the core is plain C# 9, so it compiles in Unity and Godot.

## Command line and output

```
econoline studio [world.json] [--port N] [--no-open]     open the Studio
econoline run <world.json> [--days N] [--seed S] [--runs N] [--out DIR] [--scenario FILE [--scenario-start DAY]]
econoline validate <world.json>                           list every problem in a world file
econoline new <dir> [--sample NAME]                       write a sample world and its scenarios (default oil-shock-1973; also five-nations, riverland, two-nations, three-towns)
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
| `news.csv` | every news story: day, kind, town, nation and text |
| `events.csv` | every event that fired and what it changed |
| `war.csv` | worlds with armies: per nation per day, soldiers, morale, supplies, casualties, civilian deaths, refugees, war bonds, debt, money printed and war spending |
| `ranges.csv` | with `--runs`: per day, for the world and each nation, the 10th percentile, median and 90th percentile of 11 measures |
| `conservation.csv` | total money against money issued, and goods checks |

![Econoline report: headlines, firms and inequality](docs/report-screenshot.png)

## How a day runs

1. scheduled and random events; weather; technology; the draft
2. labour market: applications, offers, hires and quits
3. production (firms plan from their stock and orders, buy inputs, make goods)
4. payroll (taxes withheld)
5. soldiers are paid; shops restock; armies buy supplies; carriers buy, travel and sell
6. families shop: needs (or substitutes), then comforts and services
7. firms review prices, staffing and wage offers (weekly); armies march, fight and besiege towns
8. spoilage; banks collect interest and repayments, take deposits and withdrawals
9. monthly: new firms and own-account starts, carriers start or wind up, migration, government budgets, the policy rate
10. demography: ageing, school, pairing, births, deaths, inheritance
11. statistics, a bank-run watch and the conservation check

Work that stays inside one town (2-4, 6, 7, ageing and statistics) runs for all towns side by side. Each town has its own random stream, and what it owes to shared accounts is added up afterwards in a fixed order, so the number of cores never changes the result. Steps that cross town lines run one at a time.

The decision rules and their real-world basis are in [docs/rlife-design.md](docs/rlife-design.md). The v0.3 engine is described in [docs/design.md](docs/design.md).

## Sample worlds

**v0.5 and v0.4 (RLife).** See [samples/README.md](samples/README.md).

- **`samples/oil-shock-1973`** (the default): the 1973 oil shock, scaled down. Westland (six towns) pumps most of its oil from a finite field and imports the rest by tanker from Sunreach at a posted price; Nordhaven is a neutral port. Oil has no substitute for driving, farm machinery, boats, lorries and tankers. Day 1 is 1 January 1971. Scenarios: the embargo, the embargo with a price cap and rationing, and the price rise alone.
- **`samples/five-nations`**: a sandbox of five nations, 16 towns and 64,500 people, with roads and sea lanes, one oil-rich nation, and oil-shock, drought and trade-war scenarios. 1,080 days take about 6 minutes.
- **`samples/riverland`**: a 12,500-person, one-nation world used by the tests.
- **`samples/border-war`** (v0.5): Riverland and its mirror Eastmark share a border; Freeport is neutral and sells grain. Eight lessons: guns versus butter, a war paid by taxes, by borrowing and by printing, a blockade, a refugee crisis, a war of attrition and post-war recovery.

**v0.3 samples** (`two-nations` with eight lessons, and `three-towns`) still load and run, but they were tuned for the old engine and are not maintained for RLife.

## Limits

What RLife leaves out today, and why it matters:

- **No housing, land or rents**, so it cannot say much about housing costs or regional property booms.
- **No household borrowing or exchange rates**; each nation's money is the same credit.
- **No informal work or politics**: governments act only through scheduled events and simple budget rules.
- **Results vary by seed.** A single run is one possible history; use `--runs` to see the range. The range covers luck only, not doubt about the model's own settings.
- **One family, one firm.** A business is funded by a single family and the bank, not by partners or shareholders. In a very small town nobody may be able to afford a project that takes months to build, however badly it is needed.
- **Famines still happen** in long runs, though less often and less deeply than before.
- **Not yet built from the design:** calibration from real statistics (`econoline calibrate`), ranges that also vary the uncertain settings, sensitivity analysis, life stories, and a validation report.

## Project layout and contributing

```
src/Econoline        the library: World, Ledger, people and families, firms, trade, banks, government, war, events, Report
src/Econoline.Cli    the econoline command and the Studio (a small local web server and page)
tests/               xUnit tests: conservation, determinism, towns side by side and many seeds, labour and firms, oil and transport, banks, war, the world generator, scenarios, validation, CLI, Studio
samples/             oil-shock-1973, five-nations, riverland and border-war; two-nations and three-towns (v0.3)
docs/                the RLife and war designs, the world format reference and the v0.3 design
```

Build and test with `dotnet build` and `dotnet test`. Issues, ideas and pull requests are welcome. Please keep the core deterministic, keep money conserved (new flows go through the `Ledger`), give any new limit a real-world basis rather than a clamp, and add a test for new behaviour.

## Roadmap

- **v0.1:** the conserved-money engine, markets, firms, classes, traders, events, CLI and HTML report.
- **v0.2:** the Studio, nations, tariffs, layered needs, population, migration and social mobility.
- **v0.3:** firm entry and bankruptcy, capital, banks and credit, spoilage and substitutes, a news feed and inequality. See [CHANGELOG.md](CHANGELOG.md).
- **v0.4 RLife:** individual people, families and firms; transport fuel, sea lanes and construction lag; the 1973 oil-shock replication; nations compared in the Studio.
- **v0.5:** war: armies drafted from the population, war finance (taxes, bonds, printing), campaigns and sieges, occupation, blockades, refugees, reparations and default.
- **Next:** stronger stagflation in the 1973 replication, calibration from real data, then housing and land, household borrowing and exchange rates.

## License

MIT, see [LICENSE](LICENSE).
