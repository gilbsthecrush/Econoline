# War (v0.5)

War is a module of its own (`src/Econoline/War.cs`). It uses the same machinery as the rest of the economy: armies have accounts in the conserved `Ledger`, stockpiles in the `GoodsLedger`, and soldiers are the world's own people. Nothing is created or destroyed outside logged channels. Printing money is a `Ledger.Issue` with a log entry; goods destroyed in fighting are `Consume` calls counted in `WarDamage`.

The module is inert until it is used. A world with no `army` on any nation and no war events draws no extra random numbers and runs exactly as before. `settings.war.enabled: false` switches it off: war events then fail validation and the API calls throw.

## The pieces

Each piece is a building block that also works on its own: a draft without a war, a blockade without battles, war bonds in peacetime.

| Piece | What it does | Real-world basis |
|---|---|---|
| **Army** | An agent with a cash account, a depot (at home) and a field store (with the soldiers). It belongs to a nation and is created by `nations[].army` or on the first `mobilize`. | |
| **Draft** | Men aged 18 to `draftMaxAge` (and women, with `draftWomen`) leave their jobs to reach `draftBp` of the nation's workforce, at most `mobilisePerWeekBp` of the target a week. Soldiers drop out of the labour market, unemployment benefit, home production and pairing. A partner away at war lowers births. | The US took about 18 months to reach 12 million in uniform (1940–42). |
| **Pay** | Each soldier earns `payBp` of the local wage, paid to his family. | US privates earned about half a factory wage in 1943. |
| **Procurement** | The army buys `supplyDays` of rations (by default the world's needs, `rationBp` of a civilian ration) plus equipment and munitions in its nation's markets, at market prices, shared between towns by population. | Military demand drains civilian markets and raises prices. |
| **Supply line** | Supplies move from the depot to the field army along a path through towns the nation controls, burning transport fuel. A cut line starves the army. | |
| **War finance** | The treasury pays first. At war, or while mobilising or demobilising, the gap is met by `warFinance`: `tax` (a levy on the town treasuries), `bonds` (war loans from the bank, plus bond drives that sell bonds to families) or `print` (new money). | Britain 1939–45 paid about half by taxes; the US borrowed more; Germany 1914–18 and the Confederacy printed. |
| **Campaigns** | An army marches (`marchKmPerDay`) to its objective, fights armies it meets and besieges towns. | |
| **Combat** | Strength is soldiers × equipment × supplies × morale × luck, times `defenceBonusBp` for a defender in its own town. Each day of battle costs each side `casualtyPerDayBp` × the enemy's strength over its own. `killedShareBp` of casualties die; the wounded go home with lower skill. | Dupuy: 1–3% casualties a day in battle; killed to wounded about 1:3; attackers need roughly 3:1 odds. |
| **Morale and desertion** | Morale rises at rest and falls with losses, hunger and unpaid wages. Below `retreatMoraleBp`, or when an army has lost 60% of its strength, it retreats and does not attack again for 90 days. Hungry, unpaid or broken armies lose `desertionPerDayBp` a day. | |
| **Siege** | A town is held by a garrison (`garrisonBp` of its people) for up to `siegeDays`. Its routes are cut, stock and equipment are destroyed (`damagePerDayBp`), firms are destroyed (`firmLossPerDayBp`), civilians die (`civilianDeathPpmPerDay`) and families flee (`fleePerDayBp`). | |
| **Capture** | Depends on the war's goal: `raid` loots `lootBp` of the market's stock and goes home; `siege` occupies the town, which then pays `tributeBp` of its taxes to the occupier and none to its own nation; `conquer` annexes it. | |
| **Fronts** | Routes between nations at war close to trade and migration. | |
| **Blockade** | A nation blockades another's routes for a time. Carriers who run it lose `bp` of their cargoes to the blockader's army, so they run it only when prices make it worth the risk. | The Allied blockade of Germany 1914–19; the Union blockade of the Confederacy. |
| **Public debt** | Interest the treasury cannot pay is added to the debt. After `defaultAfterMonths` months unpaid, while the bank cannot carry it, the nation defaults and `defaultHaircutBp` of its debt and bonds is written off. | |
| **Peace** | Ends the war and the blockade, can cede a town, and can set reparations paid daily over `days`. Soldiers go home at `demobilisePerWeekBp` of the excess a week. | The US brought about 12 million home within about a year of 1945. |

## The border-war sample

Riverland and Eastmark share a border; Freeport is neutral. Eastmark has half the farms and more coal, so it feeds itself by buying grain from Freeport and Riverland. Eight lessons in `samples/border-war/scenarios/` each isolate one effect. Results from one seed (1,080 days, Eastmark against its peacetime baseline):

| Lesson | Effect seen |
|---|---|
| 1. Guns versus butter | Riverland calls up 20% of its workforce. Unemployment falls and prices rise about 20% while the army buys. After demobilisation unemployment overshoots for a year as the soldiers look for work. |
| 2–4. Paying for war | Eastmark's prices by day 720: about +14% with taxes, +32% with borrowing, +66% with printing. Printing leaves the least debt. |
| 5. Blockade | Smugglers run Riverland's blockade only on big price gaps; some cargoes are seized. |
| 6. Refugee crisis | Ironhill is besieged and conquered; about 2,000 people flee into the rest of Riverland. |
| 7. War of attrition | Both sides attack and fail in turn. More than 1,000 soldiers are killed on each side and several thousand wounded; both nations end deep in debt or inflation. |
| 8. Post-war recovery | After the treaty Riverland pays reparations and Eastmark keeps Ironhill. Watch the slow return of the demobilised to work. |

## Limits

- One army per nation, moving as one body. There are no separate fronts, navies, air power or technology races.
- Combat is a strength ratio, not a tactical model. Luck is a random draw each day of battle.
- No conscription of industry: firms are not ordered to make arms. The army buys at market prices, and makers expand only because the demand is profitable.
- Morale reflects pay, food and battle; it does not include ideology or politics.
