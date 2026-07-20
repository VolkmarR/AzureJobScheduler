# Azure Job Scheduler

A .NET 10 demonstration of recurring job scheduling with Azure Service Bus, Razor Pages, Minimal APIs, and SQLite.

## Local infrastructure

The official Service Bus emulator requires Docker, its SQL Server dependency, and acceptance of both Microsoft EULAs. Copy the example environment file before starting it:

```powershell
Copy-Item .env.example .env
docker compose up -d
```

The emulator exposes AMQP on `localhost:5672` and its management and health endpoint on `localhost:5300`. Check readiness with:

```powershell
Invoke-RestMethod http://localhost:5300/health
```

Stop and remove the local containers with `docker compose down`. Service Bus emulator data is intentionally non-persistent.

## Build

```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```
