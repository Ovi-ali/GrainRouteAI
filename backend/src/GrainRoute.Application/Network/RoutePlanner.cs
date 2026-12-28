using GrainRoute.Domain.Entities;

namespace GrainRoute.Application.Network;

/// <summary>
/// Finds barge routes on the waterway network. Segments are edges between named nodes
/// (e.g. PEORIA - LAGRANGE); a route is the shortest chain of segments (fewest river miles).
/// Distances use full segment lengths, so they are an approximation of real river miles.
/// </summary>
public static class RoutePlanner
{
    public static IReadOnlyList<WaterwaySegment>? FindRoute(
        IReadOnlyCollection<WaterwaySegment> segments, Guid fromSegmentId, Guid toSegmentId,
        ISet<Guid>? avoidSegmentIds = null)
    {
        var byId = segments.ToDictionary(s => s.Id);
        if (!byId.ContainsKey(fromSegmentId) || !byId.ContainsKey(toSegmentId)) return null;
        if (avoidSegmentIds != null && (avoidSegmentIds.Contains(fromSegmentId) || avoidSegmentIds.Contains(toSegmentId)))
            return null;
        if (fromSegmentId == toSegmentId) return new[] { byId[fromSegmentId] };

        // Dijkstra over segments (weight = segment length). Network is small, a simple list is fine.
        var dist = new Dictionary<Guid, decimal> { [fromSegmentId] = byId[fromSegmentId].LengthMiles };
        var prev = new Dictionary<Guid, Guid>();
        var open = new HashSet<Guid> { fromSegmentId };
        var done = new HashSet<Guid>();

        while (open.Count > 0)
        {
            var current = open.OrderBy(id => dist[id]).ThenBy(id => byId[id].Code).First();
            open.Remove(current);
            done.Add(current);
            if (current == toSegmentId) break;

            var seg = byId[current];
            foreach (var next in segments)
            {
                if (done.Contains(next.Id) || next.Id == current) continue;
                if (avoidSegmentIds != null && avoidSegmentIds.Contains(next.Id)) continue;
                if (!SharesNode(seg, next)) continue;
                var candidate = dist[current] + next.LengthMiles;
                if (!dist.TryGetValue(next.Id, out var known) || candidate < known)
                {
                    dist[next.Id] = candidate;
                    prev[next.Id] = current;
                    open.Add(next.Id);
                }
            }
        }

        if (!done.Contains(toSegmentId)) return null;
        var path = new List<WaterwaySegment>();
        var step = toSegmentId;
        path.Add(byId[step]);
        while (prev.TryGetValue(step, out var p))
        {
            path.Add(byId[p]);
            step = p;
        }
        path.Reverse();
        return path;
    }

    public static decimal DistanceMiles(IEnumerable<WaterwaySegment> route) => route.Sum(s => s.LengthMiles);

    private static bool SharesNode(WaterwaySegment a, WaterwaySegment b) =>
        a.UpstreamNode == b.UpstreamNode || a.UpstreamNode == b.DownstreamNode ||
        a.DownstreamNode == b.UpstreamNode || a.DownstreamNode == b.DownstreamNode;
}

public static class GeoMath
{
    private const double EarthRadiusMiles = 3958.8;

    /// <summary>Great-circle distance in miles between two lat/lon points.</summary>
    public static decimal HaversineMiles(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180.0;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return (decimal)(EarthRadiusMiles * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a)));
    }

    /// <summary>Road distance estimate: straight-line distance times a configurable circuity factor.</summary>
    public static decimal RoadMiles(Terminal a, Terminal b, decimal circuityFactor)
    {
        if (a.Location is null || b.Location is null) return 0m;
        return Math.Round(HaversineMiles(a.Location.Y, a.Location.X, b.Location.Y, b.Location.X) * circuityFactor, 1);
    }
}
