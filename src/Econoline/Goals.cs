using System;
using System.Collections.Generic;

namespace Econoline
{
    /// <summary>Something to aim for, such as "keep unemployment under 8% for two years". Part of a world or a scenario file.</summary>
    public sealed class GoalDefinition
    {
        public string Label { get; set; }
        /// <summary>keep: stay inside the limits until the last day. reach: get inside them, and stay there for a while, before the last day.</summary>
        public string Kind { get; set; } = "keep";
        /// <summary>One of <see cref="Tally.Names"/>.</summary>
        public string Measure { get; set; }
        /// <summary>Whose numbers count (neither: the whole world).</summary>
        public string Nation { get; set; }
        public string Town { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        /// <summary>First day that counts.</summary>
        public int From { get; set; } = 1;
        /// <summary>Last day.</summary>
        public int Until { get; set; } = 360;
        /// <summary>keep: days in a row outside the limits before the goal is lost. reach: days in a row inside them before it is won.</summary>
        public int Days { get; set; } = 30;
    }

    public enum GoalStatus { Running, Met, Failed }

    /// <summary>A goal being played for.</summary>
    public sealed class Goal
    {
        public GoalDefinition Definition { get; internal set; }
        public GoalStatus Status { get; internal set; }
        /// <summary>The measure now (an average of about the last week).</summary>
        public double Value { get; internal set; }
        /// <summary>Days in a row outside the limits (keep) or inside them (reach).</summary>
        public int Streak { get; internal set; }
        /// <summary>Day the goal was won or lost (0 while it runs).</summary>
        public int DecidedDay { get; internal set; }
        internal bool started;
        public string Label => string.IsNullOrEmpty(Definition.Label) ? Definition.Kind + " " + Definition.Measure : Definition.Label;
    }

    public sealed partial class World
    {
        readonly List<Goal> goals = new List<Goal>();
        /// <summary>What this run is aiming for. Goals only watch: they never change the simulation.</summary>
        public IReadOnlyList<Goal> Goals => goals;

        /// <summary>Adds a goal to this run.</summary>
        public Goal AddGoal(GoalDefinition d)
        {
            var errs = WorldJson.ValidateGoal(d, Definition, "goal");
            if (errs.Count > 0) throw new WorldValidationException(errs);
            var g = new Goal { Definition = d }; goals.Add(g); return g;
        }

        void WatchGoals()
        {
            foreach (var g in goals)
            {
                var d = g.Definition; if (g.Status != GoalStatus.Running) continue;
                double v = (!string.IsNullOrEmpty(d.Town) ? TallyOf(Town(d.Town)) : !string.IsNullOrEmpty(d.Nation) ? TallyOf(nations.Find(n => n.Id == d.Nation)) : TallyOf())[d.Measure];
                g.Value = g.started ? g.Value + (v - g.Value) / 7 : v; g.started = true;
                if (Day < d.From) continue;
                bool inside = (d.Min == null || g.Value >= d.Min) && (d.Max == null || g.Value <= d.Max), keep = d.Kind != "reach";
                g.Streak = keep != inside ? g.Streak + 1 : 0;
                if (keep && g.Streak > d.Days) Decide(g, GoalStatus.Failed);
                else if (!keep && g.Streak >= d.Days) Decide(g, GoalStatus.Met);
                else if (Day >= d.Until) Decide(g, keep ? GoalStatus.Met : GoalStatus.Failed);
            }
        }

        void Decide(Goal g, GoalStatus s)
        {
            g.Status = s; g.DecidedDay = Day; var d = g.Definition;
            Say(string.IsNullOrEmpty(d.Nation) ? null : nations.Find(n => n.Id == d.Nation), string.IsNullOrEmpty(d.Town) ? null : Town(d.Town), "goal", (s == GoalStatus.Met ? "Goal met: " : "Goal lost: ") + g.Label + ".", null);
        }
    }
}
