# PROGRESS

## Day 1 — 2026-12-16 · tag day-01 · 6 h

**Done:**
- Solution skeleton (.NET 10): Domain → Scheduling → Infrastructure → Api projects with inward-only dependencies; Domain, Scheduling, Integration and Benchmarks test projects. Central package management, `global.json` (SDK 10.0.405), `.editorconfig`, warnings as errors.
- Domain model from section 2: `TimeInterval` (half-open, UTC, minute precision), sites, nights, telescopes, instruments and their per-night installations, programs with quotas, targets, visibility windows, OBs, dependencies, cadence series (minimal), forecast, night plan, assignments, Score/Value (integer weighted minutes).
- OB lifecycle exactly per table 2.1. Quota-affecting transitions take the program; quota methods are `internal`, so the invariant can't be bypassed. Matrix test: all 54 invalid (state × action) pairs are rejected without changing the OB or the quota.
- EF Core + PostgreSQL: snake_case, check constraints mirroring domain guards, composite FKs (instrument compatibility, same-program dependencies), one installation per instrument per date (I11), partial unique index for the published plan per night, `xmin` optimistic concurrency. Migrations `InitialSchema` and `RejectNonFiniteWeatherValues`.
- Integration tests on real PostgreSQL (Testcontainers): model matches migrations, round-trip, every constraint verified by name.
- Api (Minimal API): OpenAPI + Swagger UI, `/health/live` and `/health/ready` (3 s timeout), `TimeProvider`, migrate-on-startup behind a flag.
- `docker compose up` starts Postgres, the API and an empty Angular frontend behind nginx (proxies `/api`, `/health`, `/openapi`, `/swagger`).
- CI (GitHub Actions): build, unit tests, integration tests, frontend build, compose smoke test through nginx.
- `docs/ARCHITECTURE.md` draft (structure, module boundaries, decisions with alternatives); README with run instructions, configuration and assumptions.

**Not done:** everything planned for day 1 is done. `Scheduling.Tests` is still empty — rules arrive on day 4.

**Problems:**
- EF silently dropped one of two check constraints with the same name — caught by tests; enum check names unified.
- A CHECK that evaluates to NULL passes: the time-constraint check accepted a row with only one bound. Fixed and covered by tests.
- PostgreSQL let `NaN`/`Infinity` through `> 0` checks — fixed in a separate migration.
- Npgsql ignores cancellation while connecting, so the 3 s health-check timeout had no effect and the probe waited for Npgsql's own connect timeout (15 s by default). Replaced with a custom check that sets Npgsql timeouts directly.
- Docker: `pg_isready` over the Unix socket reported ready during first-time init (switched to TCP); nginx cached the API's IP (now resolved per request); `libgssapi` error at startup (GSS encryption disabled).

**Plan for tomorrow (day 2, M1):** deterministic small/medium data generator with a determinism test and the hard cases (nights across midnight, site closures, dependency chains and diamonds, unplaceable OBs, nearly exhausted quotas); reference data reads; ProblemDetails with error codes, correlation ID, structured logging; authentication, roles and demo users; complete health checks.
