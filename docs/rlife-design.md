# RLife: Econoline v0.4 (design draft)

Status: **built**, apart from the realism-checks panel and the calibration toolkit of section 10a. This is the design as agreed for v0.4, kept for its reasoning; the [README](../README.md) describes what exists today, and the parts added in v0.5 (housing, politics, currencies, knowledge, partners) are explained in [world-format.md](world-format.md). RLife is the name of the agent-based engine: the project, package and command are **Econoline** / `econoline`.

**RLife** is the name of Econoline v0.4. It pivots Econoline from a rule-driven economy toy to a **natural simulation of real socioeconomics**: individual people, families and firms making their own decisions, from which prices, jobs, firms, inequality and cycles emerge. The aim is a tool people can **use and apply to real places and real questions**. Students, teachers, local councils, NGOs, small businesses, researchers and game makers would load real data, test a policy or a shock, and see a range of plausible outcomes with the reasons behind them.

## 1. Why

In v0.3 each social class is one shared wallet, each town has one market and one wage, and firms follow fixed rules ("open a firm when stock is 80% short and existing firms are 80% busy"). Those rules produce the outcomes they describe and little else. The economy settles within about a month, and after that only scheduled events move it.

RLife replaces outcome rules with **individual agents making simple choices**. Nobody tells the simulation how many firms a town should have, what the wage is, or when a boom ends. Those come out of thousands of small decisions made with limited money and limited information.

## 2. Principles

1. **No outcome rules.** No threshold says when a firm opens, grows, closes or moves. Every such event is an agent choosing between real options.
2. **Only two kinds of constants:**
   - *Physical limits*: hours in a day, goods in stock, money in an account, people's ages. Money, goods and labour stay exactly conserved, as now.
   - *Human traits*: patience, appetite for risk, price sensitivity, skill, how quickly expectations adjust. Each person draws their own traits from a spread set in the world file, so no two agents are alike.
3. **Bounded rationality.** Agents don't optimise perfectly. They know only some prices, guess the future from the past, and use rules of thumb that real people and firms report using. Their mistakes drive the cycles.
4. **Simple and inspectable.** Each decision is a few lines and can be explained in one sentence in the docs and the Studio.
5. **Deterministic.** Integer money, a seeded random generator, and a fixed processing order (agents shuffled with the seed each day). The same inputs always give the same run.
6. **Small enough to run anywhere.** Targets: the sample world has **12,500 people** (about 5,000 families and 300 firms) and simulates a year in under 10 seconds; worlds of up to **50,000 people** are supported (a year in under a minute) with memory under 1 GB. The core stays plain C# 9 with no dependencies.

## 2a. Who RLife is for, and what it can honestly do

| User | Example question |
|---|---|
| Student or teacher | "If our town raised the minimum wage by 20%, who gains, who loses, and why?" |
| Local council or NGO | "What happens to jobs and prices if the factory closes, or if we fund a training programme?" |
| Small business or co-op | "Is there room for another bakery here, and what happens to prices if we open?" |
| Researcher or analyst | "How sensitive is inequality to inheritance rules or credit access?" |
| Game maker | "I want a believable living economy that reacts to the player." |

**What it is:** a *what-if laboratory*. It shows how a change can ripple through a society, which groups feel it first, and how wide the range of outcomes is.

**What it is not:** a crystal ball. RLife never presents a single number as a forecast. Every result for real-world use comes as a *range* from many runs (section 10a), with the assumptions behind it visible. The docs, the Studio and the report all say so plainly.

## 3. Agents

### 3.1 Person

| State | Notes |
|---|---|
| age (days), alive | ages daily |
| household (family) | who they share money with |
| town | where they live |
| skills per occupation | productivity multiplier; grows with experience, decays slowly when unused |
| employer, wage | or unemployed / retired / child |
| reservation wage | lowest wage they'll accept |
| expectations | of their own income and of prices (moving averages) |
| traits | patience, risk appetite, price sensitivity, mobility, adaptation speed, entrepreneurial drive |

Working age, retirement and life expectancy are world settings with a spread per person, not hard cut-offs for everyone.

### 3.2 Household (family)

Shares one wallet and one bank deposit. It decides spending (section 5.3) and savings, owns firms and inherits when members die. Families form when adults pair up (with a probability that depends on age) and split when children come of age and leave (more likely with income and age).

> **Decided:** households are families.

### 3.3 Firm

| State | Notes |
|---|---|
| owner household, cash, debt | |
| recipe(s) | what it can make; a firm may switch recipe when it re-plans (rare, costly) |
| workers (list of people) | individual employment contracts with a wage each |
| wage offer, vacancies | |
| posted price per output good | its own price, not a town price |
| inventory, input stock, equipment | |
| expectations | of sales, input costs and wages (moving averages) |
| accounts | revenue, costs, profit history, visible to banks and would-be founders |

**Shops and markets are firms too.** A *merchant* recipe turns "buy here, hold, sell" into a business. The v0.3 town till becomes the town's first merchant firm, and more can open. Traders are merchant firms that operate between towns.

### 3.4 Bank

Holds deposits and reserves and lends to firms and, optionally, households. It prices each loan from the borrower's record (section 5.7).

### 3.5 Government (town and nation)

Collects taxes and pays public wages, unemployment benefit (new) and grants. The nation runs tariffs, borders and the central bank's policy rate: either set by hand, or by an optional automatic rule that reacts to inflation and unemployment.

## 4. Markets

### 4.1 Goods

- Each seller **posts a price**. Buyers (households, firms buying inputs, merchants) each keep a short list of known sellers per good, typically 3 to 5 (a trait).
- Each purchase goes to the seller on the list that has stock and costs the family least, trouble included: its price, plus up to `sellerPreferenceBp` (25%) for being out of the way or not to the family's taste. Each family sees each seller differently. Firms simply buy from the cheapest. If none has stock, the buyer tries the next, and the shortfall is recorded as unmet demand at that seller (a signal for it to make more and raise prices).
- **Search:** occasionally (a price-sensitivity trait sets how often) a buyer drops its dearest known seller for a random one in town. Customers therefore drift to cheaper sellers over time rather than instantly, which is what lets a firm with a price advantage grow.

### 4.2 Labour

- Firms post vacancies with a wage offer.
- Unemployed people apply to a few firms they know. Employed people sometimes look around (on-the-job search).
- A person accepts the best offer above their reservation wage plus a small cost of switching jobs. Firms hire the most skilled applicants first.
- The unemployed lower their reservation wage week by week. Successful job changers raise it.
- Firms raise their wage offer when vacancies go unfilled and lower it slowly when many apply. **No town-wide wage**: wage levels and spreads emerge.

### 4.3 Credit

Firms ask for loans to fund equipment, inputs, payroll gaps or a new venture. The bank prices or refuses each request individually (section 5.7). Households deposit and withdraw.

### 4.4 Between towns

Merchant firms (traders) buy from sellers in one town and sell to buyers in another, paying hauling labour, travel time and tariffs as now. A trader is one more seller on buyers' lists in the destination town.

## 5. Decisions

Notation: `E[x]` is an agent's expectation, updated each period as `E ← E + a × (observed − E)`, where `a` is that agent's adaptation speed. `u` is a fresh seeded random draw in 0..1. All maths is integer.

### 5.1 Firm: how much to make and how to price it (daily)

```
planned output = E[sales] + (target inventory − inventory) / correction days
target inventory = E[sales] × buffer days          (buffer days: firm trait)
```

Pricing, a rule of thumb many real firms report:

```
if inventory < target and sold out recently:  price ← price × (1 + step × u)
if inventory > target:                         price ← price × (1 − step × u)
price never planned below expected unit cost, unless clearing stock to survive
```

### 5.2 Firm: hiring and firing (daily, acted on weekly)

```
workers needed = planned output / (output per worker × average skill)
value of one more worker = price × output per worker × skill − wage
hire while value > 0 and vacancies < workers needed
let go (last hired first, with notice) while value < 0 or cash cannot cover payroll
```

Firm size is not a setting: it is wherever an extra worker stops paying for themselves.

### 5.3 Household: spending and saving (daily)

```
target wealth = E[monthly income] × patience months      (patience: trait)
spending today = cost of needs at known prices
               + c × (wealth − target wealth) / 30       (draw down or build up savings slowly)
```

Needs are bought first (with substitutes when cheaper per unit of need). The rest goes to wants, with each want's share tilting with how rich the family feels relative to its neighbours (Engel's law, kept from v0.3 but now per family). Anything left is saved or deposited.

### 5.4 Founding a firm (monthly per household with savings)

The household picks one candidate trade at random: a recipe the town can make, or a merchant route. It estimates the venture from what it can see (posted prices, typical wages, input prices and the published accounts of firms already in the trade):

```
expected yearly profit = (E[price] − E[unit cost]) × E[sales it could win]
                         − equipment wear − loan interest
compare with: the founder's wage + bank interest on the capital
found it if expected profit × (1 − risk aversion) > alternatives + required premium
```

There is no shortage rule and no busy rule. A crowded trade simply looks unprofitable, and a fat margin attracts founders. Founders are often wrong, which is realistic. Most new firms in the real world fail within a few years.

### 5.5 Closing a firm (when it can't pay)

When a firm can't meet payroll, bills or loan payments, it:
1. asks its owner for money; the owner pays only if `E[future profit]` beats what that money earns elsewhere;
2. else asks the bank (section 5.7);
3. else shuts down: workers are let go, stock and equipment are sold to whoever bids, creditors are paid in order, the owner gets what's left.

An owner may also close a firm voluntarily when its expected profit stays below the return on its assets elsewhere.

### 5.6 Moving town (occasionally per person or family)

```
gain = E[pay there] × E[chance of a job there] − E[cost of living there]
       − the same at home
move if gain × horizon > moving cost × (1 / mobility trait)   and borders allow
```

Expectations about other towns come from news and from migrants who left (word of mouth), so information spreads with delay.

### 5.7 Bank lending

```
default risk ≈ f(debt / assets, profit history, age of firm, sector failure rate)
rate offered = policy rate + base spread + risk premium(default risk)
lend if   (1 − default risk) × interest > default risk × expected loss
          and the bank's reserves and capital allow
```

### 5.8 Demography

- **Death:** probability rises with age (a standard actuarial curve) and with hunger.
- **Births:** per family, probability depends on the mother's age, the family's wealth and whether needs are met.
- **Inheritance:** money, deposits and firm ownership pass to surviving family members; with nobody left, to the town.
- **Children:** consume needs and don't work. Education (new, optional) raises starting skill and costs the family money and time.

### 5.9 Nature and resources

- **Weather:** yields follow a persistent random process, so good and bad years come in runs. Seasons stay.
- **Depletable resources (optional per recipe):** mines and fisheries draw from a stock that regenerates at a set rate. Over-fishing collapses the catch, and a new ore find (a random event) starts a boom.

### 5.10 Random world events (living world, on by default)

Each event type (drought, fire, epidemic, discovery, flood) has a yearly probability per town, set in the world file and **on by default** (`"randomEvents": true`). One setting, a Studio toggle and a per-event-type switch turn them off, and a scenario can turn them off so a lesson stays controlled. Events are drawn from the world seed, so a run with random events is still exactly repeatable. Scheduled scenario events still work as now.

## 6. Daily step

```
1. scheduled and random events
2. nature: weather, resource regeneration
3. labour market: applications, offers, hires, quits, notices take effect
4. firms plan output and buy inputs from known suppliers
5. production; wages paid (taxes withheld)
6. merchants and traders: buy, travel, sell
7. households shop (needs, then wants); unmet demand recorded at sellers
8. firms update prices, expectations and accounts
9. banks: interest, repayments, defaults; deposits and withdrawals
10. weekly: wage offers, hiring and firing plans, reservation wages
11. monthly: founding decisions, moving decisions, loan reviews, closures
12. yearly: ageing milestones, retirements
13. demography daily, at low probability: births, deaths, inheritance
14. conservation checks; snapshot
```

**Towns side by side (built).** Most of the day's work stays inside one town: the labour market, production and pay, restocking, shopping, weekly reviews, ageing and statistics. Those steps run for all towns at once (`World.EachTown`, `Lanes.cs`).

- Each town has its own random stream, so what one town draws never depends on another.
- A town keeps its own tally of goods and money flows. Payments into accounts that towns share (a nation's treasury, a bank) wait until every town is done, then are added in town order.
- The ledger refuses anything else that would touch shared books during those steps: issuing or retiring money, opening accounts, or paying out of a shared account.
- Loans, closures, births, deaths, marriages, trade, migration, government and war cross town lines, so they run one at a time.

The state hash is therefore the same for any number of threads (tested). The gain is limited by the biggest town.

## 7. What should emerge (and tests that check it)

None of these is coded directly. Each becomes an automated test on the sample worlds that checks the shape, not exact numbers:

| Real-world pattern | Check |
|---|---|
| Firm sizes are skewed: a few large firms, many small ones | top 10% of firms employ over 40% of workers |
| Wealth has a long tail | richest 10% of families hold far more than 10% of wealth; Gini 0.4–0.8 |
| Business cycles | output has recurring ups and downs lasting months, not just daily noise |
| Firm turnover | firms keep opening and closing every year; many young firms fail |
| Unemployment and inflation move against each other | negative correlation over a long run (the Phillips curve) |
| Okun's law | output growth and changes in unemployment move against each other |
| Price dispersion | the same good sells at different prices in the same town, narrowing over time |
| Credit amplifies cycles | lending rises in booms and defaults cluster in busts |

### 7a. Mechanisms that keep slumps and shortages realistic (built)

Each of these is behaviour real economies show, not a cap on outcomes. Each has a world setting so it can be studied or switched off.

| Mechanism | Real-world basis | Setting |
|---|---|---|
| Labour hoarding: healthy firms shed surplus staff over weeks; firms short of cash cut fast | hiring and firing costs; employment adjusts by a fraction of the gap each quarter | `layoffShareBp` (default 1200 a week) |
| Production smoothing: inventory gaps are closed over about a month | firms smooth output against demand noise | built in |
| Firms bid up pay only while another worker earns more than they cost | marginal revenue product bounds the wage a firm will offer | built in |
| Going-concern sales: a failing firm that would pay at today's prices and wages is bought by a local family, debt written off, staff kept | most insolvencies end in a sale or restructuring, not liquidation | built in |
| Own-account work: long-unemployed adults start one-person businesses needing only tools and a week of inputs | about 2% of the US unemployed move into self-employment each month | `selfEmploymentPerMonthBp` (200) |
| New firms start small | US Census BDS: start-ups average about six employees | `startupMaxWorkers` (30) |
| Founders notice what a town visibly lacks | gaps in local supply are the most obvious opportunities | built in |
| Haulage firms start when freight pays and wind up when idle or broke | trade capacity responds to margins | `carrierCapacity` (3000; 0 = off), `carrierSpeedKmPerDay` |
| Hungry families look for substitutes when their staple runs out | substitution under scarcity | from `needs[].substitutes` |
| A good nobody sells is bid up as people go without; the CPI counts only prices paid | shadow prices signal scarcity; statistics measure transactions | built in |
| Shortages let prices run past the usual markup | scarcity pricing | built in |
| Banks price start-up loans from their recent failure record; what they learnt from a loan fades over about two years | credit tightens after waves of failures and eases again as the memory fades | built in |
| Customers weigh more than the price: each family finds each seller up to a quarter dearer for distance and taste | shops a few percent apart in price share a town; one cheap seller does not take it all | `sellerPreferenceBp` (2500; 0 = price alone) |
| An order from another firm that nobody in town can fill counts as a missed sale for the local makers | makers see their order book, not only their till | none |
| Growers of a seasonal good that keeps hold back enough of the harvest to sell evenly until the next one | storage smooths a yearly crop | from `recipes[].seasonalityBp` |
| A closed firm's stock of a good that keeps is auctioned to the shops, makers and users in town, at half the going price or what they can pay | insolvency sales recover part of the value; goods that keep are not dumped | none |
| A site whose crew has gone and whose money has run out is given up before it is finished | unfinished projects are abandoned | none |
| Towns in a slump borrow from the bank's spare reserves, only enough to keep about a month of spending in hand, and repay in good times; while the nation owes, surpluses (town and national) go to repaying it before any rebate or grant | automatic fiscal stabilisers; debt is paid down in booms rather than rolled over forever | `publicBorrowing` (on), `borrowAboveUnemploymentBp` (800) |
| Merchants act on reported shortages: they expect up to half again the going price where buyers go without, and price against the cheapest seller already in town | arbitrage on news of scarcity; competition among sellers | none |
| Where goods sit unsold, the going price is the cheapest offer; a scarcity bid never exceeds a day's pay for one unit | a bid is limited by what buyers can pay | none |
| Mines, wells, fisheries and woodlots with a deposit stay where the deposit is; other know-how spreads across a nation | resources are local | `canBuild` |
| Idle adults grow some staple food at home | home production as a fallback | `subsistence` |
| Lorries and ships burn transport fuel by the km, fill up before loading and keep a reserve for the way home; with no fuel for sale they stay put | freight runs on oil, which has no short-run substitute | `transportFuel` |
| Ships use only sea lanes, lorries only roads; haulage per unit falls with vehicle size and speed | bulk shipping is far cheaper per tonne-km than road | `routes[].sea`, `traders[].sea`, `shipCapacity` |
| Wells, mines and plants take months to build; their crew is paid meanwhile, the construction loan is not repaid early and no dividends are paid until they produce | supply responds to high prices only after a lag (new US wells took 1–2 years) | `recipes[].buildDays` |
| Export orders a carrier cannot fill count as missed sales for the local makers, so they expand for buyers abroad | firms see foreign demand as orders | none |
| Merchants sell at the going price, not at a shortage price, so prices cannot ratchet on their own asks | competition among sellers | none |
| A firm losing money because a unit now costs more to make raises its price a step a day while it is not overstocked | cost-push pricing; dearer energy and pay pass into prices | none |
| A shop raises the price of a scarce good only while it still sells some; an empty shelf is not a signal to raise the tag | shops price against their own sales | none |
| A carrier buys only stock beyond what the seller keeps for its own customers, and never keeps back more than the good lasts | perishables are traded fresh | none |
| A world can open with price gaps between towns (dearer imports far from the source) | trade has already settled before the run starts | `towns[].market.prices` |
| Mines and wells run flat out and store their output; they cut back only when storage is full | extraction is capital-heavy and runs near capacity (US fields from 1972) | `commodityStorageDays` |
| A plant can restaff the capacity it has at once, take over shut-in wells in town, or order more, which produces only after the build time; idle capacity decays over a year or two | new capacity needs drilling; shut-in wells reopen quickly | `recipes[].buildDays` |
| One person on their own account cannot sink a well, open a mine or start anything else that takes time to build | extraction needs a crew and a loan | none |
| A closed mine or well stays as shut-in capacity that the next firm reopens without building | shut-in production returns when prices recover | none |
| Pay follows local inflation at firms that can afford it; the offer to new staff drifts down in a slack market | cost-of-living rises; new hires' pay is more cyclical than incumbents' | `wageIndexationBp` |
| Shops take discounted cargo in bulk (up to four times their usual stock) | buyers stock up on a deal | none |
| A carrier puts at most half its cash into one load | merchants keep working capital | none |
| No ship or lorry sets out for a town with no fuel on sale without enough fuel to come back | carriers avoid dry ports | none |
| A carrier counts only cargo heading to a town as supply for it, and expects to sell up to four times the recent volume when it can undercut the going price there | arbitrage grows volume where the price gap is wide | none |
| With nothing in stock at a source, a carrier places an order with its makers; a maker with no staff that gets orders quotes up to its normal cost plus its top markup | orders signal demand to idle producers | none |

## 8. World file

- **Kept:** currency, goods (including spoilage), recipes, needs and substitutes, wants, nations and banks, towns, routes, events and scenarios.
- **Strata become templates.** `population`, `workforce` and `cash` stay, and generate individual people. Optional new fields:

  ```jsonc
  { "id": "labourers", "population": 300, "workforce": 170, "cash": 2400000,
    "cashSpreadBp": 6000,          // spread of family wealth
    "skill": { "mean": 10000, "spreadBp": 2000 },
    "ageProfile": "young" }        // or explicit age bands
  ```

- **Firms** keep their fields. `maxWorkers` becomes the starting headcount, no longer a cap.
- **The market till** becomes a merchant firm automatically.
- **New `traits` block** in settings: the spread of each human trait (means and widths), with sensible defaults.
- v0.3 rule settings (entry and exit thresholds, expand and shrink utilisation, wage authority) no longer exist. The validator names each one it finds and says what replaced it.

> **Decided:** the RLife engine **replaces** the v0.3 engine completely. v0.3 is left behind as the old base: it stays available from its git tag and NuGet version, but v0.4 ships only the agent engine. v0.3 world files still load (strata become people templates, the till becomes a merchant, firms keep their recipes), and the old lessons are rebuilt for RLife.

## 9. Studio and report

- **Distributions:** histograms of wealth, wages, firm size and age; Lorenz curve; Gini over time.
- **Macro dashboard:** real output, inflation rate, unemployment rate, average wage, number of firms, lending. Cycles get a 30-day smoothed line so trends show through the noise.
- **Life stories:** click a person or firm to see its history (jobs, wages, moves; or founding, growth, loans, death of the firm).
- **Realism checks** panel: the section 7 checks with pass or fail, so students can see the model behave like an economy.
- **Trait sliders:** the spreads of human traits replace most of the old rule sliders.

## 10. Library API (for games)

Kept: `World.Load`, `StepDay`, `Run`, `Buy`/`Sell`/`Pay`, events, `Snapshot`, `StateHash`. New:

- `world.People`, `world.Firms`, `town.Sellers(good)` (posted prices), `person.History`
- Player as an agent: the player can be hired, found a firm, take a loan, or be a seller on buyers' lists.

`town.Market.Price(good)` still works and returns the town's average posted price, so v0.3 game code keeps compiling.

## 10a. Using RLife on real places

To be applied in the real world, a model has to start from real data, show how well it reproduces what actually happened, and be honest about uncertainty. RLife builds all three in.

### Calibration: start from real data (command: `econoline calibrate`)

- **Data templates:** plain CSV files a user fills from public statistics (census, labour force surveys, household budget surveys, business registers, price indices):
  - population by age band and household size
  - income and wealth distribution (deciles are enough)
  - employment by sector, average wages by sector
  - number of firms by sector and size band
  - consumer prices for a basket of goods, and household budget shares
  - interest rate, tax rates, benefits
- **`econoline calibrate data/ --out world.json`** builds a world whose starting people, families, firms and prices match those numbers, filling gaps with documented defaults.
- **Trait fitting:** a search adjusts the uncertain behavioural traits (for example how fast people adjust expectations) until a baseline run reproduces the data's levels and its year-on-year movement (unemployment, inflation, firm turnover). The fitted values and how well they fit are reported, not hidden.
- **Units:** real currency and real places. One simulated person can stand for many real people (a scale factor), so a city of 200,000 runs as 5,000 agents.

### Validation: does it reproduce reality?

- **Patterns:** the section 7 checks (firm sizes, wealth tail, cycles, Phillips curve, Okun's law).
- **Backcasting:** calibrate to a past year, apply a known historical shock (a plant closure, a tax change, a price spike), and compare the simulated direction and size of change with what actually happened. Each worked example is published with its data and its score.
- **A validation report** for every calibrated world: which checks pass, where the model is weak.

### Uncertainty: ranges, not answers

- **Ensembles:** `econoline run --runs 50` repeats a scenario across seeds, and the report shows the median and the 10–90% range of each measure for the world and each nation (built: `Ensemble`). Still to come: sampling traits within their fitted uncertainty, and the chance of key outcomes ("unemployment above 8% in 31 of 50 runs").
- **Sensitivity:** a "what drives this?" analysis varies each trait and setting in turn and ranks which ones change a chosen result most. It shows users which assumptions their conclusion rests on.
- **Comparisons:** policies are always compared against a baseline run with the same seeds, so the difference reflects the policy and not luck.

### Transparency

- Every decision rule is documented in plain language and linked from the Studio.
- **Life stories** and the news feed explain individual outcomes ("Ana lost her job when the mill closed, moved to Crossway, and found work six weeks later").
- Every run records its inputs, version, seeds and fitted traits, so anyone can reproduce and audit it. It stays open source (MIT).

### Responsible use

- No single-number forecasts in the default report; ranges and assumptions are always shown.
- A plain-language "limits of this model" panel: what it leaves out (for example a shadow economy, or housing and politics when those parts are off) and why that matters for the question.
- Data stays on the user's machine: calibration reads local files, and nothing is uploaded.

## 10b. Historical replication: the 1973 oil shock

The first worked example, and the benchmark RLife is judged against.

**Why this shock:** almost everyone has heard of it. It is a clean, dated, external event. Its effects are well documented in public statistics. And it tests most of what RLife models at once: prices, wages, jobs, firm failures, interest rates and household budgets. It also produced *stagflation* (rising prices and rising unemployment together), which simple rule-based models struggle to generate. If RLife produces stagflation from individual decisions alone, that is strong evidence it captures something real.

**What happened (the targets).** All figures are approximate and will be checked against primary sources (BLS for prices and unemployment, BEA for output, the Federal Reserve for rates, EIA for oil prices) before they become test tolerances:

| Measure (United States) | Before | During and after |
|---|---|---|
| Crude oil price | about $3 a barrel (mid-1973) | about $12 by early 1974, roughly 4x |
| Consumer price inflation | about 6% (1973) | about 11% in 1974, peaking near 12% late in the year |
| Unemployment | about 4.8% (late 1973) | about 9% by May 1975 |
| Real output | growing about 5% (1973) | falling slightly in 1974 and 1975 |
| Policy interest rate | about 10% | above 12% in mid-1974, then cut sharply in 1975 |
| Households | | petrol queues and rationing, sharp falls in car sales, real wages falling |

**How the conditions are set up:**

- **World:** a stylised oil-importing nation, a scale model of the US economy at 12,500 people (1 agent ≈ 17,000 real people). It is calibrated from 1972–73 data templates: age structure, income distribution, employment by sector, firm sizes, household budget shares (energy about 6–8%), prices, taxes and rates.
- **Energy as a real good:** a `fuel` good used by households (heating, transport) and as an input in most recipes, at realistic cost shares (high for transport, chemicals and farming; low for services). There is limited short-run substitution (fuel can't be swapped quickly) and more over time (insulation, efficient equipment, as substitutes that need investment).
- **Domestic and foreign supply:** domestic oil firms with a capacity limit (output was near its peak), plus a foreign exporting nation whose traders supply the rest of the fuel (about a third of the total).
- **The shock, as events (October 1973 to March 1974):**
  - the exporting nation embargoes: its traders stop selling for five months (`closeRoute` from the exporter, or an `embargo` event)
  - it raises its export price about fourfold (new `exportPrice` event: the foreign nation's merchants post that price)
  - optionally, the government caps petrol prices and rations fuel (new `priceCap` and `ration` events). Price controls are what caused the real queues.
- **Monetary policy:** the policy rate follows the historical path as scheduled `interestRate` events, or an alternative run uses the automatic rule, to show how policy changes the outcome.

**Pass criteria (on a 50-run ensemble, 1972–1976):**
- the direction of every target measure matches;
- the median peak inflation and unemployment fall within the stated ranges once the figures are checked (provisionally: inflation peaks between 7% and 16%, unemployment rises by 2 to 6 points, with the unemployment peak lagging the inflation peak);
- inflation and unemployment rise **together** in most runs (stagflation emerges, it is not scripted);
- firm failures cluster in energy-heavy sectors.

**What learners can then do:** re-run history with different choices, such as no price controls, an earlier rate rise, a domestic production boost, or efficiency subsidies. Then compare ranges against the baseline replication. Write-ups state clearly that these are model counterfactuals, not facts about history.

**Second example (later):** the Black Death in 14th-century England, for demography. The population fell by a third or more, real wages roughly doubled over the following decades, and laws tried to cap wages. It tests births, deaths, inheritance and labour scarcity.

## 11. Build plan

| Phase | Delivers | Done when |
|---|---|---|
| 1. People and jobs | individual people and families; labour market; firm hiring and firing and own wages; households buying from the existing till | sample runs conserved; wage spread and unemployment emerge; no town wage authority |
| 2. Prices and shops | firm-posted prices; buyer lists and search; merchants replace the till; traders as merchants | price dispersion and drift to cheaper sellers; firm sizes skew |
| 3. Firm life and credit | founding, closing, owner funding; per-loan bank risk pricing | turnover every year; credit cycle visible; realism tests for firms pass |
| 4. Lives and places | ageing, births, deaths, inheritance, individual migration; weather runs; optional resources and random events | demographic and wealth-tail tests pass |
| 5. Studio and report | distributions, macro dashboard, life stories, realism checks, trait sliders; docs and lessons rewritten | all lessons run on the agent engine and show their effect |
| 6. Real-world toolkit | data templates and `calibrate`, trait fitting, ensembles with ranges, sensitivity analysis, validation report, the historical shock replication (section 10b) | the 1973 oil shock replication reproduces the direction and rough size of the real effects across an ensemble, and its report shows ranges |

Each phase is shippable on its own and keeps every test green.

## 12. Risks

- **Instability:** emergent systems can spiral (deflation traps, mass bankruptcy). Mitigation: every decision has a sound fallback (owners fund only if it's worth it, banks keep capital), plus long-run stress tests across many seeds as part of the test suite.
- **Speed:** 12,500 to 50,000 agents each doing list searches. Mitigation: arrays of plain structs instead of objects for people, small buyer lists, weekly or monthly decisions where real people decide that rarely, and no allocation in the daily loop.
- **Explainability:** emergent results are harder to explain. Mitigation: life stories, the news feed, and the realism checks panel.

## 13. Decisions (agreed 2026-12-13)

1. **Households:** families.
2. **Engine:** RLife fully replaces the v0.3 engine; v0.3 is left behind as the old base (git tag `v0.3.0`). No `engine` switch.
3. **Scale:** the sample has 12,500 people; worlds of up to 50,000 people are supported.
4. **Skills and education:** basic skills and on-the-job learning in phase 1 (they are needed for wage differences from the start); education (schooling costs families money and time, raises starting skill) in phase 4.
5. **Random world events:** on by default, with a global switch, a Studio toggle and per-event-type switches so they can be removed or customised.
6. **Historical replication:** the 1973 oil shock (section 10b).
7. **Naming:** the command, package and project stay `econoline` / Econoline. RLife is only the name of the v0.4 pivot.
