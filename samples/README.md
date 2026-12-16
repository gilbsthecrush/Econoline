# Samples

Open any of them from the Studio's **World** menu, or copy one with `econoline new my-world --sample NAME`. Riverland, Five Nations and Border War have every optional part switched on; switch parts off under **Levers** to see what each one changes.

## riverland

One nation of four towns and 12,500 people: the place to start. Scenarios in `riverland/scenarios/`:

1. `1-money-printing`: who gains and who loses when everybody is handed new money?
2. `2-easy-money`: cheap credit, then a squeeze.
3. `3-minimum-wage`: what happens to pay, jobs and prices?
4. `4-failed-harvest`: a bad year on the farms.
5. `5-plague`: fewer people, scarcer workers.
6. `6-industrial-revolution`: the same hands make more.
7. `7-rent-cap-or-building`: two answers to dear housing.
8. `8-knowledge-economy`: cheaper college and support for research.

## five-nations

Five nations with their own currencies, 16 towns, 64,500 people, roads and sea lanes. **Qasira** holds the main oil field; the others trade grain, cloth, tools, fish and coal. Day 1 is 1 January 1980.

1. `1-oil-shock`: Qasira quadruples its export price and embargoes Aldmark.
2. `2-drought`: half a grain harvest in three farming towns.
3. `3-trade-war`: tariffs spread, then are lifted.
4. `4-currency-crisis`: Meridia fixes its exchange rate, then prints money. How long do its reserves last? Try several seeds: the rate does not always break.

## border-war

**Riverland** (with an armoury) and its mirror **Eastmark** share a border; **Freeport** is a neutral grain port. Eastmark has half the farms and more coal, so it buys grain from the other two. Each nation keeps 1% of its workforce under arms.

1. `1-guns-vs-butter`: Riverland calls up a fifth of its workforce without fighting, then sends them home.
2. `2-war-paid-by-taxes`, `3-war-paid-by-borrowing`, `4-war-paid-by-printing`: the same war on Ironhill, paid three ways. Compare Eastmark's prices and debt.
3. `5-blockade`: Riverland blockades Eastmark's grain trade with Freeport.
4. `6-refugee-crisis`: Eastmark conquers Ironhill and its families flee.
5. `7-war-of-attrition`: both sides mobilise and attack in turn for three years.
6. `8-post-war-recovery`: a short war, then a treaty with a ceded town and reparations.

## oil-shock-1973

The 1973 oil shock, scaled down, and the benchmark the engine is measured against. **Westland** (six towns, 25,500 people) makes about two thirds of its own oil at the Redwell field and imports the rest by tanker from **Sunreach**; **Nordhaven** is a neutral port. Oil has no substitute: households spend about 6% of their budget on it, farms and fishing boats burn it, and every lorry and ship runs on it. Day 1 is 1 January 1971 and the embargo begins on day 1007 (17 October 1973). The optional parts are off, to keep the comparison simple; you can switch them on under **Levers**.

1. `1-embargo-1973`: Sunreach raises its price, stops deliveries to Westland for five months, then nearly quadruples the price.
2. `2-embargo-with-controls`: the same with a price cap and rationing, which caused the real queues.
3. `3-price-rise-only`: the price rise without the embargo.

The shock comes after the Studio's longest run (1,095 days), so use the command line for the full history:

```bash
dotnet run --project src/Econoline.Cli -- run samples/oil-shock-1973/world.json --days 1800 --out out-base
dotnet run --project src/Econoline.Cli -- run samples/oil-shock-1973/world.json --days 1800 --scenario samples/oil-shock-1973/scenarios/1-embargo-1973.json --out out-embargo
```

Then open `out-embargo/report.html`.
