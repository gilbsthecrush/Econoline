# Samples

- `three-towns/world.json` - Fairfield (farming), Ironridge (mining and smithing) and Crossway (weaving and trade), three strata each.
- `three-towns/scenarios/drought.json` - a two-month drought and a relief payment.
- `three-towns/scenarios/policy.json` - a tax hike, a minimum wage and a flooded route.

```bash
dotnet run --project src/Econoline.Cli -- run samples/three-towns/world.json --out out
dotnet run --project src/Econoline.Cli -- run samples/three-towns/world.json --scenario samples/three-towns/scenarios/policy.json --out out-policy
```
