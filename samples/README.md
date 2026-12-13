# Samples

- `two-nations/world.json` - the flagship world. **Valley Compact**: Fairfield (farming), Ironridge (mining and smithing), Crossway (weaving and trade). **Highland League**: Saltmere (fishing port) and Stonegate (peat and wool), whose people also need peat. Three strata per town, tariffs on two border crossings.
- `two-nations/scenarios/` - lessons: `money-printing`, `tariff-war`, `minimum-wage`, `famine`, `plague`, `border-closure`. Each file explains what to watch.
- `three-towns/world.json` - a smaller one-nation world (the Valley towns only).
- `three-towns/scenarios/drought.json` - a two-month drought and a relief payment.
- `three-towns/scenarios/policy.json` - a tax hike, a minimum wage and a flooded route.

```bash
dotnet run --project src/Econoline.Cli -- studio samples/two-nations/world.json
dotnet run --project src/Econoline.Cli -- run samples/two-nations/world.json --scenario samples/two-nations/scenarios/tariff-war.json --out out-tariffs
```
