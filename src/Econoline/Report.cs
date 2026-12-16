using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Econoline
{
    /// <summary>Writes a run's history as CSV files and a single self-contained, offline HTML report.</summary>
    public static class Report
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Writes every CSV and report.html into <paramref name="dir"/>. Needs <see cref="World.KeepHistory"/> to have been on.</summary>
        public static void WriteAll(World world, string dir, Ensemble ensemble = null)
        {
            Directory.CreateDirectory(dir);
            WriteCsvs(world, dir);
            if (ensemble != null)
                Csv(dir, "ranges.csv", "day,area,measure,low_10pct,median,high_90pct", ensemble.Areas.SelectMany(a => a.Ranges.SelectMany(r => Enumerable.Range(0, ensemble.Days).Select(i =>
                    L(i + 1, a.Id ?? "world", r.Key, r.Value.Low[i], r.Value.Middle[i], r.Value.High[i])))));
            File.WriteAllText(Path.Combine(dir, "report.html"), Html(world, ensemble), new UTF8Encoding(false));
        }

        public static void WriteCsvs(World world, string dir)
        {
            var h = world.History;
            Csv(dir, "prices.csv", "day,town,good,retail,wholesale,bid", h.SelectMany(d => d.Towns.SelectMany(t => t.Goods.Select(g => L(d.Day, t.Id, g.Good, g.Retail, g.Wholesale, g.Bid)))));
            Csv(dir, "stock.csv", "day,town,good,stock,target,sold,bought", h.SelectMany(d => d.Towns.SelectMany(t => t.Goods.Select(g => L(d.Day, t.Id, g.Good, g.Stock, g.Target, g.Sold, g.Bought)))));
            Csv(dir, "employment.csv", "day,town,workforce,employed,unemployed,vacancies,unemployment_pct,public_workers,wage_per_day,cpi,inflation_pct", h.SelectMany(d => d.Towns.Select(t => L(d.Day, t.Id, t.Workforce, t.Employed, t.Unemployed, t.Vacancies, P(t.UnemploymentBp), t.PublicWorkers, t.Wage, t.Cpi, P(t.InflationBp)))));
            Csv(dir, "wages.csv", "day,town,wage_per_hour", h.SelectMany(d => d.Towns.Select(t => L(d.Day, t.Id, t.Wage))));
            Csv(dir, "households.csv", "day,town,cohort,population,workforce,cash,cash_per_head,income,spent,discretionary,need_units,unmet_units,births,deaths,migrated_in,migrated_out,moved_up,moved_down,deposit", h.SelectMany(d => d.Towns.SelectMany(t => t.Households.Select(x => L(d.Day, t.Id, x.Id, x.Population, x.Workforce, x.Cash, x.CashPerHead, x.Income, x.Spent, x.Discretionary, x.NeedUnits, x.UnmetUnits, x.Births, x.Deaths, x.MigratedIn, x.MigratedOut, x.MovedUp, x.MovedDown, x.Deposit)))));
            Csv(dir, "treasury.csv", "day,town,nation,treasury,tax_today,public_payroll,till_cash", h.SelectMany(d => d.Towns.Select(t => L(d.Day, t.Id, t.Nation ?? "", t.Treasury, t.TaxToday, t.PublicPayroll, t.TillCash))));
            Csv(dir, "nations.csv", "day,nation,treasury,population,tariff_bp,open_borders,tariffs_collected,export_levies,public_debt", h.SelectMany(d => d.Nations.Select(n => L(d.Day, n.Id, n.Treasury, n.Population, n.TariffBp, n.OpenBorders, n.TariffsCollected, n.ExportLevies, n.PublicDebt))));
            Csv(dir, "firms.csv", "day,firm,town,kind,recipe,good,owner,workers,vacancies,wage_offer,price,output,revenue,cost,profit,cash,unsold,equipment,productivity_bp,utilisation_bp,debt,founded_day,owners,know_how_bp", h.SelectMany(d => d.FirmList.Select(f => L(d.Day, f.Id, f.Town, f.Kind, f.Recipe ?? "", f.Good ?? "", f.Owner ?? "", f.Workers, f.Vacancies, f.WageOffer, f.Price, f.Output, f.Revenue, f.Cost, f.Profit, f.Cash, f.Unsold, f.Equipment, f.ProductivityBp, f.UtilisationBp, f.Debt, f.FoundedDay, f.Owners, f.KnowHowBp))));
            Csv(dir, "trades.csv", "day,trader,action,town,destination,good,quantity,unit_price,total", world.TradeLog.Select(e => L(e.Day, e.Trader, e.Action, e.Town, e.Destination ?? "", e.Good, e.Quantity, e.UnitPrice, e.Total)));
            Csv(dir, "traders.csv", "day,trader,location,destination,days_left,cash,cargo_units,fuel", h.SelectMany(d => d.Traders.Select(x => L(d.Day, x.Id, x.Location, x.Destination ?? "", x.DaysLeft, x.Cash, x.CargoUnits, x.Fuel))));
            Csv(dir, "banks.csv", "day,nation,bank,cash,deposits,loans,equity,policy_rate_bp,lent_today,written_off_today,defaults,loan_count,unpaid_withdrawals", h.SelectMany(d => d.Banks.Select(b => L(d.Day, b.Nation, b.Name, b.Cash, b.Deposits, b.Loans, b.Equity, b.PolicyRateBp, b.LentToday, b.WrittenOffToday, b.Defaults, b.LoanCount, b.UnpaidWithdrawals))));
            if (world.Armies.Count > 0 || world.Wars.Count > 0)
                Csv(dir, "war.csv", "day,nation,soldiers,army_target,draft_bp,location,goal,morale_pct,supply_pct,cut_off,in_battle,army_cash,killed,wounded,deserted,civilian_war_deaths,refugees_out,war_bonds,public_debt,money_printed,war_spending,reparations_paid,reparations_received,defaults,at_war_with",
                    h.SelectMany(d => d.Nations.Select(n => L(d.Day, n.Id, n.Soldiers, n.ArmyTarget, n.DraftBp, n.ArmyLocation ?? "", n.ArmyGoal ?? "", P(n.MoraleBp), P(n.SupplyBp), n.CutOff, n.InBattle, n.ArmyCash, n.Killed, n.Wounded, n.Deserted, n.CivilianWarDeaths, n.RefugeesOut, n.Bonds, n.PublicDebt, n.MoneyPrinted, n.WarSpending, n.ReparationsPaid, n.ReparationsReceived, n.Defaults, n.AtWarWith ?? ""))));
            if (h[0].Modules != null)
            {
                var ms = world.Measures.Where(m => m.Module != null).ToList(); var areas = new[] { "world" }.Concat(world.Nations.Select(n => n.Id)).Concat(world.Towns.Select(t => t.Id)).ToArray();
                Csv(dir, "modules.csv", "day,area," + string.Join(",", ms.Select(m => m.Name)), h.SelectMany(d => d.Modules.Select((row, a) => L(new object[] { d.Day, areas[a] }.Concat(row.Cast<object>()).ToArray()))));
            }
            Csv(dir, "news.csv", "day,kind,town,nation,text,cause", world.News.Select(n => L(n.Day, n.Kind, n.Town ?? "", n.Nation ?? "", n.Text, n.Cause ?? "")));
            Csv(dir, "events.csv", "day,type,label,detail", world.EventLog.Select(e => L(e.Day, e.Type, e.Label ?? "", e.Detail)));
            Csv(dir, "conservation.csv", "day,total_money,money_issued,money_ok,goods_ok,output_value,error", h.Select(d => L(d.Day, d.TotalMoney, d.MoneyIssued, d.MoneyConserved, d.GoodsConserved, d.OutputValue, d.ConservationError ?? "")));
        }

        static string P(int bp) => (bp / 100.0).ToString("0.00", Inv);

        static string L(params object[] v)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < v.Length; i++)
            {
                if (i > 0) sb.Append(',');
                string s = v[i] is IFormattable f ? f.ToString(null, Inv) : v[i]?.ToString() ?? "";
                if (v[i] is bool b) s = b ? "true" : "false";
                if (s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0) s = "\"" + s.Replace("\"", "\"\"") + "\"";
                sb.Append(s);
            }
            return sb.ToString();
        }

        static void Csv(string dir, string name, string header, IEnumerable<string> lines)
        {
            using (var w = new StreamWriter(Path.Combine(dir, name), false, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.WriteLine(header);
                foreach (var l in lines) w.WriteLine(l);
            }
        }

        // ------------------------------------------------------------------ HTML

        /// <summary>The run as plain data (money in major units), ready to serialise for the report renderer or a UI.</summary>
        public static Dictionary<string, object> Data(World world, Ensemble ensemble = null)
        {
            var h = world.History;
            if (h.Count == 0) throw new InvalidOperationException("No history recorded: set world.KeepHistory = true before running.");
            double major = Math.Max(1, world.Definition.Currency.MinorPerMajor);
            var last = h[h.Count - 1]; var first = h[0];
            long need = h.Sum(d => d.Towns.Sum(t => t.NeedUnits)), unmet = h.Sum(d => d.Towns.Sum(t => t.UnmetUnits));
            return new Dictionary<string, object>
            {
                ["name"] = world.Name,
                ["currency"] = world.Definition.Currency.Name,
                ["symbol"] = world.Definition.Currency.Symbol,
                ["days"] = h.Select(d => d.Day).ToArray(),
                ["goods"] = world.Goods.Select(g => g.Name).ToArray(),
                ["events"] = world.EventLog.Select(e => new Dictionary<string, object> { ["day"] = e.Day, ["type"] = e.Type, ["label"] = e.Label, ["detail"] = e.Detail, ["planned"] = e.Planned }).ToArray(),
                ["summary"] = new Dictionary<string, object>
                {
                    ["moneyOk"] = h.All(d => d.MoneyConserved), ["goodsOk"] = h.All(d => d.GoodsConserved),
                    ["totalMoney"] = last.TotalMoney / major, ["startMoney"] = first.TotalMoney / major,
                    ["avgOutput"] = h.Average(d => (double)d.OutputValue) / major,
                    ["trips"] = world.TradeLog.Count(e => e.Action == "buy"),
                    ["population"] = last.Towns.Sum(t => t.Population), ["startPopulation"] = world.Definition.Towns.Sum(t => t.Households.Sum(x => x.Population)),
                    ["employment"] = last.Towns.Sum(t => (double)t.EmploymentBp * t.Workforce) / Math.Max(1, last.Towns.Sum(t => (double)t.Workforce)) / 100.0,
                    ["needsMet"] = need == 0 ? 100.0 : 100.0 - unmet * 100.0 / need,
                    ["hash"] = world.StateHash(),
                    ["gini"] = Math.Round(Gini(last), 3), ["startGini"] = Math.Round(Gini(first), 3),
                    ["firms"] = last.Towns.Sum(t => t.Firms), ["firmsOpened"] = last.Towns.Sum(t => t.FirmsOpened), ["firmsClosed"] = last.Towns.Sum(t => t.FirmsClosed),
                    ["technology"] = last.TechnologyBp / 100.0,
                },
                ["world"] = new Dictionary<string, object>
                {
                    ["money"] = h.Select(d => d.TotalMoney / major).ToArray(),
                    ["output"] = h.Select(d => d.OutputValue / major).ToArray(),
                    ["trades"] = h.Select(d => (double)d.TradeLegsToday).ToArray(),
                    ["population"] = h.Select(d => d.Towns.Sum(t => t.Population)).ToArray(),
                    ["gini"] = h.Select(d => Math.Round(Gini(d), 3)).ToArray(),
                    ["firms"] = h.Select(d => (double)d.Towns.Sum(t => t.Firms)).ToArray(),
                    ["spoiled"] = h.Select(d => d.Spoiled.Sum(kv => kv.Value * world.Goods.First(g => g.Id == kv.Key).BasePrice) / major).ToArray(),
                    ["technology"] = h.Select(d => d.TechnologyBp / 100.0).ToArray(),
                },
                ["ranges"] = ensemble == null ? null : RangeData(ensemble),
                ["war"] = WarData(world, h, major),
                ["modules"] = ModuleData(world, h),
                ["news"] = world.News.Select(n => new Dictionary<string, object> { ["day"] = n.Day, ["kind"] = n.Kind, ["town"] = n.Town, ["nation"] = n.Nation, ["text"] = n.Text, ["cause"] = n.Cause }).ToArray(),
                ["goals"] = world.Goals.Select(g => new Dictionary<string, object> { ["label"] = g.Label, ["kind"] = g.Definition.Kind, ["measure"] = g.Definition.Measure, ["min"] = g.Definition.Min, ["max"] = g.Definition.Max, ["until"] = g.Definition.Until, ["status"] = g.Status.ToString().ToLowerInvariant(), ["value"] = Math.Round(g.Value, 2), ["day"] = g.DecidedDay }).ToArray(),
                ["nations"] = world.Nations.Select((n, ni) => new Dictionary<string, object>
                {
                    ["id"] = n.Id, ["name"] = n.Name, ["tariffBp"] = n.TariffBp, ["openBorders"] = n.OpenBorders, ["tariffsCollected"] = n.TariffsCollected / major, ["exportLevies"] = n.ExportLevies / major, ["publicDebt"] = n.PublicDebt / major,
                    ["treasury"] = h.Select(d => d.Nations[ni].Treasury / major).ToArray(),
                    ["tariffs"] = h.Select((d, di) => (d.Nations[ni].TariffsCollected - (di == 0 ? 0 : h[di - 1].Nations[ni].TariffsCollected)) / major).ToArray(),
                    ["population"] = h.Select(d => d.Nations[ni].Population).ToArray(),
                    ["towns"] = world.Towns.Where(t => t.Nation == n).Select(t => t.Id).ToArray(),
                    ["series"] = NationSeries(world, h, n.Id, major),
                    ["bank"] = n.Bank == null ? null : new Dictionary<string, object>
                    {
                        ["name"] = n.Bank.Name, ["writtenOff"] = n.Bank.WrittenOff / major, ["defaults"] = n.Bank.Defaults, ["lentTotal"] = n.Bank.LoansMade / major,
                        ["deposits"] = h.Select(d => d.Banks.Where(b => b.Nation == n.Id).Sum(b => b.Deposits) / major).ToArray(),
                        ["loans"] = h.Select(d => d.Banks.Where(b => b.Nation == n.Id).Sum(b => b.Loans) / major).ToArray(),
                        ["cash"] = h.Select(d => d.Banks.Where(b => b.Nation == n.Id).Sum(b => b.Cash) / major).ToArray(),
                        ["rate"] = h.Select(d => d.Banks.Where(b => b.Nation == n.Id).Select(b => b.PolicyRateBp / 100.0).DefaultIfEmpty(0).First()).ToArray(),
                    },
                }).ToArray(),
                ["towns"] = world.Towns.Select((t, ti) => new Dictionary<string, object>
                {
                    ["id"] = t.Id, ["name"] = t.Name, ["nation"] = t.Nation?.Id,
                    ["population"] = t.Population, ["workforce"] = t.Workforce, ["firms"] = t.Firms.Count,
                    ["needs"] = (t.needDefs ?? new List<NeedDefinition>()).Select(n => world.Goods.FirstOrDefault(g => g.Id == n.Good)?.Name ?? n.Good).ToArray(),
                    ["priceIndex"] = world.Goods.Where(g => h.Count(d => d.Towns[ti].Goods[g.Index].Sold > 0) * 4 >= h.Count).Select(g => new Dictionary<string, object>
                    {
                        ["g"] = g.Index,
                        ["v"] = h.Select(d => Math.Round(d.Towns[ti].Goods[g.Index].Retail * 100.0 / g.BasePrice, 1)).ToArray(),
                    }).ToArray(),
                    ["employment"] = h.Select(d => d.Towns[ti].EmploymentBp / 100.0).ToArray(),
                    ["unemploymentRate"] = h.Select(d => d.Towns[ti].UnemploymentBp / 100.0).ToArray(),
                    ["inflation"] = h.Select(d => d.Towns[ti].InflationBp / 100.0).ToArray(),
                    ["publicService"] = h.Select(d => d.Towns[ti].PublicServiceBp / 100.0).ToArray(),
                    ["wage"] = h.Select(d => d.Towns[ti].Wage / major).ToArray(),
                    ["strata"] = last.Towns[ti].Households.Select(x => x.Name).ToArray(),
                    ["cashPerHead"] = last.Towns[ti].Households.Select((x, hi) => h.Select(d => d.Towns[ti].Households[hi].CashPerHead / major).ToArray()).ToArray(),
                    ["strataPop"] = last.Towns[ti].Households.Select((x, hi) => h.Select(d => d.Towns[ti].Households[hi].Population).ToArray()).ToArray(),
                    ["treasury"] = h.Select(d => d.Towns[ti].Treasury / major).ToArray(),
                    ["unmet"] = h.Select(d => d.Towns[ti].NeedUnits <= 0 ? 0 : Math.Round(d.Towns[ti].UnmetUnits * 100.0 / d.Towns[ti].NeedUnits, 2)).ToArray(),
                    ["firmCount"] = h.Select(d => (double)d.Towns[ti].Firms).ToArray(),
                    ["productivity"] = h.Select(d => d.Towns[ti].AvgProductivityBp / 100.0).ToArray(),
                    ["final"] = new Dictionary<string, object>
                    {
                        ["firms"] = last.FirmList.Where(f => f.Town == t.Id).Select(f => new Dictionary<string, object>
                        {
                            ["name"] = f.Name, ["recipe"] = f.Recipe, ["good"] = f.Good, ["workers"] = f.Workers, ["equipment"] = f.Equipment, ["productivity"] = f.ProductivityBp / 100.0,
                            ["utilisation"] = f.UtilisationBp / 100.0, ["cash"] = f.Cash / major, ["debt"] = f.Debt / major, ["founded"] = f.FoundedDay,
                        }).ToArray(),
                        ["goods"] = last.Towns[ti].Goods.Select((x, gi) => new Dictionary<string, object> { ["name"] = world.Goods[gi].Name, ["retail"] = x.Retail / major, ["bid"] = x.Bid / major, ["stock"] = x.Stock, ["target"] = x.Target, ["sold"] = x.Sold }).ToArray(),
                        ["strata"] = last.Towns[ti].Households.Select(x => new Dictionary<string, object>
                        {
                            ["name"] = x.Name, ["population"] = x.Population, ["workforce"] = x.Workforce, ["cash"] = x.Cash / major, ["cashPerHead"] = x.CashPerHead / major,
                            ["births"] = x.Births, ["deaths"] = x.Deaths, ["migratedIn"] = x.MigratedIn, ["migratedOut"] = x.MigratedOut, ["movedUp"] = x.MovedUp, ["movedDown"] = x.MovedDown,
                        }).ToArray(),
                    },
                }).ToArray(),
            };
        }

        static object ElectionTable(World w) => new Dictionary<string, object>
        {
            ["columns"] = new[] { "Day", "Nation", "Winner", "Before" }.Concat(w.Parties.Select(p => p.Name)).ToArray(),
            ["rows"] = w.Elections.Select(e => new[] { e.Day.ToString(CultureInfo.InvariantCulture) + (e.Early ? " (early)" : ""), e.Nation.Name, e.Winner.Name, e.Winner == e.Before ? "the same" : e.Before.Name }
                .Concat(e.Votes.Select(v => (v * 100.0 / Math.Max(1, e.VotesCast)).ToString("F0", CultureInfo.InvariantCulture) + "%")).ToArray()).ToArray(),
        };

        static object CurrencyTable(World w) => new Dictionary<string, object>
        {
            ["columns"] = new[] { "Currency", "Used in", "Worth now (100 on day 0)", "Held to", "Reserves", "Fixed rate given up" },
            ["rows"] = w.Currencies.Select(c => new[] { c.Name, string.Join(", ", w.Towns.Where(t => w.CurrencyOf(t) == c).Select(t => t.Name)), w.ValueOf(c).ToString("F0", CultureInfo.InvariantCulture), c.PegTo?.Name ?? "floats",
                c.PegTo == null ? "" : (c.Reserves / Math.Max(1, w.Definition.Currency.MinorPerMajor)).ToString("N0", CultureInfo.InvariantCulture), c.Devaluations == 0 ? "never" : c.Devaluations == 1 ? "once" : c.Devaluations + " times" }).ToArray(),
        };

        /// <summary>The measures of each module that is on, for the world, its nations and its towns.</summary>
        static object[] ModuleData(World world, IReadOnlyList<DaySnapshot> h)
        {
            if (h[0].Modules == null) return null;
            var ms = world.Measures.Where(m => m.Module != null).ToList(); int nations = world.Nations.Count;
            double[] Line(int area, int m) => h.Select(d => d.Modules[area][m]).ToArray();
            return ms.Select((m, i) => (m, i)).GroupBy(x => x.m.Module).Select(g => (object)new Dictionary<string, object>
            {
                ["title"] = g.Key,
                ["table"] = g.Key == "Politics" ? ElectionTable(world) : g.Key == "Currencies" ? CurrencyTable(world) : null,
                ["measures"] = g.Select(x => new Dictionary<string, object>
                {
                    ["title"] = x.m.Title, ["note"] = x.m.Note, ["unit"] = x.m.Unit, ["world"] = Line(0, x.i),
                    ["nations"] = world.Nations.Select((n, k) => Line(1 + k, x.i)).ToArray(), ["towns"] = world.Towns.Select((t, k) => Line(1 + nations + k, x.i)).ToArray(),
                }).ToArray(),
            }).ToArray();
        }

        /// <summary>Armies, wars, casualties, refugees and war debts (null when no nation has had an army).</summary>
        static Dictionary<string, object> WarData(World world, IReadOnlyList<DaySnapshot> h, double major)
        {
            if (world.Armies.Count == 0 && world.Wars.Count == 0) return null;
            int lastDay = h[h.Count - 1].Day;
            return new Dictionary<string, object>
            {
                ["wars"] = world.Wars.Select(w => new Dictionary<string, object>
                {
                    ["attacker"] = w.Attacker.Name, ["defender"] = w.Defender.Name, ["start"] = w.StartDay, ["end"] = w.EndDay == 0 ? lastDay : w.EndDay, ["ongoing"] = w.Active,
                    ["goal"] = w.Goal, ["target"] = w.Target?.Name,
                }).ToArray(),
                ["news"] = world.News.Where(n => n.Kind == "war" || n.Kind == "battle" || n.Kind == "captured" || n.Kind == "seized" || n.Kind == "default").Select(n => new Dictionary<string, object> { ["day"] = n.Day, ["kind"] = n.Kind, ["text"] = n.Text }).ToArray(),
                ["nations"] = world.Nations.Select((n, ni) =>
                {
                    var spend = new double[h.Count]; var share = new double[h.Count];
                    for (int i = 0; i < h.Count; i++)
                    {
                        var d = h[i]; var ns = d.Nations[ni];
                        double s = (ns.WarSpending - (i == 0 ? ns.WarSpending : h[i - 1].Nations[ni].WarSpending)) / major;
                        spend[i] = Math.Round(s, 2);
                        var ids = new HashSet<string>(d.Towns.Where(t => t.Nation == n.Id).Select(t => t.Id));
                        double gdp = d.FirmList.Where(f => ids.Contains(f.Town) && f.Kind == "producer").Sum(f => (double)f.Output * f.Price) / major + s;
                        share[i] = gdp <= 0 ? 0 : Math.Round(s * 100 / gdp, 2);
                    }
                    return new Dictionary<string, object>
                    {
                        ["id"] = n.Id, ["name"] = n.Name,
                        ["soldiers"] = h.Select(d => d.Nations[ni].Soldiers).ToArray(),
                        ["armyTarget"] = h.Select(d => d.Nations[ni].ArmyTarget).ToArray(),
                        ["soldiersPct"] = h.Select(d => { var ws = d.Towns.Where(t => t.Nation == n.Id).Sum(t => (double)t.Workforce) + d.Nations[ni].Soldiers; return ws <= 0 ? 0 : Math.Round(d.Nations[ni].Soldiers * 100.0 / ws, 2); }).ToArray(),
                        ["morale"] = h.Select(d => d.Nations[ni].MoraleBp / 100.0).ToArray(),
                        ["supply"] = h.Select(d => d.Nations[ni].SupplyBp / 100.0).ToArray(),
                        ["killed"] = h.Select(d => d.Nations[ni].Killed).ToArray(),
                        ["wounded"] = h.Select(d => d.Nations[ni].Wounded).ToArray(),
                        ["deserted"] = h.Select(d => d.Nations[ni].Deserted).ToArray(),
                        ["civilianDeaths"] = h.Select(d => d.Nations[ni].CivilianWarDeaths).ToArray(),
                        ["refugees"] = h.Select(d => d.Nations[ni].RefugeesOut).ToArray(),
                        ["warDebt"] = h.Select(d => (d.Nations[ni].PublicDebt + d.Nations[ni].Bonds) / major).ToArray(),
                        ["bonds"] = h.Select(d => d.Nations[ni].Bonds / major).ToArray(),
                        ["printed"] = h.Select(d => d.Nations[ni].MoneyPrinted / major).ToArray(),
                        ["spending"] = spend, ["spendingShare"] = share,
                        ["location"] = h.Select(d => d.Nations[ni].ArmyLocation).ToArray(),
                        ["final"] = new Dictionary<string, object>
                        {
                            ["soldiers"] = n.Army?.Size ?? 0, ["drafted"] = n.Army?.Drafted ?? 0, ["killed"] = n.Army?.Killed ?? 0, ["wounded"] = n.Army?.Wounded ?? 0, ["deserted"] = n.Army?.Deserted ?? 0,
                            ["civilianDeaths"] = n.CivilianWarDeaths, ["refugees"] = n.RefugeesOut, ["spent"] = n.WarSpending / major, ["printed"] = n.MoneyPrinted / major,
                            ["bonds"] = n.BondsOutstanding / major, ["publicDebt"] = n.PublicDebt / major, ["reparationsPaid"] = n.ReparationsPaid / major, ["reparationsReceived"] = n.ReparationsReceived / major, ["defaults"] = n.Defaults,
                            ["towns"] = n.Towns.Count, ["location"] = n.Army?.Location.Name,
                        },
                    };
                }).ToArray(),
                ["towns"] = world.Towns.Select((t, ti) => new Dictionary<string, object>
                {
                    ["name"] = t.Name, ["nation"] = t.Nation?.Name, ["occupiedBy"] = t.OccupiedBy?.Name, ["refugeesIn"] = t.RefugeesIn, ["refugeesOut"] = t.RefugeesOut,
                    ["civilianDeaths"] = t.CivilianWarDeaths, ["damage"] = t.WarDamage / major, ["firmsDestroyed"] = t.FirmsDestroyed,
                    ["battleDays"] = h.Count(d => d.Towns[ti].BattleToday),
                }).ToArray(),
            };
        }

        /// <summary>Measures compared between nations and across many runs, in the order <see cref="Measure"/> returns them.</summary>
        public static readonly string[] Measures = { "unemployment", "cpi", "inflation", "wage", "unmet", "wealthPerHead", "outputPerHead", "firms", "publicDebt", "gini", "population" };
        static readonly int[] Decimals = { 2, 2, 2, 3, 2, 2, 3, 2, 2, 3, 0 };

        /// <summary>One day's measures for a nation (or every town when <paramref name="nation"/> is null), added up over its towns. Consumer prices are raw here; <see cref="Finish"/> sets the first day to 100.</summary>
        internal static double[] Measure(DaySnapshot d, string nation, Dictionary<string, long> basePrice, double major)
        {
            // a town counts for the nation that holds it that day (conquest moves towns between nations)
            major = Math.Max(1, major);
            var ts = d.Towns.Where(t => nation == null || t.Nation == nation).ToList(); var ids = new HashSet<string>(ts.Select(t => t.Id));
            double people = ts.Sum(t => (double)t.Population), pop = Math.Max(1, people), wf = Math.Max(1, ts.Sum(t => (double)t.Workforce)), need = ts.Sum(t => (double)t.NeedUnits);
            return new[]
            {
                ts.Sum(t => (double)t.Unemployed) * 100 / wf,
                ts.Sum(t => (double)t.Cpi * t.Population) / pop,
                ts.Sum(t => (double)t.InflationBp * t.Population) / pop / 100,
                ts.Sum(t => (double)t.Wage * t.Workforce) / wf / major,
                need <= 0 ? 0 : ts.Sum(t => (double)t.UnmetUnits) * 100 / need,
                ts.Sum(t => (double)(t.HouseholdCash + t.Deposits)) / pop / major,
                d.FirmList.Where(f => ids.Contains(f.Town) && f.Good != null && basePrice.ContainsKey(f.Good)).Sum(f => (double)f.Output * basePrice[f.Good]) / pop / major,
                ts.Sum(t => t.Firms),
                d.Nations.Where(x => nation == null || x.Id == nation).Sum(x => x.PublicDebt) / major,
                Gini(ts.SelectMany(t => t.Households)),
                people,
            };
        }

        /// <summary>Readies a run's daily values for a chart: prices as an index (first day = 100), and a 7-day average where single days are noisy.</summary>
        internal static void Finish(int measure, double[] v, bool smooth = true)
        {
            string name = Measures[measure];
            if (name == "cpi") { double first = Math.Max(1, v[0]); for (int i = 0; i < v.Length; i++) v[i] = v[i] * 100 / first; }
            if (smooth && (name == "unemployment" || name == "unmet" || name == "outputPerHead"))
            {
                var raw = (double[])v.Clone(); double sum = 0;
                for (int i = 0; i < v.Length; i++) { sum += raw[i]; if (i >= 7) sum -= raw[i - 7]; v[i] = sum / Math.Min(i + 1, 7); }
            }
            for (int i = 0; i < v.Length; i++) v[i] = Math.Round(v[i], Decimals[measure]);
        }

        /// <summary>Daily measures for one nation, added up over its towns, for comparing nations side by side.</summary>
        static Dictionary<string, object> NationSeries(World world, IReadOnlyList<DaySnapshot> h, string nation, double major)
        {
            var basePrice = world.Goods.ToDictionary(g => g.Id, g => g.BasePrice);
            var days = h.Select(d => Measure(d, nation, basePrice, major)).ToArray(); var all = new Dictionary<string, object>();
            for (int m = 0; m < Measures.Length; m++) { var v = days.Select(d => d[m]).ToArray(); Finish(m, v, smooth: false); all[Measures[m]] = v; }
            return all;
        }

        /// <summary>The ranges of many runs, beside the first run's own line, ready for the report.</summary>
        static Dictionary<string, object> RangeData(Ensemble e)
        {
            var w = e.First; double major = w.Definition.Currency.MinorPerMajor; var basePrice = w.Goods.ToDictionary(g => g.Id, g => g.BasePrice);
            var extras = Ensemble.Extras(w);
            return new Dictionary<string, object>
            {
                ["extras"] = extras.Select(x => new { k = x.Name, name = x.Title, unit = x.Unit, sub = x.Note }).ToArray(),
                ["runs"] = e.Runs, ["firstSeed"] = e.FirstSeed,
                ["areas"] = e.Areas.Select((a, at) =>
                {
                    var days = w.History.Select(d => Measure(d, a.Id, basePrice, major)).ToArray();
                    return new Dictionary<string, object>
                    {
                        ["id"] = a.Id ?? "", ["name"] = a.Name,
                        ["measures"] = Measures.Concat(extras.Select(x => x.Name)).Select((name, m) =>
                        {
                            double[] first; int k = 2; var q = a.Ranges[name];
                            if (m < Measures.Length) { first = days.Select(d => d[m]).ToArray(); Finish(m, first); k = Decimals[m]; }
                            else first = w.History.Select(d => d.Modules[at][m - Measures.Length]).ToArray();
                            return (name, v: new Dictionary<string, object>
                            {
                                ["low"] = q.Low.Select(x => Math.Round(x, k)).ToArray(), ["middle"] = q.Middle.Select(x => Math.Round(x, k)).ToArray(), ["high"] = q.High.Select(x => Math.Round(x, k)).ToArray(),
                                ["first"] = first, ["final"] = q.Final,
                            });
                        }).ToDictionary(x => x.name, x => x.v),
                    };
                }).ToArray(),
            };
        }

        /// <summary>Gini coefficient of wealth per head (cash plus bank deposits) across every stratum, weighted by population: 0 = equal, 1 = one group holds everything.</summary>
        public static double Gini(DaySnapshot d) => Gini(d.Towns.SelectMany(t => t.Households));

        static double Gini(IEnumerable<HouseholdSnapshot> households)
        {
            var xs = households.Where(x => x.Population > 0).Select(x => (p: (double)x.Population, v: (double)(x.Cash + x.Deposit) / x.Population)).ToList();
            double P = xs.Sum(x => x.p), mean = P <= 0 ? 0 : xs.Sum(x => x.p * x.v) / P;
            if (mean <= 0) return 0;
            double s = 0; foreach (var a in xs) foreach (var b in xs) s += a.p * b.p * Math.Abs(a.v - b.v);
            return s / (2 * P * P * mean);
        }

        /// <summary>Serialises <see cref="Data"/> as JSON that is safe to embed in a script tag.</summary>
        public static string DataJson(World world, Ensemble ensemble = null) => JsonSerializer.Serialize(Data(world, ensemble)).Replace("</", "<\\/");

        /// <summary>The report stylesheet (light and dark).</summary>
        public static string Css => Asset("report.css");
        /// <summary>The report renderer script; exposes <c>window.Econoline.render(data, element)</c>.</summary>
        public static string Script => Asset("report.js");

        static string Asset(string name)
        {
            using (var s = typeof(Report).Assembly.GetManifestResourceStream("Econoline.Assets." + name))
            {
                if (s == null) throw new InvalidOperationException("Embedded asset missing: " + name);
                using (var r = new StreamReader(s)) return r.ReadToEnd();
            }
        }

        /// <summary>Builds the HTML report: all data embedded as JSON, charts drawn as inline SVG by an inline script. No network access.</summary>
        public static string Html(World world, Ensemble ensemble = null)
        {
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>")
              .Append(System.Net.WebUtility.HtmlEncode(world.Name)).Append(" · Econoline report</title>\n<style>\n").Append(Css).Append("</style></head><body><main id=\"app\"></main>\n")
              .Append("<script id=\"data\" type=\"application/json\">").Append(DataJson(world, ensemble)).Append("</script>\n<script>\n").Append(Script)
              .Append("\nEconoline.render(JSON.parse(document.getElementById('data').textContent), document.getElementById('app'));\n</script></body></html>\n");
            return sb.ToString();
        }
    }
}
