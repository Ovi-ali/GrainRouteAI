using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Application.Disruptions;

/// <summary>
/// Rule parameters for the disruption detection engine. Bound from appsettings section "DisruptionRules",
/// so they can be changed without code changes. Defaults are demonstration values.
/// </summary>
public sealed class DisruptionRuleOptions
{
    public decimal LowWaterMediumDelayHours { get; set; } = 24;
    public decimal LowWaterHighDelayHours { get; set; } = 48;
    public decimal LowWaterCriticalDelayHours { get; set; } = 96;
    public decimal LowWaterMediumLoadReductionPct { get; set; } = 10;
    public decimal LowWaterHighLoadReductionPct { get; set; } = 15;
    public decimal LowWaterCriticalLoadReductionPct { get; set; } = 25;
    public decimal HighWaterDelayHours { get; set; } = 48;

    public decimal LockClosureMediumHours { get; set; } = 8;
    public decimal LockClosureHighHours { get; set; } = 24;
    public decimal LockClosureCriticalHours { get; set; } = 72;
    /// <summary>Extra delay to clear the queue after a lock reopens, as a share of closure time.</summary>
    public decimal QueueClearanceFactor { get; set; } = 0.25m;

    public decimal LockCongestionMediumHours { get; set; } = 12;
    public decimal LockCongestionHighHours { get; set; } = 24;
    public decimal LockCongestionCriticalHours { get; set; } = 48;

    public decimal TerminalCongestionMediumPct { get; set; } = 85;
    public decimal TerminalCongestionHighPct { get; set; } = 90;
    public decimal TerminalCongestionCriticalPct { get; set; } = 95;
    public decimal TerminalCongestionMediumDelayHours { get; set; } = 12;
    public decimal TerminalCongestionHighDelayHours { get; set; } = 24;
    public decimal TerminalCongestionCriticalDelayHours { get; set; } = 48;
}

/// <summary>Result of one rule. Explanation says in plain words why the rule fired.</summary>
public sealed record RuleFinding(
    DisruptionType Type, Severity Severity, decimal DelayHours, decimal CapacityReductionPct,
    string RuleCode, string Explanation);

/// <summary>Transparent business rules. Pure functions: no database, easy to unit test.</summary>
public static class DisruptionRules
{
    public static RuleFinding? EvaluateWaterLevel(WaterwaySegment seg, decimal stageFt, DisruptionRuleOptions o)
    {
        var gauge = seg.ReferenceGauge ?? "reference gauge";
        if (seg.FloodStageFt is { } flood && stageFt >= flood)
            return new(DisruptionType.HighWater, Severity.High, o.HighWaterDelayHours, 0, "HIGH_WATER_STAGE",
                $"{gauge} reads {stageFt:0.0} ft, at or above flood stage {flood:0.0} ft. High water usually brings " +
                $"tow-size limits and slower transits; estimated delay {o.HighWaterDelayHours:0} h.");

        if (seg.LowWaterStageFt is not { } low || stageFt >= low) return null;

        var critical = seg.CriticalLowStageFt ?? low - 5;
        var midpoint = (low + critical) / 2;
        Severity sev;
        decimal delay, reduction;
        if (stageFt <= critical) { sev = Severity.Critical; delay = o.LowWaterCriticalDelayHours; reduction = o.LowWaterCriticalLoadReductionPct; }
        else if (stageFt <= midpoint) { sev = Severity.High; delay = o.LowWaterHighDelayHours; reduction = o.LowWaterHighLoadReductionPct; }
        else { sev = Severity.Medium; delay = o.LowWaterMediumDelayHours; reduction = o.LowWaterMediumLoadReductionPct; }

        return new(DisruptionType.LowWater, sev, delay, reduction, "LOW_WATER_STAGE",
            $"{gauge} reads {stageFt:0.0} ft, below the low-water threshold {low:0.0} ft " +
            $"(critical {critical:0.0} ft). Rule sets {sev} severity: barges load about {reduction:0}% lighter " +
            $"and transit is estimated {delay:0} h slower.");
    }

    public static RuleFinding EvaluateLockClosure(string lockName, decimal closureHours, DisruptionRuleOptions o)
    {
        var sev = closureHours >= o.LockClosureCriticalHours ? Severity.Critical
            : closureHours >= o.LockClosureHighHours ? Severity.High
            : closureHours >= o.LockClosureMediumHours ? Severity.Medium : Severity.Low;
        var delay = Math.Round(closureHours * (1 + o.QueueClearanceFactor), 1);
        return new(DisruptionType.LockClosure, sev, delay, 0, "LOCK_CLOSURE_DURATION",
            $"{lockName} is closed for an expected {closureHours:0} h. Closures of {o.LockClosureHighHours:0} h or more are High, " +
            $"{o.LockClosureCriticalHours:0} h or more are Critical. Delay = closure time + {o.QueueClearanceFactor * 100:0}% " +
            $"to clear the vessel queue = {delay:0} h.");
    }

    public static RuleFinding EvaluateLockCongestion(string lockName, decimal queueDelayHours, DisruptionRuleOptions o)
    {
        var sev = queueDelayHours >= o.LockCongestionCriticalHours ? Severity.Critical
            : queueDelayHours >= o.LockCongestionHighHours ? Severity.High
            : queueDelayHours >= o.LockCongestionMediumHours ? Severity.Medium : Severity.Low;
        return new(DisruptionType.LockCongestion, sev, queueDelayHours, 0, "LOCK_QUEUE_DELAY",
            $"Vessel queue at {lockName} adds about {queueDelayHours:0} h of waiting. Severity follows the queue-delay " +
            $"thresholds {o.LockCongestionMediumHours:0}/{o.LockCongestionHighHours:0}/{o.LockCongestionCriticalHours:0} h.");
    }

    public static RuleFinding? EvaluateTerminalCongestion(string terminalName, decimal utilizationPct, DisruptionRuleOptions o)
    {
        if (utilizationPct < o.TerminalCongestionMediumPct) return null;
        Severity sev;
        decimal delay;
        if (utilizationPct >= o.TerminalCongestionCriticalPct) { sev = Severity.Critical; delay = o.TerminalCongestionCriticalDelayHours; }
        else if (utilizationPct >= o.TerminalCongestionHighPct) { sev = Severity.High; delay = o.TerminalCongestionHighDelayHours; }
        else { sev = Severity.Medium; delay = o.TerminalCongestionMediumDelayHours; }
        return new(DisruptionType.TerminalCongestion, sev, delay, 0, "TERMINAL_UTILIZATION",
            $"{terminalName} is at {utilizationPct:0}% of handling capacity (alert from {o.TerminalCongestionMediumPct:0}%). " +
            $"Expected extra waiting time {delay:0} h.");
    }
}
