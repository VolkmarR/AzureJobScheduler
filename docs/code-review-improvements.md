# Completed PoC code-quality improvements

Security and production-identity work is intentionally excluded from this backlog. See [Production security considerations](production-security-considerations.md) if the PoC is promoted toward production.

The timestamp-precision and scheduling-concurrency findings were fixed in commit `4cb2ec5`. The seven non-security follow-ups from that review are now implemented.

## Implemented work

| Priority | Improvement | Implementation |
| --- | --- | --- |
| 1 | Recover from a failed Service Bus processor | Processor startup failures now escape the background worker and explicitly stop the host, allowing Container Apps to restart it. The SDK processor is isolated behind a lifecycle adapter and is always disposed. |
| 2 | Test production PostgreSQL | Testcontainers starts the pinned PostgreSQL 18 image, applies real EF migrations, and verifies timestamp precision and optimistic-concurrency races against Npgsql. |
| 3 | Bound execution history | The API and Razor page use validated pagination (50 by default, 200 maximum). Queries use stable descending ordering and a matching PostgreSQL index on `(ExecutedAtUtc, Id)`. |
| 4 | Make recovery provider-aware | Durable Azure handles survive restarts. In-memory TickerQ handles and foreign-provider handles are cancelled and replaced; periodic recovery still targets only pending schedules. |
| 5 | Test scheduler lifecycles | Tests cover durable and in-memory recovery, provider switching, Azure worker failure, Azure message settlement, and real typed TickerQ delivery into the shared handler. |
| 6 | Make verification reproducible | Restore uses committed package locks; builds enable strict analyzers and vulnerability enforcement. SDK, runtime, tools, packages, and Compose images are versioned or digest-pinned. A repository-specific CI workflow is intentionally omitted for this PoC. |
| 7 | Use provider-neutral UI text | The Jobs page now describes the configured provider rather than naming Service Bus. Razor coverage guards the wording. |

## Explicit non-goals for this PoC

- Separate API and Razor Pages projects. Both correctly share the same application service.
- Runtime provider switching.
- Multi-replica TickerQ Core scheduling.
- TickerQ persistence, dashboard, Redis, or cron-based recurrence.
- A generic repository or unit-of-work abstraction over EF Core.
