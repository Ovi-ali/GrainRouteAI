using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;

namespace GrainRoute.Application.Network;

/// <summary>
/// Decides whether a disruption touches a barge route.
/// Assumption (documented): grain barge trips are downbound (toward the Gulf), and river miles grow upstream,
/// so on the origin segment only locks downstream of the origin (smaller river mile) are passed, and on the
/// destination segment only locks upstream of the destination are passed.
/// </summary>
public static class RouteImpact
{
    public static bool AffectsRoute(
        Disruption d, IReadOnlyCollection<Guid> routeSegmentIds, Terminal origin, Terminal destination)
    {
        switch (d.Type)
        {
            case DisruptionType.TerminalCongestion:
                return d.TerminalId == origin.Id || d.TerminalId == destination.Id;
            case DisruptionType.LockClosure:
            case DisruptionType.LockCongestion:
                return d.Lock is not null && PassesLock(routeSegmentIds, origin, destination, d.Lock);
            default:
                return d.WaterwaySegmentId is { } segId && routeSegmentIds.Contains(segId);
        }
    }

    public static bool PassesLock(IReadOnlyCollection<Guid> routeSegmentIds, Terminal origin, Terminal destination, WaterwayLock @lock)
    {
        if (!routeSegmentIds.Contains(@lock.WaterwaySegmentId)) return false;
        if (origin.WaterwaySegmentId == @lock.WaterwaySegmentId && origin.RiverMile is { } om && @lock.RiverMile >= om)
            return false; // lock is upstream of the origin
        if (destination.WaterwaySegmentId == @lock.WaterwaySegmentId && destination.RiverMile is { } dm && @lock.RiverMile <= dm)
            return false; // lock is downstream of the destination
        return true;
    }
}
