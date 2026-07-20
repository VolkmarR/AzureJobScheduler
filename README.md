# Azure Job Scheduler

A local .NET 10 demonstration of recurring job scheduling with Azure Service Bus, Razor Pages, Minimal APIs, EF Core, and SQLite.

## How it works

The web application stores job definitions and execution history in `src/AzureJobScheduler.Web/App_Data/jobs.db`. Creating or editing a job schedules one JSON trigger message in the `scheduled-jobs` Service Bus queue. The in-process consumer records the execution and schedules the next occurrence.

The database is the durable source of truth. Message schedule versions reject obsolete triggers after edits or deletes, and a unique execution index makes duplicate delivery harmless. A recovery worker reschedules pending jobs every 30 seconds and reconstructs schedules when the non-persistent emulator restarts. Missed intervals are skipped; the next run is one interval after actual execution.

## Prerequisites

- .NET SDK 10.0.302 or a later 10.0 patch
- Docker Desktop with Linux containers
- At least 2 GB of free memory and 5 GB of disk space for the emulator stack

## Start locally

The official Service Bus emulator requires SQL Server and acceptance of both Microsoft container EULAs. For proof-of-concept convenience, the repository intentionally commits a root `.env` containing `ACCEPT_EULA=Y` and a dummy local SQL Server password. Running the Compose stack records that EULA acceptance.

The committed password is only for these disposable local containers. Do not reuse it, or commit real credentials, in a shared or production environment. `.env.example` remains available as a template if different local values are needed.

```powershell
docker compose up -d
Invoke-RestMethod http://localhost:5300/health
dotnet run --project src/AzureJobScheduler.Web
```

Open the HTTPS or HTTP URL printed by `dotnet run`. The root redirects to `/Jobs`; execution history is at `/Executions`.

### OpenTelemetry and Aspire Dashboard

The application exports structured logs and distributed traces to a locally running Aspire Dashboard. Traces include incoming ASP.NET Core requests, EF Core/SQLite commands, and Azure Service Bus send, receive, and processing operations.

- Dashboard UI: `http://localhost:18888`
- OTLP/gRPC receiver used by the application: `http://localhost:4317`

Port `18888` is only the dashboard UI; it is not the telemetry ingestion endpoint. The standalone Aspire Dashboard normally maps host port `4317` to container port `18889` for OTLP/gRPC.

Stop the infrastructure with:

```powershell
docker compose down
```

Service Bus entities and messages do not survive emulator container recreation. SQLite job definitions do survive, and the application recreates their schedules on startup.

## Build and test

```powershell
dotnet tool restore
dotnet restore AzureJobScheduler.sln
dotnet build AzureJobScheduler.sln --no-restore
dotnet test AzureJobScheduler.sln --no-build
```

Create a new migration with the repository-pinned EF tool:

```powershell
dotnet tool run dotnet-ef migrations add MigrationName --project src/AzureJobScheduler.Web --startup-project src/AzureJobScheduler.Web --output-dir Data/Migrations
```

## Minimal API

API timestamps are UTC. The Razor Pages UI converts them to the browser's local timezone.

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` | `/api/jobs` | List active jobs |
| `GET` | `/api/jobs/{id}` | Get an active job |
| `POST` | `/api/jobs` | Create a job |
| `PUT` | `/api/jobs/{id}` | Replace a job's name and interval |
| `DELETE` | `/api/jobs/{id}` | Soft-delete a job |
| `GET` | `/api/job-executions` | List every execution newest first |

Example:

```powershell
$job = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/jobs `
  -ContentType application/json `
  -Body '{"name":"Cleanup","intervalMinutes":1}'

Invoke-RestMethod http://localhost:5000/api/jobs
Invoke-RestMethod http://localhost:5000/api/job-executions
```

Names are trimmed and must be unique among active jobs without regard to case. Names contain 1–100 characters; intervals contain 1–525,600 minutes. Invalid requests use validation problem details, and duplicate names return HTTP 409.

## Configuration

`appsettings.json` contains the local defaults:

- SQLite: `App_Data/jobs.db`, resolved beneath the web project content root
- Service Bus: the emulator connection on `localhost:5672`
- Queue: `scheduled-jobs`
- OpenTelemetry: enabled, service name `AzureJobScheduler.Web`, exporting to `http://localhost:4317`

Set `ServiceBus:Enabled=false` to run the site without a broker. CRUD remains available and jobs appear as pending. With Service Bus enabled, broker operations use short retries so an unavailable emulator does not permanently fail database changes.

Set `OpenTelemetry:Enabled=false` to disable telemetry export, or change `OpenTelemetry:OtlpEndpoint` when the Aspire Dashboard collector is exposed on a different port. `OpenTelemetry:ServiceName` controls the application name shown in the dashboard.

For an Azure namespace, replace `ServiceBus:ConnectionString` and provision the configured queue. The emulator stack is for development and testing only.

## Troubleshooting

- If `/health` is unavailable, run `docker compose ps` and `docker compose logs servicebus-emulator`.
- SQL Server initialization can take a minute on the first image pull; the emulator waits for its health check.
- Port conflicts require updating both the Compose mapping and application connection string.
- The emulator supports AMQP TCP, not AMQP WebSockets.
- Remove `src/AzureJobScheduler.Web/App_Data/jobs.db*` while the app is stopped to reset application data.
