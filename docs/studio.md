# The Studio

Start it with `dotnet run --project src/Econoline.Cli -- studio`, or add the path of a world file to open your own world. The page opens at `http://localhost:5170` and only talks to your own computer. Press Enter in the terminal to stop it.

The Studio has two modes, switched at the top left: **Report** runs a whole stretch of days and charts it, **Live** plays the world day by day.

## The top bar

- **World**: choose a sample, or your own file if you opened one.
- **Days**: how long to simulate (30 to 1,095).
- **Seed**: a different seed gives a different but equally plausible history (harvests, random events, who meets whom).
- **Runs**: repeat the run with 8, 24, 50 or 100 seeds at once. A **Likely range** section then shows, for the world and each nation, the typical (median) path and the band that 8 in 10 runs fall in. A difference smaller than the band can be luck. Many runs of a big world take a minute or more, so turn auto-run off first.
- **Run**: re-runs the simulation. With **Auto-run: on**, every change re-runs it by itself.

## Levers

This dropdown has a slider for every important number, and a switch for each optional part (housing, currencies, knowledge, partners, politics, war). A part that is off hides its levers. Labels turn blue when a value differs from the loaded world, and **Reset all levers** undoes your changes. Type in the filter box to find a lever quickly ("tax", "wage", "oil").

| Group | What you can change |
|---|---|
| Global settings | pricing, wage and labour-market habits, saving and spending, firm entry and exit, construction and commodity storage, equipment and technology, banking and credit, transport fuel and haulage, demography and migration, weather |
| Nations | tax share, tariff, borders, bank interest rate and capital, needs and wants |
| Towns | wage, minimum wage, taxes, benefits, pensions, public service, treasury, opening prices and stock |
| Strata (classes) | the templates people are generated from: population, workforce, savings, skill, appetite for comforts |
| Firms | number of firms, workers and cash |
| Goods, recipes | base prices and spoilage; production time, outputs, inputs, build time, deposits, seasons, randomness |
| Needs, wants, trade | daily needs per person, substitutes, spending weights, luxury tilt, route distances, carrier capacity, speed and cash |

## Nations & towns

This dropdown changes how many nations and towns the world has. Each nation is listed with its towns, their population and their number of firms.

- **Add town**: type a population (at least 100) and, if you like, a name. The Studio copies the nation's town closest in size and scales it: the classes keep their shares of people, workers and savings a head, and the firms, opening market stock and treasury grow with the population. Wage and policies are copied as they are. The new town gets roads to the nation's two largest towns, its own carriers and, if it copied a port, the same sea lane.
- **Add a nation**: give a name and the towns' populations, separated by commas (`Westport=8000, 3000`). The nation copies the tax share, tariff, borders, bank rate and army of the nation chosen under **Copy policies from**. Its treasury, reserve and bank capital scale with its population. Its first town is joined by road to the largest town elsewhere.
- **×** removes a town or a nation, with its roads, carriers and the events aimed at it. An army based there moves to its nation's first town, and a bank owned from there passes to the nation's largest town. A nation that loses its last town goes too.

Everything that was filled in can then be changed under **Levers**. **Save world.json** keeps the new shape. From C#, `WorldGenerator.AddTown`, `AddNation`, `RemoveTown` and `RemoveNation` do the same.

## Scenarios

This dropdown lists the scenarios for the loaded world. Choose one, set **Start on day**, and click **Add to this run**. You can stack several and remove any event with **×** under *Active events*. Each event appears as a dashed line on every chart. Chance events and what governments decide by themselves are in the event table and the headlines instead. If you opened your own world, the Studio also lists the files in a `scenarios` folder next to it.

## More

- **Pin this run as baseline**: later runs show a comparison table against it, including each nation's unemployment, inflation, output per head and public debt. Pin a normal run, then add a shock.
- **Save world.json**: keeps your slider changes as a file.
- **Load a world file**: opens a world you saved earlier.
- **Download report.html**: a standalone report you can share.

## Reading the report

- **Tiles** at the top: whether money and goods were conserved, total money, output, population, trader trips, employment, the share of essential needs met, firms in business (opened and closed) and wealth inequality (Gini).
- **Jump to** (with two or more nations): a bar that stays at the top as you scroll.
- **Nations compared** (with two or more nations): a scorecard with one row per nation, showing the final value, the change since day 1 and a trend line for unemployment, inflation, consumer prices, wage, output per head, savings per head, unmet needs, public debt, firms and inequality. The best nation on each measure is green and the worst red (for inflation, best means closest to 2%). Below it, one chart per measure has one line per nation. Click a nation's button to hide or show it.
- **Headlines**: the latest news (new firms, closures, bankruptcies, hunger, bank runs, policy changes), with every story one click away.
- **One section per optional part** that is switched on: housing, knowledge, ownership, currencies, politics and war, each with a line per nation.
- **World** charts: money, output, trade, population per nation, tariff revenue, inequality and the number of firms.
- **One section per nation**: its bank and a table of its towns.
- **One section per town**, folded away when there are more than three towns: unemployment and inflation, prices, employment, pay, cash per head and population per class, the treasury, unmet needs and firms. *Final-day tables* list prices, every firm and the demography of each class.

## Playing live

Click **Live** to play the loaded world from day 0.

- **Play** runs it at 1, 5 or 20 days a second or as fast as it goes; the space key pauses. **+1 day** and **+30 days** jump ahead.
- **The map** shows towns, roads, sea lanes, lorries, ships, armies and sieges. Shade the towns by any measure, and click a town or a nation to see its numbers and charts.
- **News** says what happened and why: a price rise, a closure or a wave of hunger is traced back to its cause where there is one.
- **Act** gives an order that takes effect the next day: taxes, interest rates, pensions, tariffs, price caps, an embargo, elections, a war. The list follows the parts that are switched on.
- **People** follows one person's life: work, family, home, savings, hard times.
- **Goals** from the world or scenario file show how each one is going.
- **Open as report** repeats the same days and orders exactly and shows the full report.
