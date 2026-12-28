using GrainRoute.Application.Disruptions;
using GrainRoute.Application.Network;
using GrainRoute.Domain.Entities;
using GrainRoute.Domain.Enums;
using GrainRoute.Prediction;

namespace GrainRoute.Tests.Unit;

public class DisruptionRulesTests
{
    private readonly DisruptionRuleOptions _o = new();
    private static WaterwaySegment Seg() => new() { Name = "Middle Mississippi", ReferenceGauge = "St. Louis gauge", LowWaterStageFt = 0, CriticalLowStageFt = -5, FloodStageFt = 30 };

    [Theory]
    [InlineData(5.0, null)]
    [InlineData(-1.0, Severity.Medium)]
    [InlineData(-3.0, Severity.High)]
    [InlineData(-6.0, Severity.Critical)]
    public void LowWater_SeverityFollowsThresholds(double stage, Severity? expected)
    {
        var f = DisruptionRules.EvaluateWaterLevel(Seg(), (decimal)stage, _o);
        Assert.Equal(expected, f?.Severity);
        if (f is not null)
        {
            Assert.Equal(DisruptionType.LowWater, f.Type);
            Assert.Contains("St. Louis gauge", f.Explanation); // every alert explains itself
        }
    }

    [Fact]
    public void FloodStage_IsHighWater()
    {
        var f = DisruptionRules.EvaluateWaterLevel(Seg(), 31m, _o);
        Assert.Equal(DisruptionType.HighWater, f!.Type);
    }

    [Theory]
    [InlineData(4, Severity.Low)]
    [InlineData(8, Severity.Medium)]
    [InlineData(24, Severity.High)]
    [InlineData(120, Severity.Critical)]
    public void LockClosure_SeverityAndQueueDelay(int closureHours, Severity expected)
    {
        decimal hours = closureHours;
        var f = DisruptionRules.EvaluateLockClosure("LaGrange Lock", hours, _o);
        Assert.Equal(expected, f.Severity);
        Assert.Equal(Math.Round(hours * 1.25m, 1), f.DelayHours);
    }

    [Fact]
    public void TerminalCongestion_BelowThresholdIsNull() =>
        Assert.Null(DisruptionRules.EvaluateTerminalCongestion("T", 80, _o));

    [Fact]
    public void TerminalCongestion_CriticalAt95() =>
        Assert.Equal(Severity.Critical, DisruptionRules.EvaluateTerminalCongestion("T", 96, _o)!.Severity);
}

public class RoutePlannerTests
{
    private static WaterwaySegment S(string code, string up, string down, decimal len) =>
        new() { Code = code, Name = code, UpstreamNode = up, DownstreamNode = down, LengthMiles = len };

    private readonly List<WaterwaySegment> _net = new()
    {
        S("ILL-1", "PEORIA", "LAGRANGE", 82), S("ILL-2", "LAGRANGE", "GRAFTON", 80), S("UMR-1", "QUINCY", "GRAFTON", 109),
        S("UMR-2", "GRAFTON", "STLOUIS", 38), S("MMR", "STLOUIS", "CAIRO", 180), S("LMR-1", "CAIRO", "MEMPHIS", 219)
    };

    [Fact]
    public void FindsShortestChain()
    {
        var route = RoutePlanner.FindRoute(_net, _net[0].Id, _net[5].Id)!;
        Assert.Equal(new[] { "ILL-1", "ILL-2", "UMR-2", "MMR", "LMR-1" }, route.Select(r => r.Code));
        Assert.Equal(599m, RoutePlanner.DistanceMiles(route));
    }

    [Fact]
    public void AvoidingASegmentCanMakeRouteImpossible() =>
        Assert.Null(RoutePlanner.FindRoute(_net, _net[0].Id, _net[5].Id, new HashSet<Guid> { _net[3].Id }));

    [Fact]
    public void LockUpstreamOfOrigin_IsNotPassed()
    {
        var seg = _net[1];
        var lockOnSeg = new WaterwayLock { WaterwaySegmentId = seg.Id, RiverMile = 80.2m, Name = "LaGrange" };
        var meredosia = new Terminal { WaterwaySegmentId = seg.Id, RiverMile = 71 };
        var peoria = new Terminal { WaterwaySegmentId = _net[0].Id, RiverMile = 160 };
        var dest = new Terminal { WaterwaySegmentId = _net[5].Id, RiverMile = 800 };
        Assert.False(RouteImpact.PassesLock(new[] { seg.Id, _net[3].Id }, meredosia, dest, lockOnSeg));
        Assert.True(RouteImpact.PassesLock(new[] { _net[0].Id, seg.Id, _net[3].Id }, peoria, dest, lockOnSeg));
    }
}

public class RiskModelTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
    private readonly RulesRiskModel _model = new();

    private static RiskInput Input(IReadOnlyList<RiskDisruptionInput>? d = null, int arrivalDays = 10, int deadlineDays = 14,
        bool hard = false, string status = "Scheduled") =>
        new(Guid.NewGuid(), "Barge", status, 10_000, Now, Now.AddDays(arrivalDays), Now.AddDays(deadlineDays), hard,
            d ?? Array.Empty<RiskDisruptionInput>(), new RiskThresholds());

    private static RiskDisruptionInput D(string sev = "High", decimal delay = 48, decimal red = 0) =>
        new(Guid.NewGuid(), "LockClosure", sev, "LaGrange Lock closed", "Illinois River", delay, red);

    [Fact]
    public void NoDisruption_IsLowRisk_WithLowConfidence()
    {
        var r = _model.Assess(Input());
        Assert.Equal(0, r.Score);
        Assert.Equal("Low", r.Level);
        Assert.Equal("Low", r.ConfidenceLevel); // never claims validated accuracy
    }

    [Fact]
    public void CriticalDisruptionMissingHardDeadline_IsCritical_AndFullyExplained()
    {
        var r = _model.Assess(Input(new[] { D("Critical", 150) }, hard: true));
        Assert.Equal("Critical", r.Level);
        Assert.Equal(r.Score, r.Factors.Sum(f => f.Points));
        Assert.Contains(r.Factors, f => f.Name == "Deadline missed");
        Assert.Contains(r.Factors, f => f.Name == "Hard delivery commitment");
    }

    [Fact]
    public void OverlapRule_CombinesDelays() =>
        Assert.Equal(48m + 0.5m * 34m, RulesRiskModel.CombinedDelayHours(new[] { D(delay: 48), D(delay: 24), D(delay: 10) }));

    [Fact]
    public void ClosedShipment_ScoresZero() =>
        Assert.Equal(0, _model.Assess(Input(new[] { D("Critical") }, status: "Delivered")).Score);
}
