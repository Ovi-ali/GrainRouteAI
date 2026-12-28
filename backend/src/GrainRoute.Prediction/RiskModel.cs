namespace GrainRoute.Prediction;

/// <summary>
/// Shipment risk prediction - version "rules-v1".
///
/// A transparent, deterministic rule model. It is NOT machine learning and has NOT been validated
/// against real operational outcomes, so it always reports LOW confidence. Every point added to the
/// score is returned as a named factor, so users can see exactly why a shipment is at risk.
///
/// This class can later be replaced by an ML.NET model behind the same <see cref="IRiskModel"/> contract,
/// once enough reliable historical shipment outcomes exist to train and validate one.
/// Prediction is kept in its own project, separate from mathematical optimization.
/// </summary>
public sealed class RulesRiskModel : IRiskModel
{
    public const string Version = "rules-v1";

    public static readonly IReadOnlyDictionary<string, int> SeverityPoints = new Dictionary<string, int>
    {
        ["Low"] = 10, ["Medium"] = 25, ["High"] = 40, ["Critical"] = 55
    };

    public const int AdditionalDisruptionPoints = 5;
    public const int AdditionalDisruptionCap = 15;
    public const int MissedDeadlinePoints = 30;
    public const int TightSlackPoints = 15;   // less than 48 h buffer
    public const int LowSlackPoints = 5;      // less than 96 h buffer
    public const int HardCommitmentPoints = 10;
    public const int CapacityReductionPoints = 5;
    public const decimal CapacityReductionTriggerPct = 20m;

    /// <summary>Delays on one route partly overlap: total = largest + 50% of the others.</summary>
    public const decimal OverlapFactor = 0.5m;

    public string ModelVersion => Version;

    public static decimal CombinedDelayHours(IEnumerable<RiskDisruptionInput> disruptions)
    {
        var delays = disruptions.Select(d => Math.Max(0m, d.EstimatedDelayHours)).OrderByDescending(x => x).ToList();
        if (delays.Count == 0) return 0m;
        return delays[0] + OverlapFactor * delays.Skip(1).Sum();
    }

    public static string Classify(int score, RiskThresholds t) =>
        score >= t.Critical ? "Critical" : score >= t.High ? "High" : score >= t.Medium ? "Medium" : "Low";

    public RiskResult Assess(RiskInput input)
    {
        var factors = new List<RiskFactor>();
        const string confidenceNote = "Rule-based estimate (rules-v1). Not yet validated against historical shipment outcomes.";

        if (input.Status is "Delivered" or "Cancelled")
        {
            return new RiskResult(0, "Low", input.ExpectedArrivalAt, 0m, null, "Low", confidenceNote,
                new List<RiskFactor> { new("Shipment closed", 0, $"Status is {input.Status}.") }, Version);
        }

        var score = 0;
        RiskDisruptionInput? worst = null;
        if (input.Disruptions.Count > 0)
        {
            worst = input.Disruptions
                .OrderByDescending(d => SeverityPoints.GetValueOrDefault(d.Severity))
                .ThenByDescending(d => d.EstimatedDelayHours)
                .First();
            var pts = SeverityPoints.GetValueOrDefault(worst.Severity);
            score += pts;
            factors.Add(new("Disruption severity", pts, $"{worst.Severity} disruption on route: {worst.Title}"));

            var extra = input.Disruptions.Count - 1;
            if (extra > 0)
            {
                pts = Math.Min(AdditionalDisruptionCap, extra * AdditionalDisruptionPoints);
                score += pts;
                factors.Add(new("Multiple disruptions", pts, $"{extra} more active disruption(s) on the same route."));
            }

            var maxReduction = input.Disruptions.Max(d => d.CapacityReductionPct);
            if (maxReduction >= CapacityReductionTriggerPct)
            {
                score += CapacityReductionPoints;
                factors.Add(new("Reduced barge loading", CapacityReductionPoints,
                    $"Barges can carry about {maxReduction:0}% less than normal."));
            }
        }

        var delay = CombinedDelayHours(input.Disruptions);
        var predicted = input.ExpectedArrivalAt.AddHours((double)delay);
        if (delay > 0)
            factors.Add(new("Estimated delay", 0,
                $"About {delay:0} h added to the planned arrival (largest delay + {OverlapFactor * 100:0}% of other delays)."));

        var slack = (decimal)(input.DeliveryDeadline - predicted).TotalHours;
        if (slack < 0)
        {
            score += MissedDeadlinePoints;
            factors.Add(new("Deadline missed", MissedDeadlinePoints, $"Predicted arrival is {-slack:0} h after the delivery deadline."));
            if (input.HardDeadline)
            {
                score += HardCommitmentPoints;
                factors.Add(new("Hard delivery commitment", HardCommitmentPoints,
                    "The customer deadline is contractual (no late delivery allowed)."));
            }
        }
        else if (slack < 48)
        {
            score += TightSlackPoints;
            factors.Add(new("Little time buffer", TightSlackPoints, $"Only {slack:0} h between predicted arrival and the deadline."));
        }
        else if (slack < 96)
        {
            score += LowSlackPoints;
            factors.Add(new("Small time buffer", LowSlackPoints, $"{slack:0} h between predicted arrival and the deadline."));
        }

        if (factors.Count == 0)
            factors.Add(new("No risk drivers", 0, "No active disruptions on the route and enough time buffer."));

        score = Math.Clamp(score, 0, 100);
        return new RiskResult(score, Classify(score, input.Thresholds), predicted, Math.Round(delay, 1),
            worst?.SegmentName, "Low", confidenceNote, factors, Version);
    }
}
