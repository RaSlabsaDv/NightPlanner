# NightPlanner — Architecture

> **Status: draft (day 1).** Sections marked **TODO** describe the planned approach for later days and will be
> replaced by the real design when it lands. Everything else describes code that exists and is tested.

## 1. Solution structure

```
src/
  NightPlanner.Domain          entities, value types, OB lifecycle, quota, Score/Value. No package references.
  NightPlanner.Scheduling      placement rules I1–I14 and planning algorithms (from day 4; today only the
                               spec's UnscheduledReason with its fixed wire names). References Domain only.
  NightPlanner.Infrastructure  EF Core + Npgsql: DbContext, configurations, migrations, startup migrator,
                               deterministic test-data generator and its bulk writer.
  NightPlanner.Api             ASP.NET Core Minimal API host: endpoints, health, OpenAPI, configuration.
  NightPlanner.Web             Angular app (demo UI), served by nginx; talks to the API over HTTP only.
tests/
  NightPlanner.Domain.Tests        unit tests, no DB, no web server
  NightPlanner.Scheduling.Tests    unit + property-based (from day 4)
  NightPlanner.IntegrationTests    HTTP (WebApplicationFactory) + real PostgreSQL (Testcontainers)
  NightPlanner.Benchmarks          BenchmarkDotNet (from the first algorithm)
```

Dependencies point inward only:

```mermaid
graph LR
  Web["NightPlanner.Web (Angular)"] -. HTTP via nginx .-> Api
  Api[NightPlanner.Api] --> Infrastructure[NightPlanner.Infrastructure]
  Infrastructure --> Scheduling[NightPlanner.Scheduling]
  Scheduling --> Domain[NightPlanner.Domain]
```

The direction is enforced by project references: `Domain` has no package or project references, `Scheduling`
references only `Domain`, and nothing below `Api` references ASP.NET Core. Any exception needs an ADR first
(`docs/adr/`). Build-wide settings live in `Directory.Build.props` (net10.0, nullable, warnings as errors,
deterministic) and package versions in `Directory.Packages.props` (central package management with transitive
pinning). The SDK is pinned in `global.json` (10.0.405, `rollForward: latestPatch`) and the API image builds with
the same `sdk:10.0.405` tag; a test fails if the two drift apart.

## 2. Module responsibilities

| Module | Owns | Does not own |
|---|---|---|
| Domain | Entity state and invariants: constructors validate input, state changes only through methods, invalid transitions throw. `TimeInterval`, capabilities, OB lifecycle (spec table 2.1), program quota, `Priority` (spec §2.2). | Placement rules, persistence, time source. |
| Scheduling | One `IPlacementRule` per rule I1–I14, strategies, ToO/overlap/ordering/configuration algorithms (from day 4). Pure: runs and is tested without DB or web server. | Loading data, transactions. |
| Infrastructure | Mapping the domain to PostgreSQL, DB-level integrity (constraints mirror the domain guards, §4), migrations, later the job queue, generator and import. | Business decisions. |
| Api | Composition root, configuration, HTTP endpoints (thin: validate shape → call handler → map result), health, OpenAPI. | Business logic. |

## 3. Domain model

### 3.1 Entities

| Area | Types |
|---|---|
| Common | `TimeInterval` (half-open `[Start, End)`, UTC, whole minutes, `End > Start`), `Capabilities` (distinct, ordinally sorted arrays; subset test by binary search), `DomainException` → `InvalidStateTransitionException`, `QuotaExceededException`, internal `Guard` |
| Sites | `Site`, `Night` (identified by `(SiteId, NightDate)`; may cross UTC midnight; ≤ 24 h), `Telescope` (`ChangeOverMinutes ≥ 0`), `Instrument` (≥ 1 capability, compatible telescopes via `InstrumentCompatibility`), `InstrumentInstallation` (night configuration) |
| Targets | `Target`, `VisibilityWindow` (stored as given, not clipped to the night; I1 + I2 restrict assignments — README → Assumptions) |
| Programs | `ScienceProgram` (category A/B/C, `AllocatedMinutes`, `UsedMinutes`, `ReservedMinutes`) |
| Observations | `ObservationBlock`, `Dependency` (same program, no self-dependency, `LagMinutes ≥ 0`), `CadenceSeries` (minimal until M12), `TimeConstraint` (`EarliestStart ≤ LatestStart`, both inclusive) |
| Weather | `ForecastInterval` (one whole hour per `(SiteId, HourStart)`; site closed if humidity > 85 % or wind > 15 m/s) |
| Planning | `NightPlan` (Draft → Published → Closed) owning `Assignment`s; `Priority` (Score, `WeightedMinutes`, Value) |

All ids are `long`. Constructors take an optional trailing `long id = 0`: 0 means "assigned by the database";
explicit ids are used by tests and, from day 2, the deterministic generator. Properties have private setters;
EF materializes entities through private parameterless constructors.

### 3.2 Where invariants live

**OB lifecycle.** `ObservationBlock` exposes one method per transition of spec table 2.1 — `Schedule`,
`Unschedule(reason)`, `Start`, `Complete(at)`, `Fail`, `Withdraw`, `Cancel(cascadeRoot)`, `Miss`. Every other
(state, action) pair throws `InvalidStateTransitionException` and changes nothing; the test suite runs the full
state × action matrix. The third `Fail` moves the OB to `Abandoned` instead of `Pending`. `Miss` is allowed only for
series instances.

**Quota is changed only by OB transitions.** `ScienceProgram.Reserve`, `ReleaseReservation` and
`ConsumeReservation` are `internal` (visible to `NightPlanner.Domain.Tests` only). Every transition that affects the
quota takes the owning program and checks `program.Id == ProgramId`:

| Transition | Quota effect |
|---|---|
| `Schedule` (Pending → Scheduled) | reserve duration |
| `Complete` (InProgress → Completed) | reserved → used |
| `Unschedule`, `Fail` | release reservation |
| `Withdraw`, `Cancel` from Scheduled | release reservation |
| `Withdraw`, `Cancel` from Pending | none (same signature) |

Each method checks the state first, then ownership and arguments, then changes the quota, and only then the
state. An exception at any point leaves both OB and program unchanged. `ScienceProgram` itself enforces
`0 ≤ Used`, `0 ≤ Reserved`, `Used + Reserved ≤ Allocated` (I9 at the entity level; reaching the limit exactly is
allowed).

**Cancellation is explained.** `Cancel(program, cascadeRootObId)` stores `CancellationReason.Cascade` and the
withdrawn root OB (needed for the M10 audit). `CancellationReason.SeriesFailed` already exists so the M12
`CancelBySeriesFailure` method needs no schema change.

**What the domain deliberately does not check.** Placement rules (overlaps, visibility, weather, I10 "one active
assignment per OB", …) are not entity invariants: they need the whole plan and live in `Scheduling` as one
`IPlacementRule` per rule, reused by every scenario. Dependency acyclicity is a graph property checked on
submission (M2). `NightPlan` only guards its own state: assignments can be added and removed while Draft or
Published, never when Closed.

**Value is exact.** `Priority.WeightedMinutes = Score × Duration` is a `long`; strategies compare and sum it, and
`Value = WeightedMinutes / 60` is computed only for output.

## 4. Persistence

**Stack.** EF Core 10 + Npgsql, snake_case names (`EFCore.NamingConventions`), one `IEntityTypeConfiguration` per
entity under `Infrastructure/Persistence/Configurations`, migrations under `Infrastructure/Persistence/Migrations`
(`dotnet ef`, local tool). Provider setup is in one place, `NightPlannerDbContext.Configure`, used by DI and the
design-time factory. Migrations are never edited after they are pushed; fixes go into a new migration.

**Mapping.** `TimeInterval` and `TimeConstraint?` are EF complex types (`start_at`/`end_at`,
`earliest_start`/`latest_start`). Capability sets are `text[]` mapped through private array fields. Enums are
stored as text, each with a `ck_<table>_<column>_enum` check. Times are `timestamptz`, night dates `date`.

**The database mirrors the domain guards.** Raw SQL that bypasses the domain is still rejected. Every CHECK
constraint, unique index and composite foreign key in the schema has a test that violates it (raw SQL through Npgsql,
or EF where the domain allows the row) and asserts the exact constraint name.

| Domain guard | Database |
|---|---|
| Interval `End > Start` | `ck_<table>_end_at_after_start_at` on nights, visibility windows, assignments |
| Night ≤ 24 h | `ck_nights_max_24h` |
| OB duration 5–480, cloud 0–100, seeing > 0 and finite | `ck_observation_blocks_duration`, `_max_cloud_cover`, `_max_seeing` |
| `EarliestStart ≤ LatestStart`, both or neither | `ck_observation_blocks_time_constraint` |
| Completed ⇔ `CompletedAt`; Abandoned ⇔ 3 failures; failures 0–3 | `_completed_at`, `_abandoned`, `_failure_count` |
| Cancelled ⇔ reason; reason = Cascade ⇔ root OB; the root is another OB | `_cancellation_reason`, `_cancelled_by`, `_cancelled_by_other` |
| Times are real instants (no `MinValue`/`MaxValue` sentinels, which Npgsql stores as ±infinity) | `ck_<table>_times_finite` on nights, visibility windows, OBs, forecasts, assignments |
| Quota non-negative, `Used + Reserved ≤ Allocated` | `ck_programs_minutes_non_negative`, `ck_programs_quota` |
| Forecast on a whole hour, values in range and finite | `ck_forecast_intervals_whole_hour`, `ck_forecast_intervals_values` |
| Dependency not on itself, lag ≥ 0, same program | `ck_dependencies_not_self`, `ck_dependencies_lag`, composite FKs `(predecessor_id, program_id)` / `(successor_id, program_id)` → `observation_blocks(id, program_id)` |
| Installation: instrument compatible with telescope | composite FK `(instrument_id, telescope_id)` → `instrument_compatibilities` |

Two lessons are encoded in these checks. A `CHECK` that evaluates to `NULL` passes, so nullable comparisons use
`IS NOT DISTINCT FROM` or explicit `IS NULL` terms. PostgreSQL sorts `NaN` above every number, so "≥ 0" alone
accepts `NaN`/`Infinity`; open-ended double ranges also have `< 'Infinity'`. Timestamps and dates accept ±infinity,
which Npgsql maps to `DateTime`/`DateOnly` `MinValue`/`MaxValue`: sentinels, not instants, so the domain rejects them
and the database checks `isfinite`.

**Integrity that only the database can give:**
- `ux_night_plans_one_published_per_night`: partial unique index on `night_plans(night_id) WHERE status = 'Published'`.
  Any number of drafts, at most one published plan per night.
- `ix_instrument_installations_instrument_id_night_date` (unique): an instrument is on at most one telescope per
  night date, across all sites (I11 for the configuration).
- `(night_id, night_date)` → `nights(id, night_date)`: the copied night date cannot drift from its night.
- `ix_assignments_plan_id_ob_id` (unique): an OB appears at most once in a plan.
- `ix_forecast_intervals_site_id_hour_start` (unique): one forecast row per site and hour.
- Natural keys are unique: `nights(site_id, night_date)`, site, target and instrument names, program code,
  telescope name per site.

**Domain-only, on purpose:** UTC/whole-minute precision of times, non-blank names, "telescope belongs to the night's
site" (would need `site_id` copied into installations), I10 across plans (depends on plan status; a placement rule),
dependency acyclicity (M2).

**Optimistic concurrency.** `night_plans` has a shadow `uint` property `Version` mapped as row version, i.e.
PostgreSQL's system column `xmin`; no extra column. A concurrent update of the same plan throws
`DbUpdateConcurrencyException` (tested). How that becomes a 409 is part of the transactions design (§6).

**Tests.** One PostgreSQL 17 container per test run; the schema is migrated once into a template database and every
test gets its own database cloned from it. Connection pooling is off for these per-test databases: pooled idle
connections per database would exhaust `max_connections` once the suite has a few hundred tests. A test checks that
the model has no changes without a migration.

## 5. Hosting and configuration

**Composition (`Api/Program.cs`).** `TimeProvider.System` as a singleton (the only source of "now"; tests replace
it with `FakeTimeProvider`), `AddInfrastructure` (DbContext, connection string resolved lazily from
configuration), built-in OpenAPI, readiness checks. Endpoints are grouped per feature: one static
`XxxEndpoints` class per feature with one `MapGroup`. The only feature today is the placeholder
`ServiceInfoEndpoints` (`GET /api/info`: name, version, server time from `TimeProvider`).

**JSON.** Enums are serialized as strings (one global `JsonStringEnumConverter`, member names unchanged, so
`Pending`, `InProgress`, `Published`, `A`… match the spec). Where the spec fixes a different spelling, the enum carries
explicit wire names (`UnscheduledReason` → `NOT_VISIBLE`, …, via `JsonStringEnumMemberName`); a test pins them.

**Configuration.** Only environment variables carry deployment settings; `appsettings*.json` contain no secrets.

| Setting | Behaviour |
|---|---|
| `ConnectionStrings__Default` | Required; missing or blank stops the host at startup. |
| `Database__MigrateOnStartup` | Flag. Applies pending migrations before the host starts. Logs the start, and the finish with `{ElapsedMs}`; a failure is logged as critical with `{ElapsedMs}` and stops the host. |
| `OpenApi__Enabled` | Flag. `/openapi/v1.json` (built-in `Microsoft.AspNetCore.OpenApi`) and Swagger UI at `/swagger` are served in Development or when the flag is true. |

Flags: missing or empty means false; `true`/`false` (any case) are accepted; any other value stops the host.

**Health.**
- `/health/live`: runs no checks, so a database outage never restarts the API.
- `/health/ready`: runs the database check; 503 when it fails.

Both endpoints allow anonymous access. The readiness check (`DatabaseHealthCheck`) connects through the DbContext
with its own Npgsql `Timeout`/`CommandTimeout` of 3 s and no pooling. Npgsql does not honour cancellation while it
waits for the server's first reply, so the health check's own timeout cannot bound a black-holed database host. A
test with a TCP listener that never answers checks 503 within the bound.

**Runtime.**
- **docker compose:**
  - postgres:17 has a TCP `pg_isready` healthcheck; a socket check passes too early during first-time init.
  - The API waits for postgres to be healthy, runs as non-root on port 8080, migrates on startup and serves OpenAPI.
  - nginx serves the Angular build and proxies `/api`, `/health`, `/openapi` and `/swagger` to the API. It resolves
    the API through Docker DNS per request, so the API can be recreated without restarting nginx.
- **CI (GitHub Actions):** build + Domain/Scheduling tests (Release, warnings as errors, TRX artifacts) →
  integration tests on Testcontainers; web production build; compose smoke test: up, readiness and web root
  through nginx, logs on failure, always down.

## 6. Test data generator (M1)

**Where.** `Infrastructure/Seeding`. `Generation/DataGenerator` is pure: it builds domain objects through their
constructors and transitions (so every invariant applies — e.g. `UsedMinutes` comes from real
`Schedule → Start → Complete` runs), with explicit ids, and returns them with a `SeedManifest`. `SeedWriter` persists;
`DatabaseSeeder` wraps both in one transaction. Entry points: the `seed` CLI command, `Seed__OnStartup`, and the
Development-only `POST /api/dev/seed` (small).

**Determinism.** Same `(scale, seed, start)` → identical data, ids included, on any machine:
- Own PRNG (SplitMix64 + xoshiro256**, cross-checked against an independent reference implementation), because
  `System.Random`'s seeded sequence is not guaranteed across .NET versions.
- One stream per entity type and, for per-entity data, per entity: `(seed, name, index)`, names hashed with FNV-1a.
  Extra draws in one stream never shift another.
- No clock (the semester start is a parameter with a fixed default), no transcendental functions (their last bit may
  differ between CPUs), integer minutes and tenths, stable ordering everywhere.
- A golden hash of the day-2 columns for seed 42 (both scales) fails if later days change existing data.

**Extensibility.** Attributes that later milestones store are generated now and kept latent: target coordinates
(M11) already drive the visibility windows; telescope ports (M13) already bound the installations. New kinds of
rows (M12 series, M15 maintenance and Moon data) use new streams and are appended after existing ids.

**Hard cases** are constructed, never picked from random data, so every seed has them; the manifest lists them with
ids (and, for unplaceable OBs, the expected unscheduled reason) and tests check each property on the data itself.

**Bulk write.** Binary `COPY` for every table, with columns, store types, complex properties and value converters
read from the EF model (`EntityTableMap`), so new columns need no writer change; identity sequences are moved past the
explicit ids afterwards. Foreign keys of the written tables are dropped for the copy and re-created under the same
names, which validates every row in one set-based pass: per-row FK checks made the 216k-row `visibility_windows`
copy take 8.3 s instead of about 1 s. The definitions come from `pg_get_constraintdef`, read before anything is
dropped; tests check that afterwards the database has exactly the EF model's foreign keys and that a dangling reference
fails the seed with everything rolled back. A table lock serializes concurrent seeders (tested: exactly one wins); a
non-empty database is refused unless `--reset`.

Dropping FKs is acceptable only because seeding replaces the whole dataset while nothing else writes. The streaming
import (M14, day 14) runs on a live system, where dropping constraints would let concurrent writes skip validation and
take exclusive locks on hot tables. Planned approach there: COPY into an unconstrained staging table, then one
set-based `INSERT … SELECT` into the real table (constraints checked by the statement, in bulk), with conflicts found
by queries over the staging table first.

**Measured** (medium, seed 42, `seed` CLI in Release, AMD Ryzen 5 5500H, PostgreSQL 17 in Docker, 3 runs with
`--reset`): generation 0.44–0.45 s, write 1.74–1.76 s, total 2.19–2.21 s, for 215,818 visibility windows, 20,000 OBs,
2,974 forecast hours and 1,655 dependencies. Small: 0.35 s. Before re-creating FKs instead of checking them per row,
the write took 11.4 s.

## 7. Planned (TODO)

- **Transactions (day 5):** one explicit transaction per command (publish, manual edit, ToO, withdrawal, weather,
  rollback, import), opened by the command handler around load → rules → domain transitions → save.
- **Concurrency (day 5):** program rows locked with `SELECT … FOR UPDATE` in ascending id order before quota
  changes; plan edits use the `xmin` row version and surface conflicts as 409 instead of retrying silently.
- **Background jobs (day 8):** one jobs table (status, progress, result, error) claimed with
  `FOR UPDATE SKIP LOCKED`, shared by weather, forecast and import; strictly sequential per site.
- **Errors and observability (day 2):** ProblemDetails with machine-readable `code`, correlation id header and log
  scope, structured logging.
- **Authentication and authorization (day 2):** demo users per role; role policies plus a resource check (a PI may
  touch only their own programs → 403).

## 8. Decisions

| # | Decision | Alternatives considered | Why |
|---|---|---|---|
| D1 | **Minimal API** with one static `XxxEndpoints` class and `MapGroup` per feature | MVC controllers | Less ceremony for thin endpoints; feature grouping without base classes; typed results feed OpenAPI directly. |
| D2 | **`long` ids** (identity, `GENERATED BY DEFAULT`) for every entity | GUIDs (some spec response examples show string ids) | Matches the spec's numeric ids (`obId: 4182`); compact indexes; explicit ids possible for deterministic seeding. Recorded in README → Assumptions. |
| D3 | **xUnit v3 on Microsoft.Testing.Platform** (`global.json` → `test.runner`) | xUnit v2 + VSTest | xUnit v3 runs only on MTP under the .NET 10 SDK's `dotnet test`; built-in TRX/JUnit reports, no adapter packages. An empty test run fails (exit 8) in every test project. |
| D4 | **Quota coupled to OB transitions:** transitions take the owning `ScienceProgram`; quota methods are internal | An application service calls OB and program separately | State and quota cannot drift apart, and the invariant is unit-testable in the domain. Cost: cross-aggregate method parameter. |
| D5 | **`CancellationReason` (Cascade / SeriesFailed) + `CancelledByObId`**, with DB checks Cancelled ⇔ reason and Cascade ⇔ root | Nullable root only; add series failure on day 12 | The cause of every cancellation is explicit (audit in M10); day 12 adds a method, not a schema change. |
| D6 | **Readiness probe with its own Npgsql timeouts** (3 s, no pooling) via the DbContext | `AddDbContextCheck` + registration timeout; a global `Timeout` in the app connection string | The registration timeout relies on cancellation, which Npgsql ignores during connect (in the test the probe ran until Npgsql's own 60 s connect timeout). A global timeout would also cap waiting for pooled connections under load. |
| D7 | **Exact `WeightedMinutes` (`long`)** instead of a floating Value | `decimal`; `double` | Exact and deterministic sums and comparisons, fast in hot loops; divide by 60 only for output. |
| D8 | **Migrate on startup behind a flag** | Separate migration step (EF bundle / init container) | Simplest for `docker compose up`; single API instance assumed (README → Assumptions). |
| D9 | **Database constraints mirror domain guards** (§4) | Trust the domain only | Spec requires DB-level integrity; protects against raw SQL, bulk import (`COPY`) and future code paths. |
| D10 | **Own seeded PRNG with named streams** for the generator | `System.Random(seed)`; one global stream | Reproducible across runtimes and machines; adding data on later days does not shift existing data. |
| D11 | **COPY with columns from EF metadata; FKs dropped and re-created around the copy** | EF `SaveChanges`; hand-written column lists; per-row FK checks; `session_replication_role = replica` | `SaveChanges` is far too slow for 240k rows; metadata keeps the writer in step with the model; re-created FKs validate everything set-based (8.3 s → 0.05 s for windows) without disabling integrity, and need no superuser. |
