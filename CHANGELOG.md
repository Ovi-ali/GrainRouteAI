# Changelog

## 0.1.0 (2026-12-15): MVP

### Added
- ASP.NET Core 10 solution with Domain, Prediction, Optimization, Application, Infrastructure and Api projects.
- JWT authentication, 6 roles, role policies, organization-level data isolation, rate limiting, audit log.
- PostgreSQL + PostGIS model (30 tables) with spatial columns, indexes, UTC timestamps, decimal money.
- Reference network: Illinois River and Upper/Lower Mississippi segments and 7 locks (approximate geometry).
- Demo organization with users for every role, terminals, rail corridors, demo rates and capacity (all labelled simulated).
- Rule-based disruption detection: low/high water, lock closure, lock congestion, terminal congestion, each with a plain-language explanation.
- Shipment-specific delay calculation (remaining part of a disruption + share of queue time).
- Risk model rules-v1 with named score factors and honest Low confidence.
- Recovery engine: options from recorded data only; Google OR-Tools mixed-integer optimizer for the cheapest feasible split; scenario comparison; approve/reject with audit trail.
- In-app notifications; dashboard KPIs, map, analytics and reports.
- Simulated data provider and background ingestion job with retries and last-success tracking.
- React + TypeScript + Vite + Tailwind frontend with 16 screens, Leaflet map, Recharts charts.
- xUnit tests (9 optimizer scenarios, rules, routing, risk, 12-step acceptance workflow, isolation, roles) and Vitest tests.
- Docker Compose, Dockerfiles, GitHub Actions CI, documentation set.

### Changed
- Product owner decision: **.NET only**. The planned Python FastAPI service was replaced by the `GrainRoute.Prediction` and `GrainRoute.Optimization` .NET projects.
- Entity `Lock` renamed to `WaterwayLock` to avoid a clash with `System.Threading.Lock` (table name unchanged: `Locks`).

### Known limitations
- Backend not yet compiled in the build workspace (NuGet unreachable there). EF Core migrations not yet generated.
- Rail disruption monitoring (Phase 8) and real external data adapters are not implemented yet.
