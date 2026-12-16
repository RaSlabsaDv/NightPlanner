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

## Configuration

Set through environment variables (no secrets in `appsettings*.json`):

| Variable | Default | Meaning |
|---|---|---|
| `ConnectionStrings__Default` | — (required) | PostgreSQL connection string; the API refuses to start without it. |
| `Database__MigrateOnStartup` | `false` | Apply pending EF migrations before the host starts; a failed migration stops the host. |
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
5. **All domain times are UTC with whole-minute precision.** The domain rejects anything else; callers (API,
   import) normalize input before it reaches the domain.
6. **Time-critical start bounds are inclusive:** `EarliestStart ≤ Start ≤ LatestStart` (as written in I3).
7. **Migrations on startup assume a single API instance.** With `Database__MigrateOnStartup=true` the API migrates
   before it starts serving; docker compose runs exactly one API container. Several replicas starting at once would
   rely on EF Core's migration lock, which is not verified here — with more than one instance, migrate with one of them
   (or a separate step) and leave the flag off on the rest.
