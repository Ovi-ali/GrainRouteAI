using GrainRoute.Optimization;

namespace GrainRoute.Tests.Unit;

/// <summary>
/// Optimization scenarios from the specification (section 9):
/// 1 normal barge, 2 low water, 3 lock closure, 4 terminal congestion, 5 alternative rail,
/// 6 partial truck diversion, 7 insufficient capacity, 8 missed deadline, 9 no feasible option.
/// Every optimal plan is checked against the hard rules: quantity, capacity, commodity, route, deadline, min lot.
/// </summary>
public class RecoveryOptimizerTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Deadline = Now.AddDays(14);
    private readonly RecoveryOptimizer _optimizer = new();

    private static RecoveryOption Opt(string id, string kind = "ContinueOriginal", decimal cost = 18m, decimal? cap = 10_000m,
        bool confirmed = true, int days = 12, decimal minLot = 0, bool route = true, bool commodity = true,
        decimal transship = 0, string[]? modes = null) => new()
    {
        Id = id, Name = id, Kind = kind, Modes = modes ?? new[] { "Barge" }, TransportCostPerTon = cost, CapacityTons = cap,
        CapacityConfirmed = confirmed, ExpectedDeliveryAt = Now.AddDays(days), MinLotTons = minLot, RouteFeasible = route,
        CommodityCompatible = commodity, TransshipmentCostPerTon = transship
    };

    private static OptimizeRequest Req(IEnumerable<RecoveryOption> options, decimal q = 10_000m, bool hard = false,
        decimal penalty = 1.5m, bool allowUnconfirmed = true) => new()
    {
        ShipmentId = Guid.NewGuid(), QuantityTons = q, DeliveryDeadline = Deadline, HardDeadline = hard,
        DelayPenaltyPerTonPerDay = penalty, OriginalTotalCost = 180_000m, AllowUnconfirmedCapacity = allowUnconfirmed,
        Options = options.ToList()
    };

    private static void AssertValidPlan(OptimizeRequest req, OptimizeResult res)
    {
        Assert.Equal(OptimizeStatus.Optimal, res.Status);
        Assert.NotNull(res.Plan);
        Assert.Equal(req.QuantityTons, res.Plan!.Allocations.Sum(a => a.Tons), 2);
        foreach (var a in res.Plan.Allocations)
        {
            var o = req.Options.Single(x => x.Id == a.OptionId);
            var e = res.Evaluations.Single(x => x.OptionId == a.OptionId);
            Assert.True(a.Tons <= o.CapacityTons + 0.01m, "capacity violated");
            Assert.True(o.CommodityCompatible && o.RouteFeasible && e.Eligible);
            if (req.HardDeadline) Assert.Equal(0, a.DaysLate);
            if (o.MinLotTons > 0) Assert.True(a.Tons + 0.01m >= o.MinLotTons, "minimum lot violated");
        }
    }

    [Fact]
    public void S1_NormalBarge_KeepsOriginalPlan()
    {
        var req = Req(new[] { Opt("barge"), Opt("rail", "RailDiversion", 37, days: 5, modes: new[] { "Rail" }) });
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        Assert.Equal(new[] { "barge" }, res.Plan!.Allocations.Select(a => a.OptionId));
        Assert.True(res.Plan.MeetsDeadline);
    }

    [Fact]
    public void S2_LowWater_HigherBargeCostStillCheapestWhenOnTime()
    {
        var req = Req(new[] { Opt("barge-lowwater", cost: 24m, days: 13), Opt("rail", "RailDiversion", 37, days: 5, modes: new[] { "Rail" }) });
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        Assert.Equal("barge-lowwater", res.Plan!.Allocations.Single().OptionId);
        Assert.Equal(240_000m, res.Plan.Cost.Transport);
    }

    [Fact]
    public void S3_LockClosure_DelayPenaltyShiftsVolumeToRail()
    {
        // Barge 6 days late: $18 + 6 x $5 = $48/t, rail $37/t but only 6,000 t.
        var req = Req(new[] { Opt("barge-delayed", days: 20), Opt("rail", "RailDiversion", 37, 6_000, days: 6, modes: new[] { "Rail" }) }, penalty: 5);
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        var tons = res.Plan!.Allocations.ToDictionary(a => a.OptionId, a => a.Tons);
        Assert.Equal(6_000m, tons["rail"]);
        Assert.Equal(4_000m, tons["barge-delayed"]);
        Assert.False(res.Plan.MeetsDeadline);
    }

    [Fact]
    public void S4_TerminalCongestion_AlternateTerminalChosen()
    {
        var req = Req(new[] { Opt("congested", days: 17), Opt("alt-terminal", "AlternateTerminal", 21, days: 12, transship: 2) }, penalty: 2);
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        Assert.Equal("alt-terminal", res.Plan!.Allocations.Single().OptionId);
    }

    [Fact]
    public void S5_AlternativeRail_HardDeadlineExcludesLateBarge()
    {
        var req = Req(new[] { Opt("barge-late", days: 18), Opt("rail", "RailDiversion", 37, days: 6, modes: new[] { "Rail" }) }, hard: true);
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        Assert.Equal("rail", res.Plan!.Allocations.Single().OptionId);
        var barge = res.Evaluations.Single(e => e.OptionId == "barge-late");
        Assert.False(barge.Eligible);
        Assert.Contains("hard", barge.Reasons[0]);
    }

    [Fact]
    public void S6_PartialTruckDiversion_RespectsCapacityAndMinLot()
    {
        var req = Req(new[] { Opt("barge-late", days: 17), Opt("truck-alt", "AlternateTerminal", 25, 1_500, days: 11, minLot: 500) }, penalty: 4);
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        var tons = res.Plan!.Allocations.ToDictionary(a => a.OptionId, a => a.Tons);
        Assert.Equal(1_500m, tons["truck-alt"]);
        Assert.Equal(8_500m, tons["barge-late"]);
    }

    [Fact]
    public void S7_InsufficientAlternativeCapacity_IsInfeasible()
    {
        var req = Req(new[] { Opt("rail", "RailDiversion", 37, 4_000, days: 6), Opt("truck", "TruckDirect", 90, 3_000, days: 4) });
        var res = _optimizer.Optimize(req);
        Assert.Equal(OptimizeStatus.Infeasible, res.Status);
        Assert.Null(res.Plan);
        var rail = res.Evaluations.Single(e => e.OptionId == "rail");
        Assert.False(rail.FeasibleAlone);
        Assert.Contains("4,000", rail.Reasons[^1]);
    }

    [Fact]
    public void S8_MissedDeadline_PenaltyIsCharged()
    {
        var req = Req(new[] { Opt("barge-late", days: 17) }, penalty: 2);
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        Assert.Equal(3, res.Plan!.DaysLate);
        Assert.Equal(3 * 2 * 10_000m, res.Plan.Cost.DelayPenalty);
        Assert.False(res.Plan.MeetsDeadline);
    }

    [Fact]
    public void S9_NoFeasibleOption()
    {
        var req = Req(new[]
        {
            Opt("closed-route", route: false), Opt("unknown-capacity", "RailDiversion", cap: null),
            Opt("wrong-commodity", "TruckDirect", commodity: false), Opt("late-hard", days: 30)
        }, hard: true);
        var res = _optimizer.Optimize(req);
        Assert.Equal(OptimizeStatus.NoOptions, res.Status);
        Assert.Null(res.Plan);
        Assert.All(res.Evaluations, e => Assert.False(e.Eligible));
        Assert.Contains(res.Evaluations.Single(e => e.OptionId == "unknown-capacity").Reasons, r => r.Contains("unknown"));
    }

    [Fact]
    public void UnconfirmedCapacity_ExcludedWhenNotAllowed()
    {
        var req = Req(new[] { Opt("barge"), Opt("rail-unconfirmed", "RailDiversion", 1, confirmed: false) }, allowUnconfirmed: false);
        var res = _optimizer.Optimize(req);
        AssertValidPlan(req, res);
        Assert.Equal("barge", res.Plan!.Allocations.Single().OptionId);
    }

    [Fact]
    public void SameInput_GivesSameOutput()
    {
        var req = Req(new[] { Opt("barge-late", days: 17), Opt("rail", "RailDiversion", 37, 6_000, days: 6) }, penalty: 5);
        var a = _optimizer.Optimize(req);
        var b = _optimizer.Optimize(req);
        Assert.Equal(a.Plan!.Cost, b.Plan!.Cost);
        Assert.Equal(a.Plan.Allocations.Select(x => (x.OptionId, x.Tons)), b.Plan.Allocations.Select(x => (x.OptionId, x.Tons)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(24, 1)]
    [InlineData(25, 2)]
    [InlineData(-5, 0)]
    public void DaysLate_RoundsUpToWholeDays(int hoursLate, int expected) =>
        Assert.Equal(expected, RecoveryOptimizer.DaysLate(Deadline.AddHours(hoursLate), Deadline));
}
