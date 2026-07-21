# Azure Container Apps + TickerQ Core

Lightest deployment: one always-running Container App plus PostgreSQL Flexible Server 18. No Service Bus.

## 1. Prepare

Need Azure CLI, Docker, subscription rights. Names marked `unique` must be globally unique.

```powershell
az login
az extension add --name containerapp --upgrade
az provider register --namespace Microsoft.App
az provider register --namespace Microsoft.OperationalInsights

$RG = "rg-job-scheduler"
$LOCATION = "germanywestcentral"
$APP = "job-scheduler-tickerq"
$ENVIRONMENT = "job-scheduler-env"
$ACR = "jobscheduler<unique>"
$PG_SERVER = "job-scheduler-pg-<unique>"
$PG_USER = "scheduleradmin"
$PG_PASSWORD = "<strong-password>"
$IMAGE = "$ACR.azurecr.io/azure-job-scheduler:1"
```

## 2. Create PostgreSQL 18

```powershell
az group create --name $RG --location $LOCATION

az postgres flexible-server create `
  --resource-group $RG --name $PG_SERVER --location $LOCATION `
  --version 18 --tier Burstable --sku-name Standard_B1ms --storage-size 32 `
  --admin-user $PG_USER --admin-password $PG_PASSWORD `
  --database-name azure_job_scheduler --public-access 0.0.0.0

$PG_CONNECTION = "Host=$PG_SERVER.postgres.database.azure.com;Port=5432;Database=azure_job_scheduler;Username=$PG_USER;Password=$PG_PASSWORD;SSL Mode=Require"
```

`--public-access 0.0.0.0` allows connections from Azure services. Easy, but broad. Use private networking for production. Prefer `SSL Mode=VerifyFull` with trusted CA setup for production.

## 3. Build and deploy

Run from repository root.

```powershell
az acr create --resource-group $RG --name $ACR --sku Basic
az acr build --registry $ACR --image azure-job-scheduler:1 .
az containerapp env create --resource-group $RG --name $ENVIRONMENT --location $LOCATION

az containerapp create `
  --resource-group $RG --name $APP --environment $ENVIRONMENT `
  --image $IMAGE --registry-server "$ACR.azurecr.io" --registry-identity system `
  --system-assigned --ingress external --target-port 8080 `
  --cpu 0.5 --memory 1.0Gi --min-replicas 1 --max-replicas 1 `
  --secrets "postgres-connection=$PG_CONNECTION" `
  --env-vars `
    "ConnectionStrings__SchedulerDatabase=secretref:postgres-connection" `
    "Scheduling__Provider=TickerQ" `
    "OpenTelemetry__Enabled=false" `
    "ASPNETCORE_FORWARDEDHEADERS_ENABLED=true"

az containerapp revision set-mode --resource-group $RG --name $APP --mode Single
```

TickerQ Core stores timers inside the process. Therefore `min-replicas=1`, `max-replicas=1`, and single revision are required. PostgreSQL remains authoritative. Startup recovery rebuilds timers and immediately handles overdue jobs after restarts. Scale-to-zero would stop all timers.

## 4. Verify

```powershell
$FQDN = az containerapp show --resource-group $RG --name $APP --query properties.configuration.ingress.fqdn --output tsv
Start-Process "https://$FQDN"
az containerapp logs show --resource-group $RG --name $APP --follow
```

Header must say `Scheduler: TickerQ Core`. Create a one-minute job; confirm an execution appears. Restart the revision and confirm the schedule is rebuilt.

## Update

```powershell
az acr build --registry $ACR --image azure-job-scheduler:2 .
az containerapp update --resource-group $RG --name $APP --image "$ACR.azurecr.io/azure-job-scheduler:2"
```

An update briefly replaces the process. Recovery restores timers. For production, apply EF migrations in deployment automation before updating the app. Startup migration is acceptable for this single-replica demo.

## Remove

Deletes everything in this guide:

```powershell
az group delete --name $RG --yes --no-wait
```

## References

- [Container Apps scaling](https://learn.microsoft.com/en-us/azure/container-apps/scale-app)
- [Container Apps secrets](https://learn.microsoft.com/en-us/azure/container-apps/manage-secrets)
- [PostgreSQL firewall rules](https://learn.microsoft.com/en-us/azure/postgresql/security/security-firewall-rules)
- [PostgreSQL private networking](https://learn.microsoft.com/en-us/azure/postgresql/network/concepts-networking-private)
- [EF Core production migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)
