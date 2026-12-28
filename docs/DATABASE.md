# Database design

PostgreSQL 16 with the PostGIS extension. EF Core 10 code-first. All timestamps are UTC (`timestamptz`). Every
entity has `Id` (uuid), `CreatedAt` and `UpdatedAt`, set automatically in `AppDbContext.SaveChangesAsync`. Enums are
stored as readable text. Money uses `numeric(16,2)`, other decimals use `numeric(18,4)`. Spatial columns use SRID
4326 (WGS84) with GiST indexes.

## ER diagram

```mermaid
erDiagram
    Organizations ||--|| OrganizationSettings : "has rules"
    Organizations ||--o{ Users : employs
    Organizations ||--o{ Customers : serves
    Organizations ||--o{ Terminals : uses
    Organizations ||--o{ Shipments : owns
    Waterways ||--o{ WaterwaySegments : "split into"
    WaterwaySegments ||--o{ Locks : contains
    WaterwaySegments ||--o{ WaterLevelObservations : "measured by"
    WaterwaySegments o|--o{ Terminals : "located on"
    Terminals ||--o{ RailCorridors : "origin / destination"
    Terminals ||--o{ TerminalCapacitySnapshots : reports
    Customers ||--o{ Shipments : orders
    Commodities ||--o{ Shipments : carries
    Terminals ||--o{ Shipments : "origin / destination"
    Shipments ||--o{ ShipmentRouteSegments : "travels"
    WaterwaySegments ||--o{ ShipmentRouteSegments : "part of route"
    Shipments ||--o{ ShipmentEvents : timeline
    Disruptions ||--o{ DisruptionAffectedShipments : affects
    Shipments ||--o{ DisruptionAffectedShipments : "affected by"
    WaterwaySegments o|--o{ Disruptions : location
    Locks o|--o{ Disruptions : location
    Terminals o|--o{ Disruptions : location
    Shipments ||--o{ ShipmentRiskAssessments : scored
    Shipments ||--o{ RecoveryRecommendations : "recovery runs"
    RecoveryRecommendations ||--o{ RecoveryScenarios : compares
    RailCorridors o|--o{ CapacityOffers : "rail capacity"
    Terminals o|--o{ CapacityOffers : "truck capacity to"
    Organizations ||--o{ TransportationRates : negotiates
    Users ||--o{ Notifications : receives
    Organizations ||--o{ AuditLogs : records
```

## Tables

| Table | Tenant scope | Purpose / key columns |
|---|---|---|
| Organizations | self | Company. `IsDemo` marks the seeded demonstration company |
| OrganizationSettings | org | Configurable business rules: delay penalty, storage, transshipment, handling, speeds, risk thresholds, `AllowUnconfirmedCapacity` |
| Users | org | Email (unique), PBKDF2 `PasswordHash`, `Role`, `IsActive`, `LastLoginAt` |
| Customers | org | Buyer / consignee |
| Commodities | global lookup | CORN, SOYBEANS, WHEAT, SORGHUM (seeded with fixed ids 1-4) |
| Shipments | org | Reference, customer, commodity, `QuantityTons numeric(14,3)`, origin/destination terminal, mode, planned departure, expected/actual arrival, deadline, `Commitment` (Hard/Flexible), `TransportationCost`, status, equipment reference, current risk |
| ShipmentRouteSegments | via shipment | Ordered barge route `(ShipmentId, Sequence)` → WaterwaySegment |
| ShipmentEvents | org | Timeline: created, status change, disruption detected, recovery generated/approved/rejected |
| EquipmentUnits | org | Vessels, barges, railcars, trucks in one typed table (`Type`) |
| Waterways | public | Illinois River, Upper and Lower Mississippi |
| WaterwaySegments | public | Graph edge `UpstreamNode`-`DownstreamNode`, river miles, length, navigation status, reference gauge, current stage, low/critical/flood thresholds, `geometry(LineString,4326)` |
| Locks | public | Segment, river mile, status, `geometry(Point,4326)` (C# class `WaterwayLock`) |
| Terminals | org | Type, modes supported, segment + river mile, loading/unloading capacity, storage and available storage, operating status, `geometry(Point,4326)` |
| GrainFacilities | org | Elevators: commodities handled (`text[]`), storage and available capacity, location |
| RailCorridors | org | Operator, origin/destination terminals, distance, service status, restrictions |
| Disruptions | public or org | Type, severity, status, location (segment/lock/terminal), start, expected end, estimated delay, capacity reduction, **Source, IsSimulated, SourceTimestamp, SourceReference**, `RuleCode`, `Explanation` |
| DisruptionAffectedShipments | org | Link with shipment-specific delay and reason. Unique (disruption, shipment) |
| WaterLevelObservations | public or org | Gauge readings with source timestamp and simulated flag |
| WeatherObservations | public or org | Weather risk readings (adapter planned) |
| TerminalCapacitySnapshots | org | Utilization %, available loading t/day, queue length, source |
| DataSourceUpdates | global | Per provider: status, last attempt, **last successful update**, records, message |
| ShipmentRiskAssessments | org | Score, level, predicted arrival, delay, affected segment, confidence + note, `FactorsJson jsonb`, model version |
| RecoveryRecommendations | org | Status (PendingReview, Approved, Rejected, NoFeasibleOption, Superseded), solver status, explanation, `InputsJson jsonb` (all assumptions, so the result can be reproduced), decision user/time/comment |
| RecoveryScenarios | org | Per option and the optimized mix: cost breakdown, total, extra vs original, delivery, delay, deadline met, capacity confirmed, `AllocationsJson jsonb`, rank |
| TransportationRates | org | Per mode: rate per ton-mile, fixed cost per ton, validity, source, simulated flag |
| CapacityOffers | org | Recorded alternative capacity: rail (corridor) or truck (from/to terminal), tons, time window, confirmed flag, min lot, commodities |
| Notifications | org | Per user in-app alerts |
| AuditLogs | org/global | Action, entity, details `jsonb`, IP, user |

The specification listed **Roles** and **TransportationModes** as tables. They are fixed sets that the code depends on
(authorization policies, routing logic), so they are enums stored as text. **Vessels / Barges / Railcars / Trucks**
share one `EquipmentUnits` table with a `Type` column.

## Indexes (main ones)

- `Shipments (OrganizationId, Status)`, `(OrganizationId, DeliveryDeadline)`, unique `(OrganizationId, ReferenceNumber)`
- `Disruptions (Status, Type)`, `(OrganizationId)`; `DisruptionAffectedShipments` unique `(DisruptionId, ShipmentId)`
- `ShipmentRiskAssessments (ShipmentId, AssessedAt)`; `RecoveryRecommendations (OrganizationId, Status)`
- `WaterLevelObservations (WaterwaySegmentId, ObservedAt)`; `Notifications (UserId, IsRead, CreatedAt)`
- GiST on every geometry column; unique `Users.Email`, `Terminals (OrganizationId, Code)`

## Organization isolation

`AppDbContext` adds a global query filter on every tenant-owned table:
`OrganizationId == CurrentOrganizationId` (taken from the JWT). Public-or-private tables use
`OrganizationId == null || OrganizationId == CurrentOrganizationId`. Background jobs use `IgnoreQueryFilters()` and
always filter by organization in code. The integration test `OrganizationsCannotSeeEachOthersData` checks this.

## Reference network data

Seeded segments (approximate river miles and geometry, for demonstration):
ILL-1 Peoria-LaGrange · ILL-2 LaGrange-Grafton · UMR-1 Quincy-Grafton · UMR-2 Grafton-St. Louis · MMR St. Louis-Cairo ·
LMR-1 Cairo-Memphis · LMR-2 Memphis-Baton Rouge · LMR-3 Baton Rouge-New Orleans. Locks: Peoria, LaGrange, L&D 22, 24,
25, Melvin Price, Chain of Rocks 27. Water thresholds are illustrative and must be checked against USACE/NWS guidance
before real use.
