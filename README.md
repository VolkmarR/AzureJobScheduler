# Azure Job Scheduler

A .NET 10 proof of concept for recurring job scheduling with selectable Azure Service Bus or TickerQ Core, Razor Pages, Minimal APIs, EF Core, and PostgreSQL 18.

This sample is not production-hardened. Before production use, review [Production security considerations](docs/production-security-considerations.md). The completed code-quality review is recorded in [PoC code-quality improvements](docs/code-review-improvements.md).

## How it works

PostgreSQL stores job definitions and execution history. Creating or editing a job schedules one trigger through the selected provider. The provider invokes a shared handler, which records execution and schedules the next occurrence.

The database is authoritative. Schedule versions reject obsolete triggers after edits, deletes, or provider changes. A unique execution index rejects duplicate delivery. A recovery worker reschedules pending jobs every 30 seconds and at startup. Missed intervals are skipped; the next run is one interval after actual execution. Every page header shows the active scheduler.

## Prerequisites

- .NET SDK 10.0.302 or later 10.0 patch
- Docker Desktop with Linux containers
- Port `55432` free for PostgreSQL
- For local Azure Service Bus: ports `5672` and `5300`, 2 GB free memory, 5 GB disk

## Start locally

PostgreSQL 18 uses host port `55432`, avoiding the standard local port `5432`.

### TickerQ Core

```powershell
docker compose up -d postgres
$env:Scheduling__Provider = "TickerQ"
dotnet run --project src/AzureJobScheduler.Web
```

TickerQ Core keeps schedules in memory. PostgreSQL remains authoritative; startup recovery reconstructs schedules after restarts.

### Azure Service Bus

The official emulator requires SQL Server and acceptance of Microsoft container EULAs. The committed `.env` contains `ACCEPT_EULA=Y` and disposable local passwords. Never reuse them outside local development.

```powershell
docker compose up -d
Invoke-RestMethod http://localhost:5300/health
dotnet run --project src/AzureJobScheduler.Web
```

Open the URL printed by `dotnet run`. Root redirects to `/Jobs`; history is at `/Executions`.

Stop containers:

```powershell
docker compose down
```

PostgreSQL data survives in the `postgres-data` volume. `docker compose down -v` also deletes it.

Old `App_Data/jobs.db` files are left untouched but are not imported automatically. Export/import them separately if their data matters.

## Build and test

```powershell
dotnet tool restore
dotnet restore AzureJobScheduler.sln --locked-mode
dotnet build AzureJobScheduler.sln --no-restore
dotnet test AzureJobScheduler.sln --no-build
```

The test suite requires Docker and starts an isolated PostgreSQL 18 container. Package lock files, strict analyzers, and pinned container inputs keep local and external build automation reproducible; no repository-specific CI workflow is included.

Create a migration with the pinned EF tool:

```powershell
dotnet tool run dotnet-ef migrations add MigrationName --project src/AzureJobScheduler.Web --startup-project src/AzureJobScheduler.Web --output-dir Data/Migrations
```

The application applies migrations at startup. Use a migration bundle or deployment job before app rollout in production.

## Minimal API

API timestamps are UTC. Razor Pages converts them to the browser timezone.

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/api/jobs` | List active jobs |
| `GET` | `/api/jobs/{id}` | Get one active job |
| `POST` | `/api/jobs` | Create a job |
| `PUT` | `/api/jobs/{id}` | Replace name and interval |
| `DELETE` | `/api/jobs/{id}` | Soft-delete a job |
| `GET` | `/api/job-executions?page=1&pageSize=50` | List a page of executions, newest first |

```powershell
$job = Invoke-RestMethod -Method Post -Uri http://localhost:5002/api/jobs `
  -ContentType application/json `
  -Body '{"name":"Cleanup","intervalMinutes":1}'

Invoke-RestMethod http://localhost:5002/api/jobs
Invoke-RestMethod 'http://localhost:5002/api/job-executions?page=1&pageSize=50'
```

Execution responses contain `items`, paging metadata, and previous/next flags. Page size defaults to 50 and accepts 1–200. Names are trimmed and unique among active jobs, ignoring case. Name length: 1–100. Interval: 1–525,600 minutes. Invalid requests return validation problem details; duplicate names return HTTP 409.

## Configuration

Local defaults in `appsettings.json`:

- PostgreSQL: `localhost:55432`, database `azure_job_scheduler`
- Scheduler: `AzureServiceBus` or `TickerQ`
- Service Bus: emulator at `localhost:5672`, queue `scheduled-jobs`
- OpenTelemetry: OTLP at `http://localhost:4317`

Environment variable examples:

```powershell
$env:ConnectionStrings__SchedulerDatabase = "Host=localhost;Port=55432;Database=azure_job_scheduler;Username=scheduler;Password=..."
$env:Scheduling__Provider = "TickerQ"
$env:OpenTelemetry__Enabled = "false"
```

Only the selected scheduling provider is registered. Switching provider requires restart. Old triggers are harmless because schedule versions reject stale delivery.

## Azure deployment

- [Container Apps + Azure Service Bus](docs/deploy-azure-container-apps-service-bus.md)
- [Container Apps + TickerQ Core](docs/deploy-azure-container-apps-tickerq.md)

Both guides use Azure Database for PostgreSQL Flexible Server 18. The TickerQ deployment needs one always-running replica. Service Bus can scale to zero.

## OpenTelemetry

The app exports logs and traces when enabled. Local defaults expect an Aspire Dashboard OTLP/gRPC receiver at `http://localhost:4317`; dashboard UI commonly uses `http://localhost:18888`. Disable export with `OpenTelemetry:Enabled=false` when no collector exists.

## Troubleshooting

- PostgreSQL: `docker compose ps postgres`; then `docker compose logs postgres`.
- Port conflict: change `POSTGRES_PORT` in `.env` and the port in `ConnectionStrings:SchedulerDatabase` together.
- Service Bus: `docker compose ps servicebus-emulator`; then `docker compose logs servicebus-emulator`.
- Emulator startup can take a minute. It supports AMQP TCP, not AMQP WebSockets.
- Invalid scheduler: use exactly `AzureServiceBus` or `TickerQ`.
- TickerQ needs PostgreSQL, but not the Service Bus or SQL Server containers.
- Reset local application data: stop the app, then run `docker compose down -v`. This permanently deletes the local PostgreSQL volume.
