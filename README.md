# NightPlanner

Backend that builds night observation schedules for a consortium of observatories.

> Work in progress. Run instructions, data generation, demo users and the done/not-done list are added as the
> corresponding parts land.

Design and decisions: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Run

```bash
docker compose up --build
```

| URL | What |
|---|---|
| http://localhost:4200 | Web UI (nginx); also proxies `/api`, `/health`, `/openapi`, `/swagger` to the API |
| http://localhost:4200/swagger | Swagger UI |
| http://localhost:8080 | API directly (bound to 127.0.0.1) |
| `localhost:5433` | PostgreSQL (bound to 127.0.0.1; 5433 avoids clashing with a local PostgreSQL) |

The API applies migrations on startup. Defaults are local-development values; copy `.env.example` to `.env` to change
them (the DB password only takes effect on a fresh volume: `docker compose down -v`).

## Test data

A deterministic generator (spec M1) creates sites, nights, telescopes, instruments and their per-night installation,
programs, targets, visibility windows, hourly forecasts, observation blocks and dependencies. The same scale, seed and
start date always produce the same data, ids included.

| Scale | Sites | Telescopes | Instruments | Programs | OBs | Nights | Use |
|---|---|---|---|---|---|---|---|
| `small` | 1 | 2 | 4 | 5 | 60 | 7 | UI demo (seeded automatically by docker compose) |
| `medium` | 3 | 8 | 12 | 60 | 20,000 | 90 | performance (about 216k visibility windows) |

```bash
# docker compose seeds small:42 on first start (Seed__OnStartup); to reseed or use another scale:
docker compose run --rm api seed --scale medium --seed 42 --reset

# locally (needs ConnectionStrings__Default); applies migrations first
dotnet run --project src/NightPlanner.Api -- seed --scale small --seed 42
dotnet run --project src/NightPlanner.Api -- seed --scale medium --seed 7 --start 2027-03-01 --reset --manifest manifest.json
```

- `--start` (default `2027-01-04`) is the first night of the semester. The default is fixed so data is reproducible;
  pass a later date when demonstrating after the default semester has passed (ended nights cannot be planned).
- A non-empty database is refused unless `--reset` is given (it replaces all data).
- `--manifest` writes where the deliberately placed hard cases are (nights across UTC midnight, site closures,
  hours without forecast, dependency chains and diamonds, unplaceable OBs with their expected reason, nearly exhausted
  quotas, an OB exactly as long as its visibility window, time-critical OBs).
- In Development, `POST /api/dev/seed?seed=42&reset=false` seeds the small dataset and returns the same manifest.
- Seeding medium takes about 2.2 s on a laptop (generation 0.45 s, database write 1.75 s; see ARCHITECTURE §6).

Published plans for medium (spec M1: at least 30 nights per site) need the planner and are added on day 5.

## Configuration

Set through environment variables (no secrets in `appsettings*.json`):

| Variable | Default | Meaning |
|---|---|---|
| `ConnectionStrings__Default` | — (required) | PostgreSQL connection string; the API refuses to start without it. |
| `Database__MigrateOnStartup` | `false` | Apply pending EF migrations before the host starts; a failed migration stops the host. |
| `Seed__OnStartup` | — | `scale:seed[:yyyy-MM-dd]`, e.g. `small:42`: seed when the database is empty (after migrations); otherwise skip with a log line. |
| `OpenApi__Enabled` | `false` | Serve `/openapi/v1.json` and Swagger UI at `/swagger` outside Development (always on in Development). |

Health: `GET /health/live` (process only) and `GET /health/ready` (database reachable, otherwise 503).

## Tests

```bash
dotnet test                                            # all tests (Docker required for integration tests)
dotnet test --project tests/NightPlanner.Domain.Tests  # one project
```

## Assumptions

Interpretations of the spec where it is silent or ambiguous.

1. **Ids are `long`** (DB identity columns) for every entity, including plans and jobs, although some response
   examples in the spec show string ids (`"planId": "c2f1…"`).
2. **Visibility windows are stored as given.** A window that extends past the night bounds is not rejected or
   clipped on input; I1 (inside the night) and I2 (inside a visibility window) together restrict an assignment to
   their intersection.
3. **WaitingNights** (§2.2) = whole days between the UTC date of submission and the night date, never negative.
4. **"An instrument is installed on at most one telescope per night" across sites** means per night date: an
   instrument can have at most one installation per `NightDate`, regardless of site.
5. **All domain times are UTC with whole-minute precision.** The domain rejects anything else, including the
   `DateTime`/`DateOnly` `MinValue`/`MaxValue` sentinels (Npgsql stores them as ±infinity, which the database
   rejects); callers (API, import) normalize input before it reaches the domain.
6. **Time-critical start bounds are inclusive:** `EarliestStart ≤ Start ≤ LatestStart` (as written in I3).
7. **Migrations on startup assume a single API instance.** With `Database__MigrateOnStartup=true` the API migrates
   before it starts serving; docker compose runs exactly one API container. Several replicas starting at once would
   rely on EF Core's migration lock, which is not verified here — with more than one instance, migrate with one of them
   (or a separate step) and leave the flag off on the rest.
8. **Generated visibility windows follow a simplified model.** The generator derives windows from latent target
   coordinates (transit drifting with sidereal time, a half-width that shrinks with |latitude − declination|) using
   integer arithmetic only, so the data is identical on every machine. The rest of the system treats windows purely
   as input data, as the spec says.
9. **PI user ids are fixed by the generator** (small: 1–2, medium: 1–20); the users table and its foreign key arrive
   with authentication and keep these ids.
