# Production security considerations

This repository is a proof of concept. It intentionally optimizes for local setup and demonstration, not production security. The items below are documented requirements only; they are not implemented in the sample.

## Authentication and authorization

The Razor Pages UI and Minimal API are anonymous. An externally exposed deployment therefore lets any caller view execution history and create, edit, or delete schedules.

Before production use:

- Require Microsoft Entra authentication through Azure Container Apps or ASP.NET Core.
- Enforce authorization server-side for both Razor Pages and `/api` routes.
- Define separate read-only and scheduler-operator roles if both audiences exist.
- Prefer internal ingress when public browser access is unnecessary.
- Add tests proving anonymous requests are rejected and each role has only its intended permissions.

## Development credentials

The committed local configuration contains fixed demonstration credentials. Docker Compose also publishes development ports to the host. These values are disposable and must never be reused outside the local PoC.

Before production use:

- Store real credentials outside Git.
- Rotate any demonstration credential that was reused elsewhere.
- Use generated developer secrets and bind local-only ports to loopback where practical.
- Keep production secrets in Container Apps secrets or Key Vault references.

## Azure Service Bus identity

The Azure adapter currently authenticates with a SAS connection string. This is simple for the emulator and PoC, but creates a long-lived symmetric credential.

Before production use:

- Add a namespace-FQDN configuration path using `DefaultAzureCredential`.
- Grant the Container App identity only the Azure Service Bus Data Sender and Data Receiver roles it needs.
- Retain connection-string authentication only for the local emulator.
- Remove the production SAS authorization rule after workload identity is verified.

## PostgreSQL permissions and migrations

The sample applies EF Core migrations during web startup and the deployment guides use the PostgreSQL administrator account. The runtime therefore has schema-changing permissions.

Before production use:

- Apply an EF migration bundle or deployment job before application rollout.
- Give migration automation a separate DDL-capable identity.
- Give the runtime identity only the required CRUD permissions.
- Disable automatic startup migration in the production configuration.
- Use private networking, validate the server certificate, and restrict firewall rules to the application network.

## Workload and data limits

Execution reads are paginated, but the PoC has no authentication, rate limit, active-job quota, or history retention. A caller can create unlimited recurring work, and stored execution history grows indefinitely.

Before production use:

- Define an active-job quota and minimum permitted interval for the intended workload.
- Add request rate limiting to mutation endpoints.
- Add a retention or archival policy for execution history.
- Monitor queue depth, recovery duration, database growth, failed executions, and scheduling latency.

## Deployment checklist

- Authentication and authorization enforced for UI and API.
- External ingress justified; otherwise use internal ingress.
- Workload identity replaces Service Bus SAS.
- Runtime PostgreSQL role cannot alter schemas.
- Database uses restricted networking and verified TLS.
- Secrets come from managed secret storage, never repository files.
- Quotas, rate limits, retention, backups, alerts, and recovery procedures are defined.
- Production migration and rollback are tested before rollout.
