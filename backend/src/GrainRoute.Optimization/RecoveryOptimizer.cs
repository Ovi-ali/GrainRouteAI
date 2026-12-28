using Google.OrTools.LinearSolver;

namespace GrainRoute.Optimization;

/// <summary>
/// Recovery optimization (mathematical optimization, kept separate from risk prediction).
///
///   minimise   sum_i (unitCost_i + latePenalty_i) * x_i + fixedCost_i * y_i
///   subject to sum_i x_i = Q                       ship exactly the shipment quantity
///              x_i &lt;= capacity_i * y_i             never above available capacity
///              x_i &gt;= minLot_i * y_i               minimum lot when an option is used
///              x_i = 0 for options that fail a check (route, commodity, unknown capacity,
///                    unconfirmed capacity when not allowed, late on a hard deadline)
///              x_i &gt;= 0, y_i in {0,1}
///
///   unitCost_i    = transport + transshipment + handling + storage cost per ton
///   latePenalty_i = delay penalty per ton per day * whole days late
///
/// Solved with Google OR-Tools (CBC). Same input always gives the same output.
/// </summary>
public sealed class RecoveryOptimizer : IRecoveryOptimizer
{
    private const double TonsTolerance = 0.001;

    public static int DaysLate(DateTime delivery, DateTime deadline)
    {
        var lateHours = (delivery - deadline).TotalHours;
        return lateHours <= 0 ? 0 : (int)Math.Ceiling(lateHours / 24.0 - 1e-9);
    }

    private static (decimal transport, decimal trans, decimal handling, decimal storage, decimal penalty) UnitCosts(
        RecoveryOption o, int late, decimal penaltyPerDay) =>
        (o.TransportCostPerTon, o.TransshipmentCostPerTon, o.HandlingCostPerTon, o.StorageCostPerTon, late * penaltyPerDay);

    private static decimal UnitTotal(RecoveryOption o, int late, decimal penaltyPerDay)
    {
        var u = UnitCosts(o, late, penaltyPerDay);
        return u.transport + u.trans + u.handling + u.storage + u.penalty;
    }

    private static CostBreakdown Breakdown(decimal t, decimal ts, decimal h, decimal s, decimal p, decimal f) =>
        new(Math.Round(t, 2), Math.Round(ts, 2), Math.Round(h, 2), Math.Round(s, 2), Math.Round(p, 2), Math.Round(f, 2),
            Math.Round(t + ts + h + s + p + f, 2));

    private static List<string> EligibilityReasons(RecoveryOption o, OptimizeRequest req, int late)
    {
        var reasons = new List<string>();
        if (!o.RouteFeasible) reasons.Add("Route is not feasible (blocked or not connected).");
        if (!o.CommodityCompatible) reasons.Add("Carrier or terminal cannot handle this commodity.");
        if (o.CapacityTons is null)
            reasons.Add("No capacity information recorded - availability is unknown, so it is not recommended.");
        else if (o.CapacityTons <= (decimal)TonsTolerance) reasons.Add("No capacity available.");
        if (!o.CapacityConfirmed && !req.AllowUnconfirmedCapacity)
            reasons.Add("Capacity is not confirmed and unconfirmed capacity is not allowed by settings.");
        if (req.HardDeadline && late > 0) reasons.Add($"Arrives {late} day(s) after a hard (contractual) deadline.");
        return reasons;
    }

    public OptimizeResult Optimize(OptimizeRequest req)
    {
        if (req.QuantityTons <= 0) throw new ArgumentException("QuantityTons must be greater than zero.");
        var q = req.QuantityTons;
        var penalty = req.DelayPenaltyPerTonPerDay;
        var evaluations = new List<OptionEvaluation>();
        var eligible = new List<RecoveryOption>();
        var lateById = new Dictionary<string, int>();

        foreach (var o in req.Options)
        {
            var late = DaysLate(o.ExpectedDeliveryAt, req.DeliveryDeadline);
            lateById[o.Id] = late;
            var reasons = EligibilityReasons(o, req, late);
            var isEligible = reasons.Count == 0;
            if (isEligible) eligible.Add(o);

            var feasibleAlone = isEligible;
            if (isEligible && o.CapacityTons is { } cap && cap + (decimal)TonsTolerance < q)
            {
                feasibleAlone = false;
                reasons.Add($"Can carry only {cap:N0} t of the {q:N0} t alone.");
            }
            if (isEligible && o.MinLotTons > q + (decimal)TonsTolerance)
            {
                feasibleAlone = false;
                reasons.Add($"Minimum lot {o.MinLotTons:N0} t is larger than the shipment.");
            }

            CostBreakdown? cost = null;
            decimal? extra = null;
            if (feasibleAlone)
            {
                var u = UnitCosts(o, late, penalty);
                cost = Breakdown(u.transport * q, u.trans * q, u.handling * q, u.storage * q, u.penalty * q, o.FixedCost);
                extra = Math.Round(cost.Total - req.OriginalTotalCost, 2);
            }
            evaluations.Add(new OptionEvaluation(o.Id, o.Name, o.Kind, isEligible, feasibleAlone, reasons, late,
                o.ExpectedDeliveryAt, o.CapacityTons, o.CapacityConfirmed, cost, extra));
        }

        if (eligible.Count == 0)
            return new OptimizeResult(OptimizeStatus.NoOptions, null, evaluations,
                new[] { "No recovery option passed the feasibility checks. See the reasons for each option." });

        using var solver = Solver.CreateSolver("CBC") ?? Solver.CreateSolver("SCIP")
            ?? throw new InvalidOperationException("No OR-Tools MIP solver available.");

        var x = new Dictionary<string, Variable>();
        var y = new Dictionary<string, Variable>();
        var qty = solver.MakeConstraint((double)q, (double)q, "ship_full_quantity");
        foreach (var o in eligible)
        {
            var cap = (double)Math.Min(o.CapacityTons ?? 0m, q);
            x[o.Id] = solver.MakeNumVar(0.0, cap, $"x_{o.Id}");
            y[o.Id] = solver.MakeBoolVar($"y_{o.Id}");
            qty.SetCoefficient(x[o.Id], 1);

            var capLink = solver.MakeConstraint(double.NegativeInfinity, 0.0, $"cap_{o.Id}");
            capLink.SetCoefficient(x[o.Id], 1);
            capLink.SetCoefficient(y[o.Id], -cap);

            if (o.MinLotTons > 0)
            {
                var minLot = solver.MakeConstraint(0.0, double.PositiveInfinity, $"minlot_{o.Id}");
                minLot.SetCoefficient(x[o.Id], 1);
                minLot.SetCoefficient(y[o.Id], -(double)o.MinLotTons);
            }
        }

        var objective = solver.Objective();
        foreach (var o in eligible)
        {
            objective.SetCoefficient(x[o.Id], (double)UnitTotal(o, lateById[o.Id], penalty));
            objective.SetCoefficient(y[o.Id], (double)o.FixedCost);
        }
        objective.SetMinimization();

        var status = solver.Solve();
        if (status is not (Solver.ResultStatus.OPTIMAL or Solver.ResultStatus.FEASIBLE))
        {
            var totalCap = eligible.Sum(o => Math.Min(o.CapacityTons ?? 0m, q));
            return new OptimizeResult(OptimizeStatus.Infeasible, null, evaluations, new[]
            {
                $"No combination of eligible options can move {q:N0} t.",
                $"Total eligible capacity is {totalCap:N0} t."
            });
        }

        var allocations = new List<Allocation>();
        decimal t = 0, ts = 0, h = 0, s = 0, p = 0, f = 0;
        foreach (var o in eligible)
        {
            var tonsD = x[o.Id].SolutionValue();
            if (tonsD <= TonsTolerance) continue;
            var tons = Math.Round((decimal)tonsD, 3);
            var late = lateById[o.Id];
            var u = UnitCosts(o, late, penalty);
            t += u.transport * tons; ts += u.trans * tons; h += u.handling * tons; s += u.storage * tons; p += u.penalty * tons;
            f += o.FixedCost;
            allocations.Add(new Allocation(o.Id, o.Name, o.Kind, o.Modes, tons, Math.Round(UnitTotal(o, late, penalty), 4),
                o.CapacityConfirmed, o.ExpectedDeliveryAt, late));
        }

        var cost = Breakdown(t, ts, h, s, p, f);
        var maxLate = allocations.Max(a => a.DaysLate);
        var plan = new OptimizedPlan(allocations, cost, Math.Round(cost.Total - req.OriginalTotalCost, 2),
            allocations.Max(a => a.ExpectedDeliveryAt), maxLate, maxLate == 0, allocations.All(a => a.CapacityConfirmed));

        var explanation = new List<string> { $"Lowest total cost found by the optimizer: ${cost.Total:N2} for {q:N0} t." };
        foreach (var a in allocations)
        {
            var timing = a.DaysLate == 0 ? "on time" : $"{a.DaysLate} day(s) late";
            var conf = a.CapacityConfirmed ? "confirmed capacity" : "capacity NOT confirmed";
            explanation.Add($"{a.Tons:N0} t via {a.Name} at ${a.CostPerTon:N2}/t ({timing}, {conf}).");
        }
        if (!plan.AllCapacityConfirmed) explanation.Add("Some capacity is unconfirmed - confirm with the carrier before approval.");
        if (!plan.MeetsDeadline) explanation.Add("Part of the quantity arrives after the deadline; the delay penalty is included in the cost.");

        return new OptimizeResult(OptimizeStatus.Optimal, plan, evaluations, explanation);
    }
}
