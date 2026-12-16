# Changelog

## 0.5.0 - 2026-12-16

The largest update so far: a world you can play live, news that explains itself, five new optional parts, war, and a faster and steadier engine.

Results for a given seed differ from 0.4. Worlds made for 0.4 still load; the new parts stay off until you switch them on.

### Playing and reading

- **Live Studio.** A *Live* button plays the world day by day: play, pause, four speeds, a map (towns, roads, sea lanes, lorries, ships, armies, sieges), live charts, and orders such as taxes, interest rates, tariffs, embargoes or a war that take effect the next day. *Open as report* repeats the same run exactly and shows the full report. In the library: `World.Enact` and `World.Enacted`. Towns can be given a place on the map with `x` and `y`.
- **News says why.** Monthly headlines about prices, jobs and hunger, and every closure, carry the cause found in the engine's own books, traced back to a shock or policy where there is one (`NewsItem.Cause`, the `cause` column of `news.csv`). People and families have names.
- **Goals** in a world or scenario file (`goals`): keep a measure within limits, or reach them, by a given day.
- **Follow people** (`World.Follow`, the Studio's *People* tab): one person's work, family, savings, business and hard times as they happen.
- **Nations and towns from a population.** The Studio's new *Nations & towns* dropdown adds a town to a nation, or a whole nation of several towns, from nothing but populations. `WorldGenerator` scales the closest town in size: classes, workforce share, savings a head, firms per head, market stock, treasury and carriers; it adds roads to nearby towns, a sea lane for a port, and the nation's bank and army. Removing a town or nation also removes its routes, carriers and events, and moves an army base or bank owner that pointed there. The Studio serves it at `POST /api/edit`.
- **Studio:** a switch for each optional part, levers for every setting the engine uses (old v0.3 levers that did nothing are gone), and a *Number of firms* lever for each firm template. It opens with Riverland.
- **Report:** a section per optional part, and *Likely range* covers their measures too. Charts mark only planned events, so they stay readable.
- The Studio refuses requests sent from other web pages.

### Optional parts

- **Housing** (`settings.housing`, off unless the block is there). Every family rents, owns or is without a home. Landlords set rents by how full the town is, families save for deposits and take mortgages, builders build when it pays, and missed payments end in eviction or repossession. New events `rentCap`, `propertyTax` and `buildHomes`; new measures `rent`, `homePrice`, `owners`, `homeless`, `emptyHomes` and `householdDebt`; `modules.csv`.
- **Politics** (`settings.politics`, off unless the block is there). Families judge their government by their own jobs, pay, prices, hunger, housing and taxes; they vote, and strike when they have had enough. Governments react to what worries their voters, within what their party stands for and the state can pay, answer each other's tariffs, and give the reason for every decision in the news. New events `election`, `govern` and `familySupport`; new measure `approval`.
- **Currencies** (`settings.currencies`, off unless the block is there). Each nation has its own money, and nations can share one. Exchange rates move with trade, migration and bank money in search of a bargain or better interest. A nation can hold its rate fixed while its reserves last (`pegTo`, event `exchangeRate`). Money is conserved in each currency separately.
- **Education and technology** (`settings.knowledge`, off unless the block is there). Schools are as good as their staffing, young people decide whether to go to college, and people out of work retrain. Firms do research out of profit, copy better practice, and founders take know-how with them. New events `collegeFee` and `researchSupport`; new measures `knowHow`, `graduates`, `schools`.
- **Partners** (`settings.partners`, off unless the block is there). Families pool savings to start or buy a business, a lorry or a ship that none could pay for alone, share the profit, and leave their share to their children. New measures `businessOwners` and `sharedJobs`.

### War

See [docs/war-design.md](docs/war-design.md). Each part works on its own, and the module does nothing until an army exists.

- **Armies** (`nations[].army`, the `mobilize` and `demobilize` events, `World.Mobilise`). Soldiers are drafted from the nation's own people and leave the labour market. Their pay goes to their families. The army buys rations, arms and munitions in the nation's markets at market prices and keeps a depot and a field store joined by a supply line.
- **War finance** (`warFinance`, `warBonds`, `default`). The treasury pays first, then taxes on the towns, war loans and bond drives that families buy from their savings, or new money (logged). Debt interest that cannot be paid is added to the debt; long arrears end in default.
- **Campaigns** (`war`, `offensive`, `peace`, `World.DeclareWar`, `World.MakePeace`). Armies march, fight battles whose casualties follow the strength ratio (with a defender's advantage), besiege towns, and raid, occupy or annex them. Morale, desertion and retreat follow losses, hunger and unpaid wages.
- **Civilians.** Sieges destroy stock, equipment and firms, kill civilians and send refugees to safer towns. Occupied towns pay tribute to the occupier.
- **Borders and blockades.** Routes between nations at war close. A `blockade` seizes a share of the cargoes running into a nation, so carriers run it only when the price gap is worth the risk.
- **Peace** can cede a town and set reparations paid over time. Soldiers come home over months.
- **New sample** `border-war` with eight lessons: guns versus butter, a war paid by taxes, by borrowing and by printing, a blockade, a refugee crisis, a war of attrition and post-war recovery.
- **Report and Studio.** A War section (soldiers, war spending, morale, supplies, casualties, refugees, war debt, money printed, town damage and war news). Every chart shades the periods of war. New `war.csv`.
- **Settings** in `settings.war` (all optional, with real-world defaults); `enabled: false` switches the module off. The module draws no random numbers until an army exists, so worlds without war run as before.

### Speed

- **Faster: towns run side by side.** On a 12-core computer a simulated day of `five-nations` (64,500 people, 16 towns) takes 13 ms instead of 65, `oil-shock-1973` 10 instead of 35, `border-war` 7 instead of 23 and `riverland` (4 towns, so little to share out) 7 instead of 9. With history kept for a report, the whole `run` command on `five-nations` for a year goes from 32 to 11 seconds. The result is identical for any number of threads (`World.Parallelism`). Books of families and firms that no longer exist are cleared away monthly. Each town now has its own random stream, so a given seed gives a different history than before; averages over seeds are unchanged.
- **Many seeds at once.** `econoline run --runs N`, **Runs** in the Studio and `Ensemble.Run` in the library repeat a world with N seeds and show the median and the range that 8 in 10 runs fall in, for the world and each nation. New `ranges.csv`. The command line and Studio now use .NET's server garbage collector, which roughly halves the time of 24 runs of `five-nations` and uses more memory.

### A steadier, more realistic economy

- Orders from other firms that nobody in town can fill now count as missed sales for the local makers, so they expand. Before, only families' and export orders did.
- Banks judge start-up loans by their recent record: what they learnt fades over about two years. Before, one bad wave could end lending to new firms for good.
- Growers of a seasonal good that keeps hold back enough of the harvest to last until the next one.
- A closed firm's stock of a good that keeps is auctioned to the shops, makers and users in town instead of mostly being thrown away.
- Families weigh distance and taste as well as price (`settings.sellerPreferenceBp`, 2500; 0 = price alone), so one slightly cheaper firm no longer takes over a town.
- Nobody can start a project that takes months to build on their own account, and a site with no crew and no money is given up. Before, such dead sites could block the line for months.
- Businesses keep to regular suppliers, as families keep to shops, so one slightly cheaper mill no longer takes every order and then runs out.
- Weather matters: with the defaults a harvest varies by about a tenth from year to year (`weatherVolatilityBp`, now 1000). Before, it hardly moved.
- Growers raise prices as soon as their stock falls behind what the lean months need.
- Founders count the idle staff of existing firms before opening, start with half the crew they plan for, and can fall back to working alone instead of closing.
- People who work for themselves compare wage offers with what their business brings in, and pay a real wage when they take on staff.
- Nobody works for less than the food they could grow at home is worth (where `subsistence` is set).
- A plant under construction replaces workers who leave and keeps up with local pay. Before, it could open with nobody in it.
- Towns fill public posts from their tax income, and share any shortage of workers evenly at the start, so schools are no longer left without teachers.
- Governments budget for the services they have promised, borrow in a slump, and lift their own price cap when the shelves empty.
- Couples part as well as pair (`separationPerYearBp` 300, `pairingPerYearBp` now 1500).

### Samples and documentation

- **Riverland** has eight new lessons, and **Five Nations** a currency crisis. Both, and Border War, use every optional part.
- The v0.3 samples `two-nations` and `three-towns` are retired.
- The README is shorter. The Studio, the command line and the library have their own pages, and the world-format reference is rewritten from the code.

### Fixed

- Live charts showed the last day's figure for every day of a multi-day jump.
- Roads were shown as closed on day 0.

## 0.4.0 (RLife) - 2026-12-13

An agent-based rewrite: individual people, families, firms, banks and carriers. See [docs/rlife-design.md](docs/rlife-design.md).

- **New samples.** `oil-shock-1973` (the default) models the 1973 embargo on a scaled-down oil importer, with three scenarios: embargo, embargo with price controls and rationing, and the price rise alone. `five-nations` is a 16-town, 64,500-person sandbox with oil, drought and trade-war scenarios. The v0.3 samples (`two-nations`, `three-towns`) are kept as they were.
- **Oil has no substitute in transport.** With `settings.transportFuel`, lorries and ships burn fuel by the km, fill up before loading and keep a reserve for the way home. When no fuel is for sale they stay put.
- **Sea lanes and ships** (`routes[].sea`, `traders[].sea`, `shipCapacity`). Haulage cost per unit falls with vehicle size and speed.
- **Construction lag** (`recipes[].buildDays`). New wells and mines take months before they produce. The crew is paid meanwhile, the construction loan is not repaid early, and no dividends are paid until they produce.
- **Opening price gaps** (`towns[].market.prices`).
- **Price formation.** Merchants sell at the going price. Firms losing money on dearer costs pass the rise on. Shops raise a scarce good's price only while they still sell some. Export orders that cannot be filled count as missed sales for the local makers. Carriers can export perishables.
- **Fiscal.** Public borrowing is bounded and repaid in good times. New `exportPrice` event (an export levy).
- **Commodities and capacity.** Mines and wells run at capacity and store up to `commodityStorageDays` (15) of output. More capacity is ordered and produces only after `buildDays`. Shut-in wells of closed firms are reopened first, and one person cannot sink a well on their own. Oil is a finite reserve in both oil samples, and Sunreach opens with a posted export price.
- **Oil sample recalibrated.** Households now use 0.35 units of oil a person a day (about 6% of spending, as in the US in 1973), Westland's oilfield and Oil Coast's wells are larger to match, and the allocation in the price-controls scenario is 0.3 a person a day. Across six seeds the embargo now lifts consumer prices about 7% above the baseline by end-1974 and 14% by end-1975.
- **Pay.** Firms that can afford it index pay to local inflation (`wageIndexationBp`, 5000; halved when unemployment is over 10%).
- **Trade.** Shops buy discounted cargo in bulk. Carriers put at most half their cash into a load and never sail into a dry port without fuel for the way back. They count only cargo heading to a town as its supply, expect more sales when they undercut a high going price, and place orders with makers that have no stock. `traders.csv` gains a `fuel` column.

## 0.3.0 - 2026-12-13

The economy now moves: firms are born, grow and die, money is lent and lost, and food rots.

- **Firm lifecycle** (`firmDynamics`, on by default): entrepreneurs (the town's richest stratum) open firms where a good is short and profitable, from the town's existing recipes plus `towns[].canBuild`, paying part of the start-up cost and borrowing the rest. Busy firms expand, idle ones shrink, long losses close a private firm, and missed loan payments bankrupt it. Liquidation sells stock and equipment to the market at half its bid. Settings: `entryMarginBp`, `entryCoverBp`, `newFirmWorkers`, `founderEquityBp`, `maxFirmsPerRecipe`, `expandUtilisationBp`, `shrinkUtilisationBp`, `expandStepBp`, `exitLossDays`.
- **Competition:** half of a town's demand for a good is shared by capacity, the other half goes to the cheapest producer per unit first.
- **Capital and technology:** with `settings.capitalGood` set, firms hold equipment that raises output by up to `capitalBoostBp`, wears out (`depreciationPerYearBp`) and is bought from the market out of profit or with a loan. `productivityGrowthPerYearBp` adds steady technology growth.
- **Banks and credit:** `nations[].bank` takes household deposits, pays savers interest, lends to creditworthy firms at the policy rate plus `loanSpreadBp`, keeps a reserve ratio, and writes off bad loans. Cheap money makes owners borrow and expand sooner; dear money makes them repay early. Refused withdrawals are reported as bank runs. Settings: `depositShareBp`, `loanSpreadBp`, `loanTermDays`, `loanGraceDays`, `bankReserveRatioBp`, `loanCoverBp`.
- **Goods:** `goods[].spoilPerDayBp` (spoilage in markets, firm stocks and trader cargo); `needs[].substitutes` (households switch to a cheaper or available substitute); `wants[].luxuryBp` (Engel's law: the rich spend more of their envelope on luxuries).
- **News feed:** `World.News`, `news.csv`, report headlines: new firms, growth, closures, bankruptcies, hunger and recovery, bank runs and every applied event.
- New events: `interestRate` (a nation's policy rate) and `productivity` (a permanent output multiplier for one recipe or for everything).
- New lessons for two-nations: *Easy money, then a squeeze* and *Industrial revolution*. *Famine* is stronger, so it still bites now that firms react.
- Report and Studio: firm and inequality (Gini) tiles, headlines and full news, inequality and firm-count charts, a bank section per nation, firm counts per town, and a final-day firms table. New Studio levers: firm lifecycle, capital, banking, bank rate and capital per nation, spoilage, substitutes, luxury tilt.
- CSV: new `banks.csv` and `news.csv`; workers, equipment, productivity, utilisation, debt and founding day in `firms.csv`; deposits in `households.csv`.
- Stability: traders account for spoilage and the buyer's cash and carry unsold cargo to a better market; markets keep enough cash to restock their shelves (the richest stratum invests if the owner cannot); households budget their savings at no more than twice the base price of their needs, so a price spike does not freeze spending.
- The two-nations sample uses all of the above: tools as equipment, a bank per nation, perishable food, fish and ale, fish as a food substitute, and new industries some towns can build.


## 0.2.0 - 2026-12-13

- **Econoline Studio** (`econoline studio [world.json]`): a local, offline web page served from localhost. The *Levers* dropdown has a slider for every important number (global settings, nations, towns, strata, firms, goods, recipes, needs and wants, routes, traders) and a filter box. Changes re-run the simulation automatically. The *Scenarios* dropdown adds any scenario on any start day, stacked and removable. You can pin a baseline to compare runs, save `world.json`, load a world file and download the report.
- **Nations:** `nations[]` with their own treasury, tax share, tariff, border policy and default needs and wants; `towns[].nation`. The v0.1 single `nation` still works.
- **Tariffs:** traders pay a duty to the importing town when they sell goods bought in another nation, and price it into their loads.
- **Layered needs and wants:** world → nation → town → stratum, so cold countries need fuel and the rich can treat status goods as needs.
- **Population:** births and deaths (with famine mortality), migration along routes towards better prospects (borders permitting), and social mobility between strata. Migrants carry their money. All of these can be turned off with `populationDynamics`.
- **Daily paydays** (`payoutDays`, default 1): dividends, rebates and grants flow every day, so money circulates smoothly instead of in weekly lumps.
- New events: `population`, `tariff`, `borders`.
- Lesson scenarios for the new flagship sample `two-nations` (two nations, five towns): money printing, tariff war, minimum wage, famine, plague, border closure.
- CLI: `--scenario` can be repeated, and `--scenario-start DAY` shifts a scenario. `new --sample NAME` writes a sample with its scenarios.
- Report: rewritten as a shared JS renderer (also used by the Studio). It adds population by nation and by stratum, tariff revenue per day, nation sections with tariffs, an event table, and births, deaths, migration and mobility per stratum.
- CSV: new `nations.csv` and `events.csv`; population, migration and mobility columns in `households.csv`; nation in `treasury.csv`; unemployment and service minutes in `employment.csv`.
- Validation for nations, tariffs, town nations, layered needs and wants, and population settings.


## 0.1.0 - 2026-12-13

First public release.

- Library: deterministic daily simulation with conserved money (`Ledger`) and goods (`GoodsLedger`), checked every day.
- Markets per town with Retail / Wholesale / Bid prices from stock vs a sales-driven target, slow reference-price drift.
- Firms with recipes, planning `min(demand, profit, funds, capacity, inputs)`, weekly dividends and owner investment.
- Household strata with needs, savings buffer, discretionary envelope, local services and wants.
- Town wage authority, income and sales tax, public service, rebates; optional nation with per-head grants.
- Traders moving goods along routes with real hauling labour and travel time.
- Scheduled events and scenario files: yield shocks, tax, stimulus, route closures, minimum wage, wage, public service.
- Player API: `OpenHolder`, `Buy`, `Sell`, `Pay`, `ApplyEvent`, `Snapshot`, `StateHash`.
- CLI: `econoline run | validate | new`, CSV output and a self-contained offline HTML report.
- Sample world `three-towns` with drought and policy scenarios.
