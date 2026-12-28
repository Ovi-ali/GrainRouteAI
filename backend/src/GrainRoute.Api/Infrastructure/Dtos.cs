using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using NetTopologySuite.Geometries;

namespace GrainRoute.Api.Infrastructure;

/// <summary>Geometry helpers: the API sends simple [lat, lon] arrays the map can draw directly.</summary>
public static class GeoDto
{
    public static double[]? Point(Point? p) => p is null ? null : new[] { p.Y, p.X };

    public static double[][] Line(LineString? l) =>
        l is null ? Array.Empty<double[]>() : l.Coordinates.Select(c => new[] { c.Y, c.X }).ToArray();

    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    public static Point? ToPoint(double? lat, double? lon) =>
        lat is null || lon is null ? null : Factory.CreatePoint(new Coordinate(lon.Value, lat.Value));
}

public sealed record TerminalDto(
    Guid Id, string Name, string Code, TerminalType Type, string City, string State, double? Latitude, double? Longitude,
    bool SupportsBarge, bool SupportsRail, bool SupportsTruck, Guid? WaterwaySegmentId, decimal? RiverMile,
    decimal LoadingCapacityTonsPerDay, decimal UnloadingCapacityTonsPerDay, decimal StorageCapacityTons,
    decimal AvailableStorageTons, OperatingStatus OperatingStatus, bool IsSimulated)
{
    public static TerminalDto From(Terminal t) => new(t.Id, t.Name, t.Code, t.Type, t.City, t.State, t.Location?.Y, t.Location?.X,
        t.SupportsBarge, t.SupportsRail, t.SupportsTruck, t.WaterwaySegmentId, t.RiverMile, t.LoadingCapacityTonsPerDay,
        t.UnloadingCapacityTonsPerDay, t.StorageCapacityTons, t.AvailableStorageTons, t.OperatingStatus, t.IsSimulated);
}
