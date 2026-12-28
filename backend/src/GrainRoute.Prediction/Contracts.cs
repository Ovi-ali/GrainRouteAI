namespace GrainRoute.Prediction;

/// <summary>Contract for any risk model (rules today, ML.NET later).</summary>
public interface IRiskModel
{
    string ModelVersion { get; }
    RiskResult Assess(RiskInput input);
}

public sealed record RiskThresholds(int Medium = 35, int High = 60, int Critical = 80);

public sealed record RiskDisruptionInput(
    Guid Id,
    string Type,
    string Severity,
    string Title,
    string? SegmentName,
    decimal EstimatedDelayHours,
    decimal CapacityReductionPct);

public sealed record RiskInput(
    Guid ShipmentId,
    string Mode,
    string Status,
    decimal QuantityTons,
    DateTime PlannedDepartureAt,
    DateTime ExpectedArrivalAt,
    DateTime DeliveryDeadline,
    bool HardDeadline,
    IReadOnlyList<RiskDisruptionInput> Disruptions,
    RiskThresholds Thresholds);

public sealed record RiskFactor(string Name, int Points, string Detail);

public sealed record RiskResult(
    int Score,
    string Level,
    DateTime PredictedArrivalAt,
    decimal EstimatedDelayHours,
    string? AffectedSegment,
    string ConfidenceLevel,
    string ConfidenceNote,
    IReadOnlyList<RiskFactor> Factors,
    string ModelVersion);
