# GrainRoute AI

AI-powered grain transportation disruption management for U.S. agricultural logistics companies.

GrainRoute AI watches inland waterway conditions (Mississippi River system first), finds the grain shipments a
disruption will hit, scores their risk, and calculates the cheapest feasible way to recover. A person always makes
the final decision.

**Detect disruption → find affected shipments → predict impact → calculate alternatives → recommend → measure results.**

---

## Project status (MVP, version 0.1.0)

| Part | Status |
|---|---|
| React frontend (16 screens) | Built. Type check, production build and 8 unit tests pass. |
| Python reference optimizer (removed later) | 16 tests passed before the switch to .NET only. |
| .NET business logic (rules, routing, risk, recovery candidates) | Compiled and checked with a harness. All checks pass. |
| Full ASP.NET Core backend + EF Core + xUnit tests | Code complete. **Not yet compiled**, because the build workspace could not reach NuGet (the .NET package site). The first build happens on your machine or in CI. |
| EF Core migrations | Not generated yet (needs NuGet). On first start the app creates the database tables directly. See [DEVELOPMENT_GUIDE](docs/DEVELOPMENT_GUIDE.md#database-migrations). |

If the first `dotnet build` shows errors, they will most likely be small API-version details in third-party packages
(Swashbuckle, EF Core). See [TESTING_GUIDE](docs/TESTING_GUIDE.md#first-build-checklist).

---

## Quick start (Docker, easiest)

You need Docker Desktop.

```bash
cp .env.example .env          # optional: change the passwords
docker compose up --build
```

| What | Where |
|---|---|
| Web app | http://localhost:8080 |
| API docs (Swagger) | http://localhost:5080/swagger |
| Health check | http://localhost:5080/health |

Demo login (development only, password for all users: `Demo#2026!`):

| Email | Role |
|---|---|
| manager@demo.grainroute.local | Logistics Manager |
| dispatcher@demo.grainroute.local | Dispatcher |
| admin@demo.grainroute.local | Organization Admin |
| analyst@demo.grainroute.local | Analyst |
| viewer@demo.grainroute.local | Read-only |
| superadmin@demo.grainroute.local | Super Admin |

## Quick start (without Docker)

Needs: .NET SDK 10 (LTS), Node.js 22+, PostgreSQL 16 with PostGIS.

```bash
# 1. Database (or: docker compose up db)
./scripts/setup-local-db.sh

# 2. API  -> http://localhost:5080  (Development settings: demo data + simulated data provider)
cd backend
dotnet run --project src/GrainRoute.Api --launch-profile http

# 3. Web  -> http://localhost:5173  (the dev server forwards /api to the API)
cd frontend
npm install
npm run dev
```

---

## Try the MVP workflow (about 5 minutes)

This follows the 12-step acceptance workflow from the specification.

1. Sign in as **manager@demo.grainroute.local**.
2. **Shipments → New shipment.** Add a customer, then create 10,000 t of corn from *Peoria River Terminal* to
   *Gulf Export Terminal A*, by barge. Keep the default dates and enter a cost of 195000.
3. Open the shipment. Its route (ILL-1 → … → LMR-3) shows on the map.
4. **Disruptions → Simulate a disruption:** *Lock closure* at **LaGrange Lock and Dam**, **240** hours.
5. The engine marks the closure *Critical*, links every shipment that passes the lock, and scores their risk.
6. Open the shipment. It is **Recovery Required** with a **Critical** risk score, and each point is explained.
7. Click **Review recovery plan.** The optimizer compares keeping the barge, delaying departure, rail
   (confirmed and unconfirmed capacity), and truck-to-Meredosia-then-barge. With the demo data it recommends a
   **mix**: about 7,000 t by rail, 2,500 t by truck + barge, and 500 t staying on the barge. That costs about $40,000
   less than waiting.
8. Pick a scenario, add a comment, and **Approve** it, or **Reject** the recommendation.
9. The decision is recorded: who decided, when, a shipment timeline event, and an audit log entry.
10. The **Dashboard** shows the new status, the active disruption and the financial exposure.

Also try a **120-hour** closure (keeping the barge is cheapest), or St. Louis gauge **-6.5 ft** on segment *MMR*
(critical low water). The hard-deadline shipment GR-DEMO-0002 then shows how the system says "no feasible option" instead of guessing.

All demo data is labelled **SIMULATED** in the interface. Demo rates are not market rates.

---

## Running the tests

```bash
cd backend && dotnet test        # unit + integration (needs PostgreSQL; see TESTING_GUIDE)
cd frontend && npm test          # component and validation tests
```

## Repository layout

```
grainroute/
├── backend/                     ASP.NET Core 10 solution
│   ├── src/GrainRoute.Domain          entities, enums (no dependencies except NetTopologySuite)
│   ├── src/GrainRoute.Prediction      risk model "rules-v1" (prediction, separate from optimization)
│   ├── src/GrainRoute.Optimization    recovery optimizer (Google OR-Tools)
│   ├── src/GrainRoute.Application     business services: detection, risk, recovery, shipments
│   ├── src/GrainRoute.Infrastructure  EF Core + PostGIS, seed data, data-provider adapters, background jobs
│   ├── src/GrainRoute.Api             REST controllers, JWT auth, Swagger
│   └── tests/GrainRoute.Tests         xUnit unit + integration tests
├── frontend/                    React + TypeScript + Vite + Tailwind
├── docs/                        architecture, database, API, data sources, guides, risks
├── docker-compose.yml
└── .github/workflows/ci.yml
```

## Documentation

- [ARCHITECTURE.md](docs/ARCHITECTURE.md): solution design and important decisions
- [DATABASE.md](docs/DATABASE.md): ER diagram and tables
- [API_DOCUMENTATION.md](docs/API_DOCUMENTATION.md): REST endpoints
- [DATA_SOURCES.md](docs/DATA_SOURCES.md): official external data sources and how to connect them
- [DEVELOPMENT_GUIDE.md](docs/DEVELOPMENT_GUIDE.md): setup, configuration, migrations, coding rules
- [TESTING_GUIDE.md](docs/TESTING_GUIDE.md): tests and the optimization test scenarios
- [RISKS_AND_ROADMAP.md](docs/RISKS_AND_ROADMAP.md): technical risks, assumptions, open questions, next phases
- [CHANGELOG.md](CHANGELOG.md)

## Word list (plain English)

| Word | Meaning |
|---|---|
| Disruption | Something that stops or slows transport, e.g. a closed lock or very low river water |
| Lock | A "water elevator" on a river that lifts or lowers boats past a dam |
| Gauge / stage | A river measuring point / the water height it reads, in feet |
| Transshipment | Moving cargo from one transport type to another (truck → barge) |
| Feasible | Possible within all limits (capacity, deadline, route) |
| Optimizer | Math engine that finds the cheapest plan that keeps every rule |
| Multi-tenancy | Many companies use one system, but each sees only its own data |
| Simulated data | Made-up test data, always labelled, never shown as real |
| Migration | A versioned script that creates or changes database tables |
