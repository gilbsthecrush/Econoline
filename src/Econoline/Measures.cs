using System;
using System.Collections.Generic;

namespace Econoline
{
    /// <summary>
    /// A place's totals on one day (a town, a nation or the whole world), and the measures worked out from them.
    /// Cheap enough to take every day; goals and the live Studio use it.
    /// </summary>
    public sealed class Tally
    {
        internal double people, workforce, unemployed, cpi, inflation, wage, need, unmet, wealth, output, firms, debt, treasury, soldiers, major = 1;
        /// <summary>Every measure a goal or a chart can use.</summary>
        public static readonly string[] Names = { "population", "unemployment", "inflation", "cpi", "wage", "unmet", "wealthPerHead", "outputPerHead", "firms", "treasury", "publicDebt", "soldiers" };

        internal void Add(Tally t)
        {
            people += t.people; workforce += t.workforce; unemployed += t.unemployed; cpi += t.cpi; inflation += t.inflation; wage += t.wage; need += t.need; unmet += t.unmet;
            wealth += t.wealth; output += t.output; firms += t.firms; debt += t.debt; treasury += t.treasury; soldiers += t.soldiers;
        }

        /// <summary>The value of a measure: percentages as 0..100, prices with the opening level at 100, money in major units.</summary>
        public double this[string name]
        {
            get
            {
                double p = Math.Max(1, people), w = Math.Max(1, workforce);
                switch (name)
                {
                    case "population": return people;
                    case "unemployment": return unemployed * 100 / w;
                    case "inflation": return inflation / p / 100;
                    case "cpi": return cpi / p / 100;
                    case "wage": return wage / w / major;
                    case "unmet": return need <= 0 ? 0 : unmet * 100 / need;
                    case "wealthPerHead": return wealth / p / major;
                    case "outputPerHead": return output / p / major;
                    case "firms": return firms;
                    case "treasury": return treasury / major;
                    case "publicDebt": return debt / major;
                    case "soldiers": return soldiers;
                    default: throw new ArgumentException("Unknown measure '" + name + "'. Use one of: " + string.Join(", ", Names) + ".");
                }
            }
        }
    }

    public sealed partial class World
    {
        Tally NewTally() => new Tally { major = Math.Max(1, Definition.Currency.MinorPerMajor) };

        /// <summary>Today's totals for one town.</summary>
        public Tally TallyOf(Town t)
        {
            var x = NewTally();
            x.people = t.Population; x.workforce = t.Workforce; x.unemployed = t.Unemployed; x.cpi = (double)t.Cpi * t.Population; x.inflation = (double)t.InflationBp * t.Population;
            x.wage = (double)t.Wage * t.Workforce; x.need = t.needToday; x.unmet = t.unmetNeedToday; x.firms = t.firms.Count; x.treasury = t.Treasury.Balance;
            foreach (var f in t.families) x.wealth += f.Wealth;
            foreach (var f in t.firms) if (f.Recipe != null) x.output += (double)f.OutputToday * f.Recipe.MainOutput.BasePrice;
            return x;
        }

        /// <summary>Today's totals for a nation: its towns, its treasury, its debt and its army.</summary>
        public Tally TallyOf(Nation n)
        {
            var x = NewTally();
            foreach (var t in n.towns) x.Add(TallyOf(t));
            x.treasury += n.Treasury.Balance; x.debt += n.PublicDebt; x.soldiers += n.Army?.Size ?? 0;
            return x;
        }

        /// <summary>Today's totals for the whole world.</summary>
        public Tally TallyOf()
        {
            var x = NewTally();
            foreach (var n in nations) x.Add(TallyOf(n));
            foreach (var t in towns) if (t.Nation == null) x.Add(TallyOf(t));
            return x;
        }
    }
}
