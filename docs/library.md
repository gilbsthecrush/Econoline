# Using the library

The engine is plain C# 9 for `net8.0` with no dependencies beyond `System.Text.Json`, so it fits Unity, Godot, MonoGame or a server. Reference the library: copy `src/Econoline` into your project, or reference the built `Econoline.dll`. Then drive it from your game loop:

```csharp
using System;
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

## Orders, goals and people

```csharp
// an order the world remembers, so the same run can be repeated later; ApplyEvent acts at once and is not recorded
world.Enact(new EventDefinition { Type = "tax", Town = "fairfield", IncomeTaxBp = 1800 });
var orders = world.Enacted;                      // replay them by adding them to a world's events

// something to aim for
world.AddGoal(new GoalDefinition { Label = "Full employment", Measure = "unemployment", Max = 5, Until = 720 });
var status = world.Goals[0].Status;              // Running, Met or Failed

// one person's story
var life = world.Follow(world.People.First());
world.Run(360);
foreach (var line in life.Story) Console.WriteLine(line.Day + ": " + line.Text);
```

Goals and life stories only watch: they never change the simulation.

## Tips

- **Time:** one `StepDay()` is one day. Call it on a timer, at sleep, or when the player travels.
- **Formatting money:** use `world.Money(x)`.
- **Player wealth:** `OpenHolder` issues the starting cash. After that the player only gains money by selling, or by being paid with `world.Pay(...)` from a real account (for example a town treasury paying a reward).
- **Optional parts:** `settings.housing`, `currencies`, `knowledge`, `partners` and `politics` are off until their block is there; `world.HousingOn` and its like tell you which are on.
- **Other switches:** in `settings`, `"populationDynamics": false`, `"firmDynamics": false` and `"randomEvents": { "enabled": false }` let your game manage people, businesses or events itself.
- **Determinism:** the same JSON, seed and sequence of calls always give the same state, which helps with lockstep multiplayer, replays and tests.
- **Threads:** towns are worked on side by side, on one thread per core. Set `world.Parallelism = 1` to keep everything on the calling thread; the results are the same.
- **Many futures:** `Ensemble.Run(definition, days, runs: 50)` runs many seeds at once and returns the median and the 10-90% range of each measure.
- **Adding towns and nations:** `WorldGenerator.AddTown`, `AddNation`, `RemoveTown` and `RemoveNation` change a world's shape from populations alone.
