using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Application.Disruptions;

/// <summary>
/// Shipment-specific delay from a disruption.
/// A disruption with a known end time (lock closure, congestion) only delays a shipment for the part of it that is
/// still left when the shipment starts, plus the same share of queue-clearing time:
///   effective delay = disruption delay x (remaining duration / total duration)
/// Disruptions with no known end (low/high water) apply their full estimated delay.
/// </summary>
public static class DelayCalculator
{
    public static DateTime ShipmentStart(Shipment s, DateTime now) =>
        s.Status == ShipmentStatus.InTransit || now > s.PlannedDepartureAt ? now : s.PlannedDepartureAt;

    public static decimal EffectiveDelayHours(Disruption d, DateTime shipmentStart)
    {
        if (d.ExpectedEndAt is not { } end) return d.EstimatedDelayHours;
        var duration = (decimal)(end - d.StartedAt).TotalHours;
        if (duration <= 0) return d.EstimatedDelayHours;
        var remaining = Math.Clamp((decimal)(end - shipmentStart).TotalHours, 0m, duration);
        return Math.Round(d.EstimatedDelayHours * remaining / duration, 1);
    }

    /// <summary>Queue-clearing time after a disruption ends (delay beyond the disruption itself).</summary>
    public static decimal QueueHours(Disruption d)
    {
        if (d.ExpectedEndAt is not { } end) return 0m;
        var duration = (decimal)(end - d.StartedAt).TotalHours;
        return Math.Max(0m, d.EstimatedDelayHours - Math.Max(0m, duration));
    }
}
