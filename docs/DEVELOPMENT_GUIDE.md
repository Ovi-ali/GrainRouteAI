# Development guide

## Tools

| Tool | Version | Check |
|---|---|---|
| .NET SDK | 10.x (LTS) | `dotnet --list-sdks` |
| Node.js / npm | 22+ / 10+ | `node -v` |
| PostgreSQL + PostGIS | 16 + 3.x | `psql --version` |
| Docker (optional) | any recent | `docker --version` |

## Configuration

`backend/src/GrainRoute.Api/appsettings.json` has safe defaults. `appsettings.Development.json` turns on demo data
and the simulated provider. Override any value with environment variables (`Section__Key`):

| Key | Purpose |
|---|---|
| `ConnectionStrings__Default` | PostgreSQL connection |
| `Jwt__SigningKey` | **Required**, 32+ characters. Use `dotnet user-secrets` or a secret manager, never commit it |
| `Seed__DemoData` | Seed the demo organization (Development only) |
| `Simulation__EnableSimulatedProvider` | Baseline simulated gauge readings every `Simulation__PollMinutes` |
| `Database__MigrateOnStartup` | Apply migrations at start-up (default true) |
| `Cors__AllowedOrigins__0` | Web origin when not using the Vite proxy |
| `DisruptionRules__*` | All detection thresholds and delay rules |

Per-organization business rules (penalties, storage, speeds, risk thresholds) are edited in **Settings** in the app.

## Database migrations

The repository has no migration yet, because the build workspace could not download NuGet packages. Until one
exists, the API creates the schema directly (`DatabaseInitializer`, with a warning in the log). Create the first
migration once on a machine with NuGet access:

```bash
cd backend
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate -p src/GrainRoute.Infrastructure -s src/GrainRoute.Api -o Persistence/Migrations
dotnet ef database update            -p src/GrainRoute.Infrastructure -s src/GrainRoute.Api
```

If you already started the app without migrations, drop the local database once (`dropdb grainroute`) so the
migration history starts clean. From then on, every model change needs `dotnet ef migrations add <Name>`.

## Coding rules

- Business rules are pure, testable functions (`DisruptionRules`, `RouteImpact`, `DelayCalculator`,
  `RecoveryCandidateBuilder`, `RulesRiskModel`, `RecoveryOptimizer`). Services handle database work around them.
- Thresholds and costs live in configuration or `OrganizationSettings`, never as magic numbers in services.
- Never invent availability or rates. Use recorded `CapacityOffers` and `TransportationRates`, and flag anything unconfirmed.
- Every disruption keeps `Source`, `SourceTimestamp`, `IsSimulated`, `RuleCode` and `Explanation`.
- Tenant-owned entities implement `ITenantOwned` and get a query filter in `AppDbContext`. Background code must use
  `IgnoreQueryFilters()` and filter by organization by hand.
- Errors: throw `NotFoundException`, `BusinessRuleException` or `RequestValidationException`. The API maps them to ProblemDetails.
- Frontend: TanStack Query for server data, `api()` from `src/api/client.ts`, components from `components/ui.tsx`.
  Every page handles loading, error and empty states. Show `<SimulatedTag />` for simulated records.

## Adding a recovery option type

1. Add a value to `RecoveryOptionKind`.
2. Build the option in `RecoveryCandidateBuilder` from recorded data. Set `CapacityTons = null` when capacity is unknown.
3. The optimizer handles it automatically (cost per ton, capacity, minimum lot, delivery time).
4. Add a unit test in `RecoveryOptimizerTests` or a candidate-builder test.

## Useful commands

```bash
cd backend && dotnet build && dotnet test
cd backend && dotnet run --project src/GrainRoute.Api --launch-profile http
cd frontend && npm run dev | npm test | npm run typecheck | npm run build
docker compose up --build
```
