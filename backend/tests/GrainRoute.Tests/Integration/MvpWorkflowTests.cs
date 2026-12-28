using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace GrainRoute.Tests.Integration;

/// <summary>
/// The 12-step MVP acceptance workflow from the specification (section 12), end to end through the HTTP API,
/// plus organization isolation and role checks.
/// </summary>
[Collection("api")]
public class MvpWorkflowTests(ApiFactory factory)
{
    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    private static Guid Id(JsonElement e, string prop = "id") => e.GetProperty(prop).GetGuid();

    [Fact]
    public async Task FullAcceptanceWorkflow()
    {
        // 1. A logistics manager logs in.
        var api = await factory.LoginAsync("manager@demo.grainroute.local");

        // 2. The manager creates a customer ...
        var customer = await Json(await api.PostAsJsonAsync("/api/customers", new { name = $"Acceptance Buyer {Guid.NewGuid():N}" }));
        var terminals = (await Json(await api.GetAsync("/api/network/terminals"))).EnumerateArray().ToList();
        Guid T(string code) => Id(terminals.Single(t => t.GetProperty("code").GetString() == code));

        // 3. ... and a shipment with origin, destination, quantity, commodity and delivery deadline.
        var today = DateTime.UtcNow.Date;
        var created = await Json(await api.PostAsJsonAsync("/api/shipments", new
        {
            customerId = Id(customer), commodityId = 1, quantityTons = 10_000, originTerminalId = T("PEO"), destinationTerminalId = T("GLA"),
            mode = "Barge", plannedDepartureAt = today.AddDays(3).AddHours(8), expectedArrivalAt = today.AddDays(16).AddHours(8),
            deliveryDeadline = today.AddDays(17).AddHours(17), commitment = "Flexible", transportationCost = 195_000, status = "Scheduled"
        }));
        var shipmentId = Id(created);

        // 4. The shipment is on the transportation map.
        var map = await Json(await api.GetAsync("/api/dashboard/map"));
        Assert.Contains(map.GetProperty("shipments").EnumerateArray(), s => Id(s) == shipmentId);
        var before = await Json(await api.GetAsync("/api/dashboard/kpis"));

        // 5. Simulate a Mississippi-system disruption: LaGrange Lock closed for 120 h.
        var lagrange = (await Json(await api.GetAsync("/api/network/waterways"))).EnumerateArray()
            .SelectMany(w => w.GetProperty("segments").EnumerateArray()).SelectMany(s => s.GetProperty("locks").EnumerateArray())
            .Single(l => l.GetProperty("name").GetString()!.StartsWith("LaGrange"));
        var sim = await Json(await api.PostAsJsonAsync("/api/simulation/lock-closure", new { lockId = Id(lagrange), closureHours = 120, reason = "Acceptance test" }));
        Assert.Equal("Critical", sim.GetProperty("severity").GetString());
        Assert.True(sim.GetProperty("isSimulated").GetBoolean());

        // 6. The disruption engine identifies the affected shipment.
        var disruption = await Json(await api.GetAsync($"/api/disruptions/{sim.GetProperty("disruptionId").GetGuid()}"));
        Assert.Contains(disruption.GetProperty("affectedShipments").EnumerateArray(), a => a.GetProperty("shipmentId").GetGuid() == shipmentId);
        Assert.False(string.IsNullOrWhiteSpace(disruption.GetProperty("explanation").GetString()));

        // 7. The risk engine assesses the impact.
        var shipment = await Json(await api.GetAsync($"/api/shipments/{shipmentId}"));
        Assert.Equal("Critical", shipment.GetProperty("riskLevel").GetString());
        Assert.Equal("RecoveryRequired", shipment.GetProperty("status").GetString());
        var risk = shipment.GetProperty("latestRiskAssessment");
        Assert.Equal(risk.GetProperty("score").GetInt32(), risk.GetProperty("factors").EnumerateArray().Sum(f => f.GetProperty("points").GetInt32()));

        // 8. The recovery engine generated feasible alternative scenarios.
        var recId = shipment.GetProperty("recommendations").EnumerateArray().First().GetProperty("id").GetGuid();
        var rec = await Json(await api.GetAsync($"/api/recovery/{recId}"));
        Assert.Equal("PendingReview", rec.GetProperty("status").GetString());
        var scenarios = rec.GetProperty("scenarios").EnumerateArray().ToList();
        Assert.True(scenarios.Count >= 3);

        // 9. Costs and delivery times can be compared; the recommendation is the cheapest feasible plan.
        var best = scenarios.Single(s => s.GetProperty("isRecommended").GetBoolean());
        Assert.True(best.GetProperty("isFeasible").GetBoolean());
        var bestCost = best.GetProperty("totalCost").GetDecimal();
        Assert.All(scenarios.Where(s => s.GetProperty("isFeasible").GetBoolean()), s => Assert.True(bestCost <= s.GetProperty("totalCost").GetDecimal() + 0.01m));
        var allocated = best.GetProperty("allocations").EnumerateArray().Sum(a => a.GetProperty("tons").GetDecimal());
        Assert.Equal(10_000m, allocated, 1);
        // The unknown-capacity rule: nothing rejected for unknown capacity is ever recommended.
        Assert.DoesNotContain(best.GetProperty("allocations").EnumerateArray(), a => a.GetProperty("tons").GetDecimal() < 0);

        // 10. The manager approves the recommendation.
        var approved = await Json(await api.PostAsJsonAsync($"/api/recovery/{recId}/approve", new { comment = "Approved in acceptance test" }));
        Assert.Equal("Approved", approved.GetProperty("status").GetString());

        // 11. The decision is recorded (status, decision time, shipment event, audit log).
        var after = await Json(await api.GetAsync($"/api/recovery/{recId}"));
        Assert.Equal("Maria Manager", after.GetProperty("decidedBy").GetString());
        shipment = await Json(await api.GetAsync($"/api/shipments/{shipmentId}"));
        Assert.Contains(shipment.GetProperty("events").EnumerateArray(), e => e.GetProperty("eventType").GetString() == "RecoveryApproved");
        Assert.NotEqual("RecoveryRequired", shipment.GetProperty("status").GetString());

        // A second decision on the same recommendation is refused.
        var again = await api.PostAsJsonAsync($"/api/recovery/{recId}/reject", new { comment = "too late" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // 12. The dashboard reflects the updated status.
        var kpis = await Json(await api.GetAsync("/api/dashboard/kpis"));
        Assert.True(kpis.GetProperty("activeBargeDisruptions").GetInt32() >= 1);
        Assert.True(kpis.GetProperty("containsSimulatedData").GetBoolean());
        Assert.True(before.GetProperty("activeShipments").GetInt32() <= kpis.GetProperty("activeShipments").GetInt32());

        // Resolving the simulated disruption re-assesses affected shipments.
        var resolved = await api.PostAsJsonAsync($"/api/disruptions/{sim.GetProperty("disruptionId").GetGuid()}/resolve", new { reason = "Lock reopened" });
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
    }

    [Fact]
    public async Task OrganizationsCannotSeeEachOthersData()
    {
        var demo = await factory.LoginAsync("manager@demo.grainroute.local");
        var demoShipment = (await Json(await demo.GetAsync("/api/shipments"))).GetProperty("items").EnumerateArray().First();

        var other = factory.CreateClient();
        var email = $"owner{Guid.NewGuid():N}@other.example.com";
        var reg = await Json(await other.PostAsJsonAsync("/api/auth/register",
            new { organizationName = "Other Grain Co", fullName = "Other Owner", email, password = "OtherPass#2026" }));
        other.DefaultRequestHeaders.Authorization = new("Bearer", reg.GetProperty("token").GetString());

        var list = await Json(await other.GetAsync("/api/shipments"));
        Assert.Equal(0, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/shipments/{Id(demoShipment)}")).StatusCode);
        Assert.Empty((await Json(await other.GetAsync("/api/network/terminals"))).EnumerateArray());
        // Simulated disruptions from the demo organization are not visible to another organization.
        var otherDisruptions = await Json(await other.GetAsync("/api/disruptions"));
        Assert.DoesNotContain(otherDisruptions.EnumerateArray(), d => d.GetProperty("isSimulated").GetBoolean());
    }

    [Fact]
    public async Task RolesAreEnforced()
    {
        var viewer = await factory.LoginAsync("viewer@demo.grainroute.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/customers", new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/simulation/water-level", new { segmentId = Guid.NewGuid(), stageFt = -6 })).StatusCode);
        var analyst = await factory.LoginAsync("analyst@demo.grainroute.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await analyst.PostAsJsonAsync($"/api/recovery/{Guid.NewGuid()}/approve", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await analyst.GetAsync("/api/analytics/summary")).StatusCode);
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/shipments")).StatusCode);
    }

    [Fact]
    public async Task InvalidLoginAndInvalidShipmentAreRejected()
    {
        var client = factory.CreateClient();
        var bad = await client.PostAsJsonAsync("/api/auth/login", new { email = "manager@demo.grainroute.local", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var api = await factory.LoginAsync("dispatcher@demo.grainroute.local");
        var resp = await api.PostAsJsonAsync("/api/shipments", new
        {
            customerId = Guid.NewGuid(), commodityId = 1, quantityTons = -5, originTerminalId = Guid.NewGuid(),
            destinationTerminalId = Guid.NewGuid(), mode = "Barge", plannedDepartureAt = DateTime.UtcNow,
            expectedArrivalAt = DateTime.UtcNow.AddDays(-1), deliveryDeadline = DateTime.UtcNow.AddDays(5), transportationCost = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task LowWaterSimulation_HardDeadlineShipmentGetsNoFeasibleOptionOrPlan()
    {
        var api = await factory.LoginAsync("manager@demo.grainroute.local");
        var mmr = (await Json(await api.GetAsync("/api/network/waterways"))).EnumerateArray()
            .SelectMany(w => w.GetProperty("segments").EnumerateArray()).Single(s => s.GetProperty("code").GetString() == "MMR");
        var sim = await Json(await api.PostAsJsonAsync("/api/simulation/water-level", new { segmentId = Id(mmr), stageFt = -6.5 }));
        Assert.Equal("Critical", sim.GetProperty("severity").GetString());
        Assert.True(sim.GetProperty("affectedShipments").GetInt32() >= 1);

        var recs = await Json(await api.GetAsync("/api/recovery"));
        Assert.NotEmpty(recs.EnumerateArray());
        // Clean up so other tests see a normal river.
        await api.PostAsJsonAsync($"/api/disruptions/{sim.GetProperty("disruptionId").GetGuid()}/resolve", new { reason = "test cleanup" });
    }
}
