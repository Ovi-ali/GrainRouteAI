# Testing guide

## What exists

| Suite | Location | What it covers |
|---|---|---|
| Optimizer scenarios | `backend/tests/GrainRoute.Tests/Unit/RecoveryOptimizerTests.cs` | The 9 scenarios from the specification + unconfirmed capacity + repeatable output + day rounding |
| Rules, routing, risk | `Unit/RulesAndRiskTests.cs` | Low/high water severity, lock closure severity and queue delay, terminal congestion, shortest route, lock-position logic, risk score fully explained, delay overlap rule |
| API integration | `Integration/MvpWorkflowTests.cs` | **The 12-step MVP acceptance workflow**, organization isolation, role enforcement, validation, low-water simulation |
| Frontend | `frontend/src/test/app.test.tsx` | Formatting, badges, simulated tag, error state, shipment form validation, login validation and API error display |

### The 9 optimization scenarios

| # | Scenario | Test | Checks |
|---|---|---|---|
| 1 | Normal barge transportation | `S1_NormalBarge_KeepsOriginalPlan` | Original barge kept, deadline met |
| 2 | Low-water restriction | `S2_LowWater_...` | Higher barge cost from lighter loading, still chosen when on time |
| 3 | Lock closure | `S3_LockClosure_...` | Delay penalty moves 6,000 t to rail, 4,000 t stays on barge |
| 4 | Terminal congestion | `S4_TerminalCongestion_...` | Alternate terminal chosen |
| 5 | Alternative rail availability | `S5_AlternativeRail_...` | Hard deadline excludes late barge, rail chosen |
| 6 | Partial truck diversion | `S6_PartialTruckDiversion_...` | 1,500 t truck (capacity), minimum lot kept |
| 7 | Insufficient alternative capacity | `S7_Insufficient...` | INFEASIBLE, with reason "can carry only 4,000 t" |
| 8 | Missed delivery deadline | `S8_MissedDeadline_...` | Penalty = 3 days × $2 × 10,000 t |
| 9 | No feasible recovery option | `S9_NoFeasibleOption` | NO_OPTIONS. Unknown capacity, closed route, wrong commodity and late-on-hard-deadline all rejected with reasons |

Every optimal plan is checked by `AssertValidPlan`: total tons = shipment tons, no option above capacity, no
ineligible option used, minimum lots kept, and no late tons on a hard deadline.

## Running

```bash
# Backend: unit tests need nothing; integration tests need PostgreSQL + PostGIS.
docker compose up -d db                       # or a local PostgreSQL with PostGIS
cd backend
dotnet test                                    # all
dotnet test --filter "FullyQualifiedName~Unit" # unit only
# custom test database:
GRAINROUTE_TEST_DB="Host=localhost;Database=grainroute_test;Username=grainroute;Password=grainroute_dev" dotnet test

# Frontend
cd frontend && npm test
```

The integration suite drops and recreates the `grainroute_test` database at the start of each run, then seeds the
demo organization. The user needs permission to create databases and the PostGIS extension.

## Verification done in the build workspace

The build workspace had no access to NuGet, so the full .NET solution could not be restored there. These checks were run:

1. **Syntax/type pass** with the SDK's C# compiler over all 47 backend files: no syntax errors. Only "type not found"
   errors for package types (EF Core, Npgsql, OR-Tools, JWT, xUnit). This pass found and fixed a real clash between
   the `Lock` entity and .NET's `System.Threading.Lock` (entity renamed `WaterwayLock`).
2. **Business-logic harness** compiled and run in real .NET 10 on Domain + Prediction + Optimization contracts +
   routing, impact, delay, rules and candidate builder: 11/11 checks passed (routes, severities, lock position
   logic, risk score, candidate options, alternate-terminal route avoiding the closed lock).
3. **Optimizer math**: the same model, run with OR-Tools on the options the C# builder produced, gave the expected
   plans (120 h closure → keep barge; 240 h closure → rail + truck/barge + barge mix). The reference test suite passed 16/16.
4. **Frontend**: `tsc -b` clean, `vite build` OK, 8/8 Vitest tests pass.

## First build checklist

Run `cd backend && dotnet build`. If errors appear, check these first. They are package-version details the offline
check could not see:

- **Swashbuckle 10 / Microsoft.OpenApi 2** security setup in `Program.cs` (`OpenApiSecuritySchemeReference`,
  `AddSecurityRequirement(doc => …)`). If the installed version differs, adjust to its README, or remove the
  security block (Swagger still works; use the Authorize button manually).
- **EF Core 10** `ExecuteUpdateAsync(s => s.SetProperty(...))` in `NotificationsController`.
- Nullable warnings: fix, or leave them while you work (CI does not use `-warnaserror` yet; turn it on after the first clean build).

Then `dotnet test`. The integration tests prove the full workflow end to end.
