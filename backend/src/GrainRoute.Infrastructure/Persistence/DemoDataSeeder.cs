using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;

namespace GrainRoute.Infrastructure.Persistence;

/// <summary>
/// Seeds (1) the public reference waterway network and (2) one clearly labelled demonstration organization.
/// Coordinates and river miles are APPROXIMATE. Rates, capacity and shipments are SIMULATED demo values,
/// not market rates or real availability. Runs only when "Seed:DemoData" is true.
/// </summary>
public sealed class DemoDataSeeder(AppDbContext db, IPasswordHasher<User> hasher, ILogger<DemoDataSeeder> log)
{
    public const string DemoPassword = "Demo#2026!";
    public const string DemoOrgName = "Prairie Grain Logistics (DEMO)";
    private const string SimSource = "GrainRoute demo data (simulated)";
    private static readonly GeometryFactory Geo = new(new PrecisionModel(), 4326);

    // Approximate node coordinates (lat, lon).
    private static readonly Dictionary<string, (double lat, double lon)> Nodes = new()
    {
        ["PEORIA"] = (40.69, -89.59), ["LAGRANGE"] = (39.95, -90.53), ["GRAFTON"] = (38.97, -90.43),
        ["QUINCY"] = (39.93, -91.41), ["STLOUIS"] = (38.63, -90.18), ["CAIRO"] = (37.00, -89.18),
        ["MEMPHIS"] = (35.15, -90.05), ["BATONROUGE"] = (30.45, -91.19), ["NOLA"] = (29.95, -90.07)
    };

    private static Point P(double lat, double lon) => Geo.CreatePoint(new Coordinate(lon, lat));

    private static LineString Line(params (double lat, double lon)[] pts) =>
        Geo.CreateLineString(pts.Select(p => new Coordinate(p.lon, p.lat)).ToArray());

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await SeedNetworkAsync(ct);
        if (await db.Organizations.IgnoreQueryFilters().AnyAsync(o => o.IsDemo, ct)) return;
        await SeedDemoOrganizationAsync(ct);
        log.LogInformation("Demo organization seeded. Log in as manager@demo.grainroute.local / {Password}", DemoPassword);
    }

    private async Task SeedNetworkAsync(CancellationToken ct)
    {
        if (await db.Waterways.AnyAsync(ct)) return;
        var ill = new Waterway { Name = "Illinois River", Code = "ILL" };
        var umr = new Waterway { Name = "Upper Mississippi River", Code = "UMR" };
        var lmr = new Waterway { Name = "Lower Mississippi River", Code = "LMR" };
        db.Waterways.AddRange(ill, umr, lmr);

        WaterwaySegment Seg(Waterway w, string code, string name, string up, string down, decimal startRm, decimal endRm,
            string? gauge = null, decimal? low = null, decimal? crit = null, decimal? flood = null, params (double, double)[] mid)
        {
            var pts = new List<(double, double)> { Nodes[up] };
            pts.AddRange(mid);
            pts.Add(Nodes[down]);
            var s = new WaterwaySegment
            {
                Waterway = w, Code = code, Name = name, UpstreamNode = up, DownstreamNode = down,
                StartRiverMile = startRm, EndRiverMile = endRm, LengthMiles = Math.Abs(startRm - endRm),
                ReferenceGauge = gauge, LowWaterStageFt = low, CriticalLowStageFt = crit, FloodStageFt = flood,
                Geometry = Line(pts.ToArray())
            };
            db.WaterwaySegments.Add(s);
            return s;
        }

        // Thresholds are illustrative demo values - verify against USACE / NWS guidance before real use.
        var ill1 = Seg(ill, "ILL-1", "Illinois River: Peoria to LaGrange", "PEORIA", "LAGRANGE", 162, 80, "Havana gauge", 6, 4, 14, (40.30, -90.06));
        var ill2 = Seg(ill, "ILL-2", "Illinois River: LaGrange to Grafton", "LAGRANGE", "GRAFTON", 80, 0, "Meredosia gauge", 7, 5, 14, (39.83, -90.56));
        var umr1 = Seg(umr, "UMR-1", "Upper Mississippi: Quincy to Grafton", "QUINCY", "GRAFTON", 327, 218, "Louisiana MO gauge", 8, 6, 15, (39.45, -91.05));
        var umr2 = Seg(umr, "UMR-2", "Upper Mississippi: Grafton to St. Louis", "GRAFTON", "STLOUIS", 218, 180, "Grafton gauge", 12, 10, 18);
        var mmr = Seg(umr, "MMR", "Middle Mississippi: St. Louis to Cairo", "STLOUIS", "CAIRO", 180, 0, "St. Louis gauge", 0, -5, 30, (37.80, -89.65));
        Seg(lmr, "LMR-1", "Lower Mississippi: Cairo to Memphis", "CAIRO", "MEMPHIS", 954, 735, "Memphis gauge", -5, -10, 34, (36.10, -89.60));
        Seg(lmr, "LMR-2", "Lower Mississippi: Memphis to Baton Rouge", "MEMPHIS", "BATONROUGE", 735, 230, "Vicksburg gauge", 5, 0, 43, (32.35, -90.90), (31.30, -91.50));
        var lmr3 = Seg(lmr, "LMR-3", "Lower Mississippi: Baton Rouge to New Orleans", "BATONROUGE", "NOLA", 230, 95, "Baton Rouge gauge", 5, 2, 35, (30.10, -90.80));

        // Public USACE lock names; positions approximate.
        db.Locks.AddRange(
            new WaterwayLock { WaterwaySegment = ill1, Name = "Peoria Lock and Dam", RiverMile = 157.7m, Location = P(40.63, -89.62) },
            new WaterwayLock { WaterwaySegment = ill2, Name = "LaGrange Lock and Dam", RiverMile = 80.2m, Location = P(39.94, -90.53) },
            new WaterwayLock { WaterwaySegment = umr1, Name = "Lock and Dam 22", RiverMile = 301.2m, Location = P(39.64, -91.25) },
            new WaterwayLock { WaterwaySegment = umr1, Name = "Lock and Dam 24", RiverMile = 273.4m, Location = P(39.37, -90.90) },
            new WaterwayLock { WaterwaySegment = umr1, Name = "Lock and Dam 25", RiverMile = 241.4m, Location = P(39.00, -90.69) },
            new WaterwayLock { WaterwaySegment = umr2, Name = "Melvin Price Locks and Dam", RiverMile = 200.8m, Location = P(38.87, -90.15) },
            new WaterwayLock { WaterwaySegment = umr2, Name = "Chain of Rocks Lock 27", RiverMile = 185.5m, Location = P(38.70, -90.17) });

        // Baseline simulated stages (normal water) so the map shows readings. Labelled simulated.
        var now = DateTime.UtcNow;
        foreach (var (seg, stage) in new[] { (ill1, 9.5m), (ill2, 10.2m), (umr1, 11m), (umr2, 15m), (mmr, 6.8m), (lmr3, 9m) })
        {
            seg.CurrentStageFt = stage; seg.StageObservedAt = now; seg.StageIsSimulated = true;
            db.WaterLevelObservations.Add(new WaterLevelObservation
            {
                WaterwaySegmentId = seg.Id, GaugeName = seg.ReferenceGauge!, StageFt = stage, ObservedAt = now, Source = SimSource, IsSimulated = true
            });
        }
        db.DataSourceUpdates.AddRange(
            new DataSourceUpdate { ProviderName = "SimulatedWaterwayProvider", DataType = "WaterLevel", Status = DataSourceStatus.Success,
                LastAttemptAt = now, LastSuccessAt = now, RecordsReceived = 6, IsSimulated = true, Message = "Demo baseline readings." },
            new DataSourceUpdate { ProviderName = "USACE Corps Locks", DataType = "LockStatus", Status = DataSourceStatus.Disabled,
                Message = "Not connected yet. See docs/DATA_SOURCES.md." },
            new DataSourceUpdate { ProviderName = "NOAA NWPS", DataType = "WaterLevel", Status = DataSourceStatus.Disabled,
                Message = "Not connected yet. See docs/DATA_SOURCES.md." });
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedDemoOrganizationAsync(CancellationToken ct)
    {
        var segs = await db.WaterwaySegments.ToDictionaryAsync(s => s.Code, ct);
        var org = new Organization { Name = DemoOrgName, IsDemo = true };
        db.Organizations.Add(org);
        // Demo delay penalty reflects export-vessel waiting costs; change it in Settings.
        db.OrganizationSettings.Add(new OrganizationSettings { OrganizationId = org.Id, DelayPenaltyPerTonPerDay = 3.00m });

        foreach (var (email, name, role) in new[]
                 {
                     ("superadmin@demo.grainroute.local", "Sam Super", UserRole.SuperAdmin),
                     ("admin@demo.grainroute.local", "Olivia Admin", UserRole.OrganizationAdmin),
                     ("manager@demo.grainroute.local", "Maria Manager", UserRole.LogisticsManager),
                     ("dispatcher@demo.grainroute.local", "Dan Dispatcher", UserRole.Dispatcher),
                     ("analyst@demo.grainroute.local", "Ana Analyst", UserRole.Analyst),
                     ("viewer@demo.grainroute.local", "Victor Viewer", UserRole.ReadOnly)
                 })
        {
            var u = new User { OrganizationId = org.Id, Email = email, FullName = name, Role = role };
            u.PasswordHash = hasher.HashPassword(u, DemoPassword);
            db.Users.Add(u);
        }

        var cust1 = new Customer { OrganizationId = org.Id, Name = "Gulf Export Buyer A (demo)", ContactEmail = "buyer-a@example.com" };
        var cust2 = new Customer { OrganizationId = org.Id, Name = "Delta Feed Mills (demo)", ContactEmail = "orders@example.com" };
        db.Customers.AddRange(cust1, cust2);

        Terminal T(string code, string name, TerminalType type, string city, string st, double lat, double lon, bool barge, bool rail,
            bool truck, WaterwaySegment? seg, decimal? rm, decimal load, decimal storage, decimal available)
        {
            var t = new Terminal
            {
                OrganizationId = org.Id, Code = code, Name = name, Type = type, City = city, State = st, Location = P(lat, lon),
                SupportsBarge = barge, SupportsRail = rail, SupportsTruck = truck, WaterwaySegmentId = seg?.Id, RiverMile = rm,
                LoadingCapacityTonsPerDay = load, UnloadingCapacityTonsPerDay = load, StorageCapacityTons = storage,
                AvailableStorageTons = available, IsSimulated = true
            };
            db.Terminals.Add(t);
            return t;
        }

        var peoria = T("PEO", "Peoria River Terminal (demo)", TerminalType.RiverTerminal, "Peoria", "IL", 40.68, -89.60, true, true, true, segs["ILL-1"], 160m, 6000, 60000, 25000);
        var havana = T("HAV", "Havana Barge Loading (demo)", TerminalType.RiverTerminal, "Havana", "IL", 40.30, -90.06, true, false, true, segs["ILL-1"], 120m, 4000, 30000, 12000);
        var meredosia = T("MER", "Meredosia Grain Terminal (demo)", TerminalType.RiverTerminal, "Meredosia", "IL", 39.83, -90.56, true, false, true, segs["ILL-2"], 71m, 5000, 40000, 18000);
        var stl = T("STL", "St. Louis Harbor Transload (demo)", TerminalType.Transload, "St. Louis", "MO", 38.62, -90.19, true, true, true, segs["MMR"], 179m, 8000, 50000, 20000);
        var gulfA = T("GLA", "Gulf Export Terminal A (demo)", TerminalType.ExportTerminal, "near New Orleans", "LA", 29.97, -90.38, true, true, true, segs["LMR-3"], 125m, 20000, 120000, 50000);
        var gulfB = T("GLB", "Gulf Export Terminal B (demo)", TerminalType.ExportTerminal, "near Baton Rouge", "LA", 30.40, -91.20, true, true, true, segs["LMR-3"], 228m, 15000, 90000, 40000);
        var decatur = T("DEC", "Decatur Rail Loading (demo)", TerminalType.RailTerminal, "Decatur", "IL", 39.84, -88.95, false, true, true, null, null, 7000, 45000, 15000);

        db.GrainFacilities.AddRange(
            new GrainFacility { OrganizationId = org.Id, Name = "Bloomington Country Elevator (demo)", City = "Bloomington", State = "IL",
                Location = P(40.48, -88.99), CommodityCodes = new() { "CORN", "SOYBEANS" }, StorageCapacityTons = 35000, AvailableCapacityTons = 9000, IsSimulated = true },
            new GrainFacility { OrganizationId = org.Id, Name = "Galesburg Farmers Co-op (demo)", City = "Galesburg", State = "IL",
                Location = P(40.95, -90.37), CommodityCodes = new() { "CORN", "WHEAT", "SORGHUM" }, StorageCapacityTons = 20000, AvailableCapacityTons = 6000, IsSimulated = true });

        var railPeoria = new RailCorridor { OrganizationId = org.Id, Name = "Peoria - Gulf A rail corridor (demo)", RailroadOperator = "Class I carrier (demo)",
            OriginTerminalId = peoria.Id, DestinationTerminalId = gulfA.Id, DistanceMiles = 920, IsSimulated = true };
        var railDecatur = new RailCorridor { OrganizationId = org.Id, Name = "Decatur - Gulf B rail corridor (demo)", RailroadOperator = "Class I carrier (demo)",
            OriginTerminalId = decatur.Id, DestinationTerminalId = gulfB.Id, DistanceMiles = 840, IsSimulated = true };
        db.RailCorridors.AddRange(railPeoria, railDecatur);

        var now = DateTime.UtcNow;
        var today = now.Date;
        // DEMO rates - not market rates. Replace with contracted rates.
        db.TransportationRates.AddRange(
            new TransportationRate { OrganizationId = org.Id, Mode = TransportMode.Barge, Description = "Demo barge rate", RatePerTonMile = 0.012m, FixedCostPerTon = 2.00m, Source = SimSource, IsSimulated = true, ValidFrom = today.AddYears(-1) },
            new TransportationRate { OrganizationId = org.Id, Mode = TransportMode.Rail, Description = "Demo rail rate", RatePerTonMile = 0.034m, FixedCostPerTon = 4.00m, Source = SimSource, IsSimulated = true, ValidFrom = today.AddYears(-1) },
            new TransportationRate { OrganizationId = org.Id, Mode = TransportMode.Truck, Description = "Demo truck rate", RatePerTonMile = 0.11m, FixedCostPerTon = 3.00m, Source = SimSource, IsSimulated = true, ValidFrom = today.AddYears(-1) });

        // DEMO capacity offers - simulated, NOT real carrier availability.
        db.CapacityOffers.AddRange(
            new CapacityOffer { OrganizationId = org.Id, Mode = TransportMode.Rail, Description = "Shuttle train slot A", RailCorridorId = railPeoria.Id,
                AvailableTons = 4000, AvailableFrom = today.AddDays(-1), AvailableTo = today.AddDays(30), IsConfirmed = true, MinimumLotTons = 1000, Source = SimSource, IsSimulated = true },
            new CapacityOffer { OrganizationId = org.Id, Mode = TransportMode.Rail, Description = "Shuttle train slot B (tentative)", RailCorridorId = railPeoria.Id,
                AvailableTons = 3000, AvailableFrom = today.AddDays(-1), AvailableTo = today.AddDays(30), IsConfirmed = false, MinimumLotTons = 1000, Source = SimSource, IsSimulated = true },
            new CapacityOffer { OrganizationId = org.Id, Mode = TransportMode.Truck, Description = "Hopper truck pool Peoria-Meredosia", FromTerminalId = peoria.Id, ToTerminalId = meredosia.Id,
                AvailableTons = 2500, AvailableFrom = today.AddDays(-1), AvailableTo = today.AddDays(30), IsConfirmed = true, MinimumLotTons = 250, Source = SimSource, IsSimulated = true });

        db.EquipmentUnits.AddRange(
            new EquipmentUnit { OrganizationId = org.Id, Type = EquipmentType.Vessel, Reference = "MV Prairie Star (demo)", CapacityTons = 0, Operator = "Demo towing co." },
            new EquipmentUnit { OrganizationId = org.Id, Type = EquipmentType.Barge, Reference = "Tow PGL-15 (15 covered hoppers)", CapacityTons = 22500 });

        // Shipments. Costs = demo rate x approximate river miles x tons.
        Shipment S(string refNo, Customer c, int commodityId, decimal tons, Terminal o, Terminal d, TransportMode mode, int depDays, int transitDays,
            int deadlineDays, ShipmentStatus status, decimal costPerTon, DeliveryCommitment commit, params string[] route)
        {
            var s = new Shipment
            {
                OrganizationId = org.Id, ReferenceNumber = refNo, CustomerId = c.Id, CommodityId = commodityId, QuantityTons = tons,
                OriginTerminalId = o.Id, DestinationTerminalId = d.Id, Mode = mode,
                PlannedDepartureAt = today.AddDays(depDays).AddHours(8), ExpectedArrivalAt = today.AddDays(depDays + transitDays).AddHours(8),
                DeliveryDeadline = today.AddDays(deadlineDays).AddHours(17), Status = status, Commitment = commit,
                TransportationCost = Math.Round(costPerTon * tons, 2), EquipmentReference = mode == TransportMode.Barge ? "Tow PGL-15" : null,
                RouteDistanceMiles = route.Sum(code => segs[code].LengthMiles), CurrentRiskLevel = RiskLevel.Low, CurrentRiskScore = 0
            };
            for (var i = 0; i < route.Length; i++)
                s.RouteSegments.Add(new ShipmentRouteSegment { ShipmentId = s.Id, WaterwaySegmentId = segs[route[i]].Id, Sequence = i + 1 });
            db.Shipments.Add(s);
            db.ShipmentEvents.Add(new ShipmentEvent { OrganizationId = org.Id, ShipmentId = s.Id, EventType = "Created", OccurredAt = now, Description = "Demo shipment (simulated)." });
            return s;
        }

        var fullIllinoisRoute = new[] { "ILL-1", "ILL-2", "UMR-2", "MMR", "LMR-1", "LMR-2", "LMR-3" };
        S("GR-DEMO-0001", cust1, 1, 10000, peoria, gulfA, TransportMode.Barge, 3, 13, 17, ShipmentStatus.Scheduled, 19.50m, DeliveryCommitment.Flexible, fullIllinoisRoute);
        S("GR-DEMO-0002", cust1, 2, 7500, havana, gulfB, TransportMode.Barge, 1, 11, 16, ShipmentStatus.Scheduled, 18.80m, DeliveryCommitment.Hard, fullIllinoisRoute);
        S("GR-DEMO-0003", cust2, 1, 6000, stl, gulfA, TransportMode.Barge, -2, 8, 10, ShipmentStatus.InTransit, 12.40m, DeliveryCommitment.Flexible, "MMR", "LMR-1", "LMR-2", "LMR-3");
        S("GR-DEMO-0004", cust2, 3, 3500, decatur, gulfB, TransportMode.Rail, 2, 5, 9, ShipmentStatus.Planned, 32.60m, DeliveryCommitment.Flexible);
        var done1 = S("GR-DEMO-0005", cust1, 1, 9000, peoria, gulfA, TransportMode.Barge, -20, 13, -5, ShipmentStatus.Delivered, 19.10m, DeliveryCommitment.Flexible, fullIllinoisRoute);
        done1.ActualArrivalAt = today.AddDays(-7);
        var done2 = S("GR-DEMO-0006", cust2, 2, 5000, meredosia, gulfB, TransportMode.Barge, -18, 11, -9, ShipmentStatus.Delivered, 17.20m, DeliveryCommitment.Flexible, "ILL-2", "UMR-2", "MMR", "LMR-1", "LMR-2", "LMR-3");
        done2.ActualArrivalAt = today.AddDays(-6);

        await db.SaveChangesAsync(ct);
    }
}
