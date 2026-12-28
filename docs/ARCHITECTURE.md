# Architecture

## 1. Overview

GrainRoute AI is a modular monolith: one ASP.NET Core API split into clear layers, one PostgreSQL + PostGIS database,
and one React single-page app. It was planned with a separate Python service, but the product owner chose
**.NET only** (see decision D1).

```mermaid
flowchart TD
    subgraph External["External data sources (adapters, see DATA_SOURCES.md)"]
        USACE["USACE CWMS / Corps Locks"]
        NOAA["NOAA NWPS gauges"]
        USDA["USDA AgTransport"]
        STB["STB rail service data"]
        CUST["Customer shipment data"]
    end
    External --> ING["Data integration layer<br/>IWaterwayDataProvider adapters + background ingestion job<br/>retries, logging, source timestamps, last-success record"]
    ING --> DET["Disruption detection engine<br/>transparent business rules (DisruptionRules)"]
    DET --> DB[("PostgreSQL + PostGIS")]
    DET --> RISK["Risk prediction<br/>GrainRoute.Prediction (rules-v1)"]
    RISK --> REC["Recovery engine<br/>candidate builder + GrainRoute.Optimization (OR-Tools)"]
    REC --> DB
    API["ASP.NET Core REST API<br/>JWT, roles, tenant isolation, audit"] --> DB
    API --> DET
    API --> REC
    WEB["React logistics control tower"] -->|HTTPS /api| API
```

## 2. Backend layers

| Project | Responsibility | Depends on |
|---|---|---|
| `GrainRoute.Domain` | Entities, enums, tenant interfaces | NetTopologySuite (geometry types) |
| `GrainRoute.Prediction` | Risk model contract `IRiskModel` + `RulesRiskModel` (rules-v1) | nothing |
| `GrainRoute.Optimization` | `IRecoveryOptimizer` + OR-Tools MIP model | Google.OrTools |
| `GrainRoute.Application` | Use cases: detection, delay, risk, recovery, shipments, dashboard, notifications, audit | Domain, Prediction, Optimization, EF Core abstractions |
| `GrainRoute.Infrastructure` | EF Core DbContext, configuration, seed data, data providers, background job | Application, Npgsql, NTS |
| `GrainRoute.Api` | Controllers, JWT, policies, rate limiting, ProblemDetails, Swagger, health checks | all |

Prediction and Optimization are separate projects with **no reference to each other**. This keeps "AI prediction"
apart from "mathematical optimization", as the specification asks.

## 3. Main flow (disruption → decision)

```mermaid
sequenceDiagram
    participant Src as Provider / Simulation
    participant Det as DisruptionDetectionService
    participant Risk as RiskAssessmentService
    participant Rec as RecoveryService
    participant User as Logistics manager
    Src->>Det: water level / lock closure / terminal utilization
    Det->>Det: apply rule, write Disruption + explanation
    Det->>Det: find shipments whose route passes the location (RouteImpact)
    Det->>Risk: assess each affected shipment
    Risk->>Risk: rules-v1 score + factors, update status, notify if High/Critical
    Det->>Rec: High/Critical or predicted to miss deadline
    Rec->>Rec: build options from recorded rates and capacity only
    Rec->>Rec: OR-Tools: cheapest feasible split of the quantity
    Rec-->>User: scenarios + recommendation (PendingReview)
    User->>Rec: approve or reject (human decision required)
    Rec->>Rec: update shipment plan, timeline event, audit log
```

## 4. Important decisions

| # | Decision | Why |
|---|---|---|
| D1 | **.NET only, no Python service** (product owner decision, 2026-12-15) | One language and one deployable unit. OR-Tools has an official .NET package. The first risk model is rules, not machine learning. ML.NET can replace `RulesRiskModel` behind `IRiskModel` later. |
| D2 | Modular monolith, not microservices | The MVP has one team and one database. Layers keep a later split possible. |
| D3 | **.NET 10 (LTS)** | `dotnet --list-sdks` showed no SDK. 10.0 is the current long-term-support release, so it was installed. The version is not hardcoded anywhere except the target framework. |
| D4 | Rule-based detection and risk with explanations | The specification forbids unexplained AI labels. Every alert stores `RuleCode` and `Explanation`. Every risk point is a named factor. |
| D5 | Risk confidence is always "Low" for rules-v1 | No accuracy is claimed until predictions are compared with real outcomes (Analytics → actual vs predicted). |
| D6 | Recovery options come only from **recorded** rates and capacity | Availability is never invented. A rail corridor with no capacity offer is shown with the reason "capacity unknown" and is never recommended. Unconfirmed capacity is always flagged. |
| D7 | OR-Tools CBC mixed-integer model | Allows partial quantities across several modes, minimum lots, capacity limits, hard deadlines and delay penalties, with exact and repeatable answers. |
| D8 | Shipment-specific delay (`DelayCalculator`) | A closure that ends soon after a shipment starts only delays it for the remaining part (plus a matching share of queue time). This avoids over-stating risk. |
| D9 | Multi-tenancy with EF Core global query filters | Every tenant-owned table has `OrganizationId`. Filters use the JWT `org` claim. With no user, the filter matches nothing, so the safe default is "see nothing". Background jobs filter explicitly. |
| D10 | Public vs private disruptions | Official data (`OrganizationId = null`) is visible to all. Simulated events belong to the organization that created them, so one company's test never appears for another. |
| D11 | Waterways are shared reference data; terminals, corridors, rates and capacity belong to each organization | Rivers and locks are public infrastructure. Each company has its own terminals, contracts and capacity. |
| D12 | Tailwind CSS with a small own component set (no MUI) | One styling system, smaller bundle, consistent look. The specification allowed "a consistent modern component library". |
| D13 | Human approval only | Approving changes the plan inside GrainRoute and logs the decision. Nothing is booked with carriers automatically. |
| D14 | UTC everywhere | All timestamps are stored and shown in UTC, so every user sees the same time. |
| D15 | Decimal for money and tons | `numeric(18,4)` by default and `(16,2)` for money. Never floating point for stored values. |

## 5. Security

- JWT bearer tokens (HS256, 8-hour expiry). The signing key comes from configuration or a secret, never from code.
- Passwords are hashed with ASP.NET Core Identity's `PasswordHasher` (PBKDF2). Rule: 10+ characters with upper case, lower case and a number.
- Role policies: `ManageOrganization`, `ManageNetwork`, `ManageReferenceData`, `ManageShipments`, `ApproveRecovery`, `Simulate`. The fallback policy requires a signed-in user.
- Rate limiting: 10 login/register attempts per minute per IP, 300 requests per minute per IP overall.
- Input validation with data annotations plus service-level checks. Errors come back as RFC 7807 ProblemDetails, and internal details never leak.
- Audit log: login success and failure, registrations, settings, network changes, disruptions, recovery generation and decisions.
- HTTPS: HSTS outside Development. Turn on redirect with `Https:Redirect=true` behind a TLS proxy or load balancer.

## 6. Deployment target (AWS, later phase)

| Concern | Service |
|---|---|
| API + web containers | Amazon ECS (Fargate) behind an Application Load Balancer |
| Database | Amazon RDS for PostgreSQL with PostGIS, automated backups |
| Secrets | AWS Secrets Manager (JWT key, DB password) |
| Scheduled ingestion | Amazon EventBridge triggering an ingestion task, or the built-in background job |
| Async work | Amazon SQS for recovery runs on large fleets |
| Files/exports | Amazon S3 |
| Logs/metrics | Amazon CloudWatch (structured logs from ASP.NET Core) |

## 7. Folder structure

```
backend/src/GrainRoute.Domain/{Common,Enums,Entities}
backend/src/GrainRoute.Prediction/{Contracts.cs,RiskModel.cs}
backend/src/GrainRoute.Optimization/{Contracts.cs,RecoveryOptimizer.cs}
backend/src/GrainRoute.Application/{Abstractions,Common,Network,Disruptions,Risk,Recovery,Shipments,Notifications,Dashboard}
backend/src/GrainRoute.Infrastructure/{Persistence,DataProviders}
backend/src/GrainRoute.Api/{Controllers,Infrastructure}
backend/tests/GrainRoute.Tests/{Unit,Integration}
frontend/src/{api,auth,components,lib,pages,test}
```
