namespace GrainRoute.Optimization;

public interface IRecoveryOptimizer
{
    OptimizeResult Optimize(OptimizeRequest request);
}

/// <summary>One candidate way to move some or all of the shipment.</summary>
public sealed record RecoveryOption
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public IReadOnlyList<string> Modes { get; init; } = Array.Empty<string>();
    public decimal TransportCostPerTon { get; init; }
    public decimal TransshipmentCostPerTon { get; init; }
    public decimal HandlingCostPerTon { get; init; }
    public decimal StorageCostPerTon { get; init; }
    public decimal FixedCost { get; init; }
    /// <summary>null = no capacity information recorded, so the option is never recommended.</summary>
    public decimal? CapacityTons { get; init; }
    public bool CapacityConfirmed { get; init; }
    public DateTime ExpectedDeliveryAt { get; init; }
    public decimal MinLotTons { get; init; }
    public bool CommodityCompatible { get; init; } = true;
    public bool RouteFeasible { get; init; } = true;
    public string Notes { get; init; } = "";
}

public sealed record OptimizeRequest
{
    public Guid ShipmentId { get; init; }
    public decimal QuantityTons { get; init; }
    public DateTime DeliveryDeadline { get; init; }
    public bool HardDeadline { get; init; }
    public decimal DelayPenaltyPerTonPerDay { get; init; }
    public decimal OriginalTotalCost { get; init; }
    public bool AllowUnconfirmedCapacity { get; init; } = true;
    public IReadOnlyList<RecoveryOption> Options { get; init; } = Array.Empty<RecoveryOption>();
}

public sealed record CostBreakdown(
    decimal Transport, decimal Transshipment, decimal Handling, decimal Storage,
    decimal DelayPenalty, decimal Fixed, decimal Total);

public sealed record Allocation(
    string OptionId, string Name, string Kind, IReadOnlyList<string> Modes, decimal Tons,
    decimal CostPerTon, bool CapacityConfirmed, DateTime ExpectedDeliveryAt, int DaysLate);

public sealed record OptionEvaluation(
    string OptionId, string Name, string Kind, bool Eligible, bool FeasibleAlone,
    IReadOnlyList<string> Reasons, int DaysLate, DateTime ExpectedDeliveryAt,
    decimal? CapacityTons, bool CapacityConfirmed, CostBreakdown? Cost, decimal? AdditionalCostVsOriginal);

public sealed record OptimizedPlan(
    IReadOnlyList<Allocation> Allocations, CostBreakdown Cost, decimal AdditionalCostVsOriginal,
    DateTime ExpectedDeliveryAt, int DaysLate, bool MeetsDeadline, bool AllCapacityConfirmed);

public static class OptimizeStatus
{
    public const string Optimal = "OPTIMAL";
    public const string Infeasible = "INFEASIBLE";
    public const string NoOptions = "NO_OPTIONS";
}

public sealed record OptimizeResult(
    string Status, OptimizedPlan? Plan, IReadOnlyList<OptionEvaluation> Evaluations,
    IReadOnlyList<string> Explanation, string Solver = "Google OR-Tools (CBC)");
