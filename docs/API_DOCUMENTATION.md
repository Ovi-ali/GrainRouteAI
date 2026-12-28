# API documentation

Base URL: `http://localhost:5080` (local) · Interactive docs: `/swagger` · All bodies are JSON (camelCase, enums as
strings). Errors use RFC 7807 ProblemDetails (`title`, `status`, and `errors` for validation). Every endpoint
except login, register and health needs `Authorization: Bearer <token>`.

Role groups: **Org** = SuperAdmin, OrganizationAdmin · **Ops** = Org + LogisticsManager + Dispatcher ·
**Sim** = Org + LogisticsManager · **Any** = any signed-in user.

## Auth and users

| Method | Path | Who | Description |
|---|---|---|---|
| POST | /api/auth/register | public | Create organization + first Organization Admin. Returns token |
| POST | /api/auth/login | public | Email + password → `{ token, expiresAt, user }` (rate limited) |
| POST | /api/auth/logout | Any | Records logout in the audit log (client discards the token) |
| GET | /api/auth/me | Any | Current user |
| GET / POST | /api/users | Org | List / create users |
| PUT | /api/users/{id} | Org | Change role, active flag, name |
| PUT | /api/users/me | Any | Update own name and password |
| GET / PUT | /api/organization/settings | Any / Org | Business rules (costs, speeds, risk thresholds) |
| GET | /api/organization/audit-log?take= | Org | Latest audit entries |

## Dashboard and analytics

| Method | Path | Who | Description |
|---|---|---|---|
| GET | /api/dashboard/kpis | Any | Active, at risk, disruptions, delayed tons, exposure, pending plans, on-time %, charts data |
| GET | /api/dashboard/map | Any | Segments, locks, terminals, facilities, shipments with routes, active disruptions |
| GET | /api/analytics/summary?from&to&customerId&commodityId&mode&destinationTerminalId | Any | Reporting metrics, actual vs predicted |

## Network

| Method | Path | Who | Description |
|---|---|---|---|
| GET | /api/network/waterways | Any | Waterways → segments → locks, current stage, active disruptions |
| PUT | /api/network/segments/{id} | SuperAdmin | Navigation status, restrictions, water thresholds |
| GET / POST | /api/network/terminals | Any / Org | List / create terminals |
| PUT | /api/network/terminals/{id} | Org | Update terminal |
| GET / POST | /api/network/facilities | Any / Org | Grain facilities |
| GET / POST | /api/network/rail-corridors | Any / Org | Rail corridors |
| PUT | /api/network/rail-corridors/{id}/status | Org | Update corridor |
| GET | /api/commodities | Any | Lookup |
| GET / POST | /api/customers | Any / Ops | Customers |
| GET / POST | /api/rates | Any / Org | Transportation rates |
| GET / POST | /api/capacity-offers | Any / Ops | Recorded alternative capacity |
| DELETE | /api/capacity-offers/{id} | Ops | Remove capacity offer |
| GET | /api/equipment | Any | Vessels, barges, railcars, trucks |

## Shipments

| Method | Path | Who | Description |
|---|---|---|---|
| GET | /api/shipments?search&status&mode&commodityId&customerId&riskLevel&atRiskOnly&sort&dir&page&pageSize | Any | Paged list. `sort`: deadline, reference, quantity, departure, risk, status |
| GET | /api/shipments/{id} | Any | Details, route geometry, latest risk, disruptions, recommendations, timeline |
| POST | /api/shipments | Ops | Create. Barge shipments get an automatic route and are checked against active disruptions |
| PUT | /api/shipments/{id}/status | Ops | Manual status change (Delivered needs `actualArrivalAt`) |
| POST | /api/shipments/{id}/risk-assessment | Ops | Run risk model now |
| GET | /api/shipments/{id}/risk-assessments | Any | Risk history |
| POST | /api/shipments/{id}/recovery | Ops | Run recovery optimizer now |

Create shipment body:

```json
{
  "customerId": "…", "commodityId": 1, "quantityTons": 10000,
  "originTerminalId": "…", "destinationTerminalId": "…", "mode": "Barge",
  "plannedDepartureAt": "2026-12-18T08:00:00Z", "expectedArrivalAt": "2026-12-31T08:00:00Z",
  "deliveryDeadline": "2027-01-01T17:00:00Z", "commitment": "Flexible",
  "transportationCost": 195000, "equipmentReference": "Tow PGL-15", "status": "Scheduled"
}
```

## Disruptions and simulation

| Method | Path | Who | Description |
|---|---|---|---|
| GET | /api/disruptions?status&type&severity | Any | List with affected shipment count and tons |
| GET | /api/disruptions/{id} | Any | Explanation, rule code, source information, affected shipments |
| POST | /api/disruptions/{id}/resolve | Sim | Resolve a simulated/private disruption and re-assess shipments |
| POST | /api/simulation/water-level | Sim | `{ segmentId, stageFt }` |
| POST | /api/simulation/lock-closure | Sim | `{ lockId, closureHours, reason }` |
| POST | /api/simulation/lock-congestion | Sim | `{ lockId, queueDelayHours, vesselsInQueue }` |
| POST | /api/simulation/terminal-capacity | Sim | `{ terminalId, utilizationPct, availableLoadingTonsPerDay, queueLength }` |
| GET | /api/data-sources | Any | Provider health and last successful update |

Simulation responses: `{ disruptionId, severity, explanation, affectedShipments, recoveryPlansGenerated, message, isSimulated: true }`.

## Recovery

| Method | Path | Who | Description |
|---|---|---|---|
| GET | /api/recovery?status | Any | Recommendations (superseded hidden unless asked) |
| GET | /api/recovery/{id} | Any | Scenarios with full cost breakdown, allocations, explanation, inputs used |
| POST | /api/recovery/{id}/approve | Ops | `{ scenarioId?, comment? }`. Default is the recommended scenario. Only feasible scenarios |
| POST | /api/recovery/{id}/reject | Ops | `{ comment? }` |

A recommendation can be decided once. A second decision returns `409 Conflict`.

## Notifications and health

| Method | Path | Who | Description |
|---|---|---|---|
| GET | /api/notifications?unreadOnly | Any | `{ unread, items }` for the current user |
| POST | /api/notifications/{id}/read | Any | Mark one read |
| POST | /api/notifications/read-all | Any | Mark all read |
| GET | /health | public | Database health check |
| GET | /health/live | public | Process is running |
