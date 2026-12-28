using GrainRoute.Application.Disruptions;
using GrainRoute.Application.Network;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using GrainRoute.Optimization;
using GrainRoute.Prediction;

namespace GrainRoute.Application.Recovery;

public sealed record CandidateContext(
    Shipment Shipment,
    string CommodityCode,
    OrganizationSettings Settings,
    IReadOnlyList<Disruption> RouteDisruptions,
    IReadOnlyList<Disruption> AllActiveDisruptions,
    IReadOnlyList<TransportationRate> Rates,
    IReadOnlyList<CapacityOffer> Offers,
    IReadOnlyList<RailCorridor> Corridors,
    IReadOnlyList<Terminal> Terminals,
    IReadOnlyCollection<WaterwaySegment> Segments,
    DateTime Now);

public sealed record CandidateResult(IReadOnlyList<RecoveryOption> Options, IReadOnlyList<string> Notes);

/// <summary>
/// Builds recovery options from recorded data only: stored rates, recorded capacity offers and the network.
/// It never invents capacity: rail with no recorded offer is passed with unknown capacity, which the optimizer
/// rejects with a clear reason. Pure function of its inputs, so results are reproducible.
/// </summary>
public static class RecoveryCandidateBuilder
{
    private static readonly ShipmentStatus[] NotDeparted =
        { ShipmentStatus.Planned, ShipmentStatus.Scheduled, ShipmentStatus.AtRisk, ShipmentStatus.RecoveryRequired, ShipmentStatus.Delayed };

    public static TransportationRate? RateFor(IEnumerable<TransportationRate> rates, TransportMode mode, DateTime at) =>
        rates.Where(r => r.Mode == mode && r.ValidFrom <= at && (r.ValidTo == null || r.ValidTo >= at))
             .OrderByDescending(r => r.ValidFrom).FirstOrDefault();

    public static CandidateResult Build(CandidateContext c)
    {
        var s = c.Shipment;
        var set = c.Settings;
        var q = s.QuantityTons;
        var notes = new List<string>();
        var options = new List<RecoveryOption>();
        var origin = s.OriginTerminal ?? throw new InvalidOperationException("Origin terminal not loaded.");
        var dest = s.DestinationTerminal ?? throw new InvalidOperationException("Destination terminal not loaded.");
        var departed = !NotDeparted.Contains(s.Status);
        var start = c.Now > s.PlannedDepartureAt ? c.Now : s.PlannedDepartureAt;
        var originalCostPerTon = q > 0 ? s.TransportationCost / q : 0m;

        var delayInputs = c.RouteDisruptions.Select(d => new RiskDisruptionInput(d.Id, d.Type.ToString(), d.Severity.ToString(),
            d.Title, d.WaterwaySegment?.Name, DelayCalculator.EffectiveDelayHours(d, start), d.CapacityReductionPct)).ToList();
        var routeDelay = RulesRiskModel.CombinedDelayHours(delayInputs);
        var reduction = c.RouteDisruptions.Count > 0 ? c.RouteDisruptions.Max(d => d.CapacityReductionPct) : 0m;

        // 1. Continue with the original plan.
        var continueCost = reduction > 0 && reduction < 100 ? originalCostPerTon / (1 - reduction / 100m) : originalCostPerTon;
        options.Add(new RecoveryOption
        {
            Id = "continue-original", Name = $"Continue original {s.Mode.ToString().ToLowerInvariant()} plan",
            Kind = nameof(RecoveryOptionKind.ContinueOriginal), Modes = new[] { s.Mode.ToString() },
            TransportCostPerTon = Math.Round(continueCost, 4),
            CapacityTons = q, CapacityConfirmed = true,
            ExpectedDeliveryAt = s.ExpectedArrivalAt.AddHours((double)routeDelay),
            Notes = reduction > 0
                ? $"Keeps the booked equipment. Estimated delay {routeDelay:0} h. Barges load {reduction:0}% lighter, so cost per ton rises from ${originalCostPerTon:0.00} to ${continueCost:0.00}."
                : $"Keeps the booked equipment. Estimated delay {routeDelay:0} h from active disruptions."
        });

        // 2. Delay departure until the restriction is expected to end.
        if (!departed && c.RouteDisruptions.Count > 0)
        {
            if (c.RouteDisruptions.All(d => d.ExpectedEndAt.HasValue))
            {
                var end = c.RouteDisruptions.Max(d => d.ExpectedEndAt!.Value);
                var waitDays = end > s.PlannedDepartureAt ? (decimal)Math.Ceiling((end - s.PlannedDepartureAt).TotalDays) : 0m;
                var transit = s.ExpectedArrivalAt - s.PlannedDepartureAt;
                var newDeparture = s.PlannedDepartureAt.AddDays((double)waitDays);
                var queue = c.RouteDisruptions.Max(DelayCalculator.QueueHours);
                options.Add(new RecoveryOption
                {
                    Id = "delay-departure", Name = $"Delay departure {waitDays:0} day(s)",
                    Kind = nameof(RecoveryOptionKind.DelayDeparture), Modes = new[] { s.Mode.ToString() },
                    TransportCostPerTon = Math.Round(originalCostPerTon, 4),
                    StorageCostPerTon = set.StorageCostPerTonPerDay * waitDays,
                    CapacityTons = q, CapacityConfirmed = false,
                    ExpectedDeliveryAt = (newDeparture + transit).AddHours((double)queue),
                    Notes = $"Hold grain in storage until {end:yyyy-MM-dd HH:mm} UTC (expected end of restriction), then ship" +
                            (queue > 0 ? $" and wait about {queue:0} h for the vessel queue to clear. " : " normally. ") +
                            $"Storage ${set.StorageCostPerTonPerDay:0.00}/t/day. Carrier must accept the new date (not confirmed)."
                });
            }
            else notes.Add("Delay-departure option skipped: at least one disruption has no expected end time.");
        }

        if (departed)
        {
            notes.Add($"Shipment status is {s.Status}: grain is already moving, so transfer options are not modeled.");
            return new CandidateResult(options, notes);
        }

        var barge = RateFor(c.Rates, TransportMode.Barge, start);
        var rail = RateFor(c.Rates, TransportMode.Rail, start);
        var truck = RateFor(c.Rates, TransportMode.Truck, start);

        // 3. Rail diversion on recorded corridors from origin to destination.
        var corridors = c.Corridors.Where(r => r.OriginTerminalId == origin.Id && r.DestinationTerminalId == dest.Id).ToList();
        if (corridors.Count == 0) notes.Add("No rail corridor is recorded between the origin and destination terminals.");
        else if (rail is null) notes.Add("Rail option skipped: no rail rate is recorded.");
        else if (!origin.SupportsRail) notes.Add($"Rail option skipped: {origin.Name} has no rail loading.");
        else
        {
            foreach (var corridor in corridors)
            {
                var perTon = rail.RatePerTonMile * corridor.DistanceMiles + rail.FixedCostPerTon;
                var days = corridor.DistanceMiles / set.RailMilesPerDay + set.RailTerminalDwellDays;
                var corridorOffers = c.Offers.Where(o => o.Mode == TransportMode.Rail && o.RailCorridorId == corridor.Id
                    && o.AvailableFrom <= start && o.AvailableTo >= start && o.AvailableTons > 0).ToList();
                var routeOk = corridor.ServiceStatus != OperatingStatus.Closed;
                if (corridorOffers.Count == 0)
                {
                    options.Add(RailOption($"rail-{corridor.Id:N}", corridor, null, perTon, days, start, set, routeOk, true));
                    continue;
                }
                foreach (var offer in corridorOffers)
                {
                    var compatible = offer.CommodityCodes.Count == 0 || offer.CommodityCodes.Contains(c.CommodityCode);
                    options.Add(RailOption($"rail-{offer.Id:N}", corridor, offer, perTon, days, start, set, routeOk, compatible));
                }
            }
        }

        // 4. Truck to an alternate barge terminal below the disruption, then barge (transshipment).
        if (barge is null || truck is null) notes.Add("Alternate-terminal option skipped: barge or truck rate missing.");
        else
        {
            var truckOffers = c.Offers.Where(o => o.Mode == TransportMode.Truck && o.ToTerminal is not null
                && o.ToTerminalId != dest.Id && (o.FromTerminalId == null || o.FromTerminalId == origin.Id)
                && o.AvailableFrom <= start && o.AvailableTo >= start && o.AvailableTons > 0).ToList();
            foreach (var offer in truckOffers)
            {
                var alt = offer.ToTerminal!;
                if (!alt.SupportsBarge || alt.WaterwaySegmentId is null || dest.WaterwaySegmentId is null) continue;
                var route = RoutePlanner.FindRoute(c.Segments, alt.WaterwaySegmentId.Value, dest.WaterwaySegmentId.Value);
                var routeIds = route?.Select(r => r.Id).ToList() ?? new List<Guid>();
                var blocking = route is null ? null : c.AllActiveDisruptions.FirstOrDefault(d => d.EstimatedDelayHours > 0
                    && d.Type != DisruptionType.TerminalCongestion && RouteImpact.AffectsRoute(d, routeIds, alt, dest));
                var terminalBlocked = alt.OperatingStatus == OperatingStatus.Closed
                    || c.AllActiveDisruptions.Any(d => d.Type == DisruptionType.TerminalCongestion && d.TerminalId == alt.Id && d.Severity >= Severity.High);
                var roadMiles = GeoMath.RoadMiles(origin, alt, set.TruckRoadCircuityFactor);
                var bargeMiles = route is null ? 0m : RoutePlanner.DistanceMiles(route);
                var days = roadMiles / set.TruckMilesPerDay + set.TransloadDays + bargeMiles / set.BargeMilesPerDay;
                var compatible = offer.CommodityCodes.Count == 0 || offer.CommodityCodes.Contains(c.CommodityCode);
                var reason = route is null ? $"No barge route from {alt.Name} to {dest.Name}."
                    : blocking is not null ? $"Route from {alt.Name} also passes: {blocking.Title}."
                    : terminalBlocked ? $"{alt.Name} is closed or heavily congested." : "";
                options.Add(new RecoveryOption
                {
                    Id = $"alt-{offer.Id:N}", Name = $"Truck to {alt.Name}, then barge",
                    Kind = nameof(RecoveryOptionKind.AlternateTerminal), Modes = new[] { "Truck", "Barge" },
                    TransportCostPerTon = Math.Round(truck.RatePerTonMile * roadMiles + truck.FixedCostPerTon
                                                     + barge.RatePerTonMile * bargeMiles + barge.FixedCostPerTon, 4),
                    TransshipmentCostPerTon = set.TransshipmentCostPerTon,
                    HandlingCostPerTon = set.HandlingCostPerTon,
                    CapacityTons = Math.Min(offer.AvailableTons, alt.AvailableStorageTons),
                    CapacityConfirmed = offer.IsConfirmed,
                    ExpectedDeliveryAt = start.AddDays((double)days),
                    MinLotTons = offer.MinimumLotTons,
                    CommodityCompatible = compatible,
                    RouteFeasible = reason.Length == 0,
                    Notes = reason.Length > 0 ? reason
                        : $"{roadMiles:0} road miles by truck ({offer.Description}), transload at {alt.Name}, then {bargeMiles:0} river miles by barge. " +
                          $"Truck capacity {offer.AvailableTons:N0} t ({(offer.IsConfirmed ? "confirmed" : "not confirmed")}), terminal space {alt.AvailableStorageTons:N0} t."
                });
            }

            // 5. Truck directly to the destination (usually only practical for small partial quantities).
            foreach (var offer in c.Offers.Where(o => o.Mode == TransportMode.Truck && o.ToTerminalId == dest.Id
                         && (o.FromTerminalId == null || o.FromTerminalId == origin.Id)
                         && o.AvailableFrom <= start && o.AvailableTo >= start && o.AvailableTons > 0))
            {
                var roadMiles = GeoMath.RoadMiles(origin, dest, set.TruckRoadCircuityFactor);
                options.Add(new RecoveryOption
                {
                    Id = $"truck-{offer.Id:N}", Name = $"Truck direct to {dest.Name}",
                    Kind = nameof(RecoveryOptionKind.TruckDirect), Modes = new[] { "Truck" },
                    TransportCostPerTon = Math.Round(truck.RatePerTonMile * roadMiles + truck.FixedCostPerTon, 4),
                    HandlingCostPerTon = set.HandlingCostPerTon,
                    CapacityTons = offer.AvailableTons, CapacityConfirmed = offer.IsConfirmed,
                    ExpectedDeliveryAt = start.AddDays((double)(roadMiles / set.TruckMilesPerDay)),
                    MinLotTons = offer.MinimumLotTons,
                    CommodityCompatible = offer.CommodityCodes.Count == 0 || offer.CommodityCodes.Contains(c.CommodityCode),
                    Notes = $"{roadMiles:0} road miles. {offer.Description}."
                });
            }
        }

        return new CandidateResult(options, notes);
    }

    private static RecoveryOption RailOption(string id, RailCorridor corridor, CapacityOffer? offer, decimal perTon,
        decimal days, DateTime start, OrganizationSettings set, bool routeOk, bool compatible) => new()
    {
        Id = id,
        Name = $"Rail via {corridor.Name}" + (offer is null ? "" : $" ({offer.Description})"),
        Kind = nameof(RecoveryOptionKind.RailDiversion), Modes = new[] { "Rail" },
        TransportCostPerTon = Math.Round(perTon, 4),
        HandlingCostPerTon = set.HandlingCostPerTon,
        CapacityTons = offer?.AvailableTons,
        CapacityConfirmed = offer?.IsConfirmed ?? false,
        ExpectedDeliveryAt = start.AddDays((double)days),
        MinLotTons = offer?.MinimumLotTons ?? 0,
        CommodityCompatible = compatible,
        RouteFeasible = routeOk,
        Notes = offer is null
            ? $"{corridor.RailroadOperator}, {corridor.DistanceMiles:0} miles. No rail capacity is recorded for this corridor."
            : $"{corridor.RailroadOperator}, {corridor.DistanceMiles:0} miles, {days:0.0} days incl. terminal dwell. " +
              $"{offer.AvailableTons:N0} t offered ({(offer.IsConfirmed ? "confirmed" : "NOT confirmed")}). Source: {offer.Source}."
    };
}
