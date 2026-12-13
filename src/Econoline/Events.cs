using System;
using System.Collections.Generic;

namespace Econoline
{
    /// <summary>An event that has been applied, for reports and UIs.</summary>
    public sealed class AppliedEvent
    {
        public int Day;
        public string Type, Label, Detail;
    }

    public sealed partial class World
    {
        sealed class YieldShock { public Recipe Recipe; public Town Town; public int Bp; public int UntilDay; }
        readonly List<YieldShock> shocks = new List<YieldShock>();

        /// <summary>Every scheduled event applied so far, in order.</summary>
        public List<AppliedEvent> EventLog { get; } = new List<AppliedEvent>();

        /// <summary>
        /// Applies an event now (the same thing a scheduled <see cref="EventDefinition"/> does on its day).
        /// Use it from game code for droughts, policy changes or quest outcomes.
        /// </summary>
        public void ApplyEvent(EventDefinition e)
        {
            var errs = WorldJson.ValidateEvent(e, Definition, "event");
            if (errs.Count > 0) throw new WorldValidationException(errs);
            string detail;
            Town town = string.IsNullOrEmpty(e.Town) ? null : Town(e.Town);
            switch (e.Type)
            {
                case "yield":
                    shocks.Add(new YieldShock { Recipe = recipes[e.Recipe], Town = town, Bp = e.Bp, UntilDay = Day + Math.Max(1, e.Days) - 1 });
                    detail = e.Recipe + " output x" + (e.Bp / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "% for " + Math.Max(1, e.Days) + " days" + (town == null ? "" : " in " + town.Name);
                    break;
                case "tax":
                    if (e.IncomeTaxBp.HasValue) town.IncomeTaxBp = e.IncomeTaxBp.Value;
                    if (e.SalesTaxBp.HasValue) town.SalesTaxBp = e.SalesTaxBp.Value;
                    detail = town.Name + " income tax " + town.IncomeTaxBp / 100.0 + "%, sales tax " + town.SalesTaxBp / 100.0 + "%";
                    break;
                case "stimulus":
                    long total = 0;
                    foreach (var t in towns)
                    {
                        if (town != null && t != town) continue;
                        foreach (var h in t.households) { long a = e.Amount * h.Population; Ledger.Issue(h.Wallet, a, "stimulus day " + Day); Credit(h.Wallet, a); total += a; }
                    }
                    detail = "issued " + Money(total) + " of new money (" + Money(e.Amount) + " per head)" + (town == null ? "" : " in " + town.Name);
                    break;
                case "closeRoute":
                    foreach (var r in routes)
                        if ((r.A.Id == e.From && r.B.Id == e.To) || (r.A.Id == e.To && r.B.Id == e.From)) r.ClosedUntilDay = Day + Math.Max(1, e.Days) - 1;
                    detail = e.From + " - " + e.To + " closed for " + Math.Max(1, e.Days) + " days";
                    break;
                case "minWage":
                    town.MinWage = e.Amount; if (town.Wage < e.Amount) town.Wage = e.Amount;
                    detail = town.Name + " minimum wage " + Money(e.Amount) + "/h";
                    break;
                case "wage":
                    town.Wage = Math.Max(1, e.Amount);
                    detail = town.Name + " wage set to " + Money(e.Amount) + "/h";
                    break;
                case "publicService":
                    town.PublicMinutesPerHead = (int)e.Amount;
                    detail = town.Name + " public service " + e.Amount + " min/head";
                    break;
                case "population":
                    foreach (var h in town.households) h.SetPopulation((int)((long)h.Population * e.Bp / 10000));
                    detail = town.Name + " population x" + (e.Bp / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "% (now " + town.Population + ")";
                    break;
                case "tariff":
                    { var n = nations.Find(x => x.Id == e.Nation); n.TariffBp = e.Bp; detail = n.Name + " tariff " + e.Bp / 100.0 + "%"; }
                    break;
                case "borders":
                    { var n = nations.Find(x => x.Id == e.Nation); n.OpenBorders = e.Amount != 0; detail = n.Name + (n.OpenBorders ? " opens" : " closes") + " its borders"; }
                    break;
                case "interestRate":
                    { var n = nations.Find(x => x.Id == e.Nation); if (n.Bank != null) n.Bank.PolicyRateBp = e.Bp; detail = n.Name + " policy interest rate " + (e.Bp / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%"; }
                    break;
                case "productivity":
                    if (!string.IsNullOrEmpty(e.Recipe)) shocks.Add(new YieldShock { Recipe = recipes[e.Recipe], Town = town, Bp = e.Bp, UntilDay = int.MaxValue });
                    else techPpm = techPpm * e.Bp / 10000;
                    detail = (string.IsNullOrEmpty(e.Recipe) ? "all production" : e.Recipe) + " output x" + (e.Bp / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "% from now on" + (town == null ? "" : " in " + town.Name);
                    break;
                default: throw new WorldValidationException(new[] { "Unknown event type '" + e.Type + "'." });
            }
            EventLog.Add(new AppliedEvent { Day = Day, Type = e.Type, Label = e.Label, Detail = detail });
            News.Add(new NewsItem { Day = Day, Kind = "event", Town = town?.Id, Nation = e.Nation, Text = (string.IsNullOrEmpty(e.Label) ? "" : e.Label + ": ") + detail + "." });
        }

        void ApplyScheduledEvents()
        {
            foreach (var e in Definition.Events ?? new List<EventDefinition>()) if (e.Day == Day) ApplyEvent(e);
            shocks.RemoveAll(s => s.UntilDay < Day);
        }

        /// <summary>Formats minor units as major currency, e.g. 123456 -> "1,234.56 cr".</summary>
        public string Money(long minor)
            => (minor / (decimal)Math.Max(1, Definition.Currency.MinorPerMajor)).ToString("N2", System.Globalization.CultureInfo.InvariantCulture) + " " + Definition.Currency.Symbol;

        int ShockBp(Recipe r, Town t)
        {
            long bp = 10000;
            foreach (var s in shocks) if (s.Recipe == r && (s.Town == null || s.Town == t)) bp = bp * s.Bp / 10000;
            return (int)bp;
        }
    }
}
