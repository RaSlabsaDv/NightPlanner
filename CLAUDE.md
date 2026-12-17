# CLAUDE.md — NightPlanner

ASP.NET Core backend that builds night observation schedules for a consortium of observatories. This is a test assignment (.NET Backend, Strong Middle level): 15 working days with daily deadlines. The full spec is in `.agent/task.pdf` (local only, gitignored). If this file and the spec disagree, the spec wins — record the discrepancy in README → "Assumptions".

## 0. Authorship and git — hard rules

- **The repository has exactly one author and contributor: the human developer.** The agent is a tool, not a participant.
- **Never commit, push, tag, amend, rebase or create branches without explicit permission** for that specific action. Default: leave changes in the working tree. When asked to commit, propose the message first unless told otherwise.
- **No agent traces in the repo:**
  - no `Co-Authored-By`, `Generated with …`, or any AI/agent mention in commit messages, PR descriptions, code comments, or docs;
  - `CLAUDE.md` is committed to the repo (by the developer); `.claude/` and `.agent/` are listed in `.gitignore` and are never staged;
  - git author/committer is always the developer's own config — never override `user.name` / `user.email`.
- Commits (when permitted): small and meaningful, Conventional Commits style (`feat(scheduling): add I6 overlap rule`). No "end of day" mega-commits.
- Tags also require permission. Tagging conditions — see §0a.
- No secrets in the repo (`.env` gitignored, `.env.example` committed).

## 0a. Daily deadlines and schedule

- **Daily deadline: 23:59 in the time zone agreed at the start.** By the deadline: changes pushed, CI green, tag `day-NN` set, and PROGRESS.md has the day's entry (done, not done, hours spent, problems, plan for tomorrow). The developer pushes, tags and writes PROGRESS.md; the agent keeps the work shippable so this is possible.
- **Checkpoints — days 5, 10, 15:** tags `week-1`, `week-2`, `final` plus a demo of up to 30 minutes with the organizers.
- **Ahead of schedule** → move to the next day's scope or to B-items (developer decides which).
- **Behind schedule** → say so early in the day, not at the deadline: what will move, to which day, and how it will be caught up, so it can go into PROGRESS.md. Never hide a slip by cutting tests or faking completeness.
- Regularity is graded (spec §11): prefer a smaller, finished, green day over a large broken one. Near the deadline, stop starting new things and stabilize (build, tests, docs).
- Working days are Mon–Fri; day 1 is the first working day after receiving the task.

| Day | Scope |
|---|---|
| 1 | Skeleton: solution builds, `docker compose up` (API + DB + empty frontend), Swagger, green CI; domain model + migrations; OB lifecycle unit tests; ARCHITECTURE.md draft |
| 2 | M1: generator small/medium + determinism test; reference data reads; ProblemDetails, correlation ID, structured logs; auth, roles, demo users; health checks |
| 3 | M2: batch submission + validation, Example 1, 100k chain, satisfiableBy + pagination, resource authorization, ALGORITHMS.md M2 |
| 4 | M3 pt.1: rules I1–I11 as reusable components + tests; baseline strategy; unscheduled reasons; draft plan endpoint |
| 5 | M3 pt.2: second strategy + comparison on medium; transactional publish with Idempotency-Key; both concurrency integration tests; manual edits with 409; property-based plan invariants → **`week-1`** |
| 6 | M4: conflict report, Example 2, overlap count without pair enumeration, naive version + measurements (1k/10k/100k). Frontend: night timeline, build & publish |
| 7 | M5: Example 3, re-placement of preempted OBs, 422 with reasons, Idempotency-Key, proof of minimum in ALGORITHMS.md |
| 8 | M6: durable background processing (restart + resend integration test), per-site ordering, Example 4, stability, result diff |
| 9 | M7 + M10: Example 5, versions for all plan changes, Example 6, rollback with re-validation, audit log. Frontend: ToO, weather, versions |
| 10 | M8 + M9: free-time search ≤ 100 ms on medium, both reports, measurements. Frontend: unscheduled by reason, dependency graph, import report → **`week-2`** |
| 11 | M11: coordinates & slew params in generator, I12 in all strategies, Example 7, order optimization, comparison with brute force (≤ 9 assignments) |
| 12 | M12 pt.1: series submission, Missed/Failed + notifications, Example 8, forecast job for N nights, at-risk OBs |
| 13 | M12 pt.2 + M13: fairness bonus + comparison; night configuration proposal, Example 9, greedy vs exact; parallel planning with determinism test + measurements |
| 14 | M14: 1M-record background import with progress & cancellation, three policies, Example 10, peak memory & time in ALGORITHMS.md. Frontend: forecast, import progress |
| 15 | M15: I13, I14 with tests; `git diff --stat` + explanations in PROGRESS.md; final README, ARCHITECTURE.md, ALGORITHMS.md → **`final`** |

## 1. Working principles

1. **The developer owns every decision.** They will explain each one at the interview and modify the code live. Before any non-trivial change (new module, algorithm, transaction boundary, library) propose options with trade-offs and wait for a choice. Trivial choices: decide and mention them in the summary.
2. **Less, but finished and tested.** Untested code counts as not done.
3. **No speculative abstractions.** An interface exists only with ≥2 implementations or a real test seam (`IPlacementRule`, `ISchedulingStrategy`, `TimeProvider`). No empty pass-through layers.
4. **Ambiguity → explicit assumption.** Pick a reasoned interpretation, write it into README → "Assumptions", move on. Never silently invent behavior.
5. **Determinism above all.** Same inputs (including current time) → same output.

## 2. Stack

- .NET 10, C#, ASP.NET Core **Minimal API** (endpoints grouped per feature via `MapGroup`, one static `XxxEndpoints` class per feature), OpenAPI/Swagger. No MVC controllers.
- PostgreSQL + EF Core (Npgsql), migrations. **Never use EF InMemory**, not even in tests.
- Tests: xUnit v3 on Microsoft.Testing.Platform (no VSTest, no coverlet), CsCheck (property-based), Testcontainers (PostgreSQL), `FakeTimeProvider`.
- Benchmarks: BenchmarkDotNet (separate project; results copied into ALGORITHMS.md).
- Frontend: Angular (latest, standalone components, Angular CLI), demo only — served by nginx in docker compose. Keep it minimal: it barely affects grading (5%).
- Whole system starts with `docker compose up`. CI: GitHub Actions (build + unit + integration).

## 3. Solution layout and dependency direction

```
src/
  NightPlanner.Domain          // entities, states, invariants, Score/Value. No dependencies.
  NightPlanner.Scheduling      // rules I1–I14, strategies, algorithms (ToO, overlaps, configuration, ordering). Depends on Domain only.
  NightPlanner.Infrastructure  // EF Core, migrations, background job queue, data generator, import.
  NightPlanner.Api             // HTTP: endpoints, auth, ProblemDetails, middleware.
  NightPlanner.Web             // Angular frontend
tests/
  NightPlanner.Domain.Tests
  NightPlanner.Scheduling.Tests      // unit + property-based, no DB, no web server
  NightPlanner.IntegrationTests      // HTTP + Testcontainers
  NightPlanner.Benchmarks
docs/  // ARCHITECTURE.md (+ adr/), ALGORITHMS.md
```

Dependencies point inward only: `Api → Infrastructure → Scheduling → Domain`. `Domain` and `Scheduling` never reference EF, ASP.NET or HTTP. Any exception requires an ADR first.

## 4. Domain model

- **Invariants live in entities**: private setters; state changes only via methods (`ob.Schedule()`, `ob.Fail()`, …). Invalid transitions throw a domain exception. No public setters for states, quotas, or plans.
- OB lifecycle is exactly spec table 2.1. Every other transition is rejected, and each rejected transition has a test.
- Program quota (`AllocatedMinutes`, `UsedMinutes`, `ReservedMinutes`) changes only through Program methods that enforce I9.
- **Time:** UTC everywhere, minute precision. Current time only via `TimeProvider`; `DateTime.Now` / `UtcNow` are forbidden in code.
- **Intervals are half-open** `[Start, End)`; touching is not overlapping. Use a dedicated value type (`TimeInterval`) with `Overlaps`, `Contains`, `Duration` — no ad-hoc comparisons.
- **Ids are `long`** for all entities (DB identity columns), matching the spec's examples. Client temp keys in batch OB submission (M2) are strings resolved to ids inside the transaction.
- A night may cross UTC midnight: night date ≠ `Start` date. A night is identified by `(SiteId, NightDate)`.

Code names: Site, Night, Telescope, Instrument (Capabilities), Program (Category A/B/C), Target, ObservationBlock (OB), CadenceSeries, Dependency (LagMinutes), Forecast, NightPlan (Draft/Published/Closed), PlanVersion, Assignment, TargetOfOpportunity (ToO), Job, MaintenanceWindow, MoonData.

## 5. Placement rules (I1–I14)

- **One implementation per rule:** an `IPlacementRule` class in `Scheduling/Rules/`, one file per rule (`I06_NoTelescopeOverlapRule.cs`), registered — never called ad hoc.
- The same rules serve all strategies, manual edits, ToO, weather replanning, version rollback, import validation, and order optimization. **Duplicating rule logic anywhere else is forbidden.**
- A rule returns a structured violation (`rule`, `obId`, `conflictsWith`, `message`), not a bool — this feeds 409 `plan_conflict` directly.
- Unscheduled-reason order is fixed and data-driven, not an if-chain:
  `NOT_VISIBLE → TIME_CONSTRAINT → WEATHER → MOON → MAINTENANCE → DEPENDENCY_UNMET → QUOTA_EXCEEDED → NO_FREE_TIME`.
- ToO applies I1, I2, I4, I5, I6, I11, I13, I14. I7, I9, I12 do not apply to ToO.
- **M15 rule:** I13 and I14 are added as **new files + registration**. Existing rules and strategies are not edited. Any change to an existing file on day 15 must be justified in PROGRESS.md.

## 6. Determinism

- Every sort has a complete tie-break, ending with Id. Comparers live in static `IComparer` instances.
- Never rely on `Dictionary`/`HashSet` iteration order for output.
- `Random` only with an explicit seed (generator, tests). No `Guid.NewGuid()` inside scheduling logic.
- Parallel planning (M13): result independent of degree of parallelism; the "1 thread == N threads" test is mandatory.

## 7. Algorithms and performance

Budgets from the spec (developer laptop):

| What | Budget |
|---|---|
| Site plan, ~7,000 OBs (M3) | ≤ 2 s (algorithmic part) |
| Validate 200,000 records (M4) | ≤ 2 s |
| Free-time search (M8) | ≤ 100 ms |
| Order optimization per night (M11) | ≤ 1 s |
| Forecast 30 nights × 3 sites (M12) | ≤ 60 s, DB loaded once per forecast |
| Configuration proposal (M13) | ≤ 1 s |
| Import 1,000,000 records (M14) | ≤ 2 min, peak memory ≤ 300 MB |

Rules:
- No O(n²) where a better approach is obvious. Each algorithm gets an ALGORITHMS.md entry: idea, data structures and why, time/space complexity, edge cases, measurements.
- Hot loops: no LINQ, no linear lookups, no re-enumeration of `IEnumerable`, no per-iteration allocations. Build indexes up front (`Dictionary`, sorted arrays + binary search).
- No recursion on graphs — iterative DFS/BFS only (100,000-OB chain).
- Any `acos` argument is clamped to [−1, 1].
- Large files are streamed (`Utf8JsonReader` / `DeserializeAsyncEnumerable`, NDJSON) — never loaded whole.
- Honest measurements: methodology, hardware, iterations. Never invent numbers.

## 8. Backend conventions

- Thin endpoints: validate request shape → call handler/service → map response. **No business logic in endpoints or EF configuration.**
- `async/await` end-to-end with `CancellationToken` on every async method. `.Result`, `.Wait()`, `GetAwaiter().GetResult()` are forbidden.
- Errors only as ProblemDetails (RFC 9457) with a machine-readable `code`: `validation_failed`, `dependency_cycle`, `plan_conflict` (+`violations`), `quota_exceeded`, `not_found`, `forbidden`, `idempotency_conflict`, `no_feasible_slot`, `concurrency_conflict`, `database_not_empty`. Add new codes to this list.
- Never swallow exceptions; the global handler logs them with the correlation ID.
- Correlation ID per request: response header + log scope.
- Structured logs (`{ObId}`, `{PlanId}`, `{ElapsedMs}`); no secrets or excess personal data.
- JSON enums are strings. Where the spec fixes the wire format, match it exactly (e.g. unscheduled reasons `NOT_VISIBLE`, `TIME_CONSTRAINT`, … and rule codes `I1`…`I14`) via explicit names, not the default converter's casing.
- Large lists are always paginated.
- Authorization is two-level: role (PI / Planner / Operator / Analyst) + resource (PI only touches own programs → 403).
- Request size limits enabled; streaming import has its own limit.

## 9. Database, transactions, concurrency

- Integrity is also enforced in the DB: FKs, check constraints (`end > start`, …), partial unique index "one Published plan per (site, night)", unique idempotency keys.
- Reads: `AsNoTracking` + projections, no N+1. Batched writes; `COPY` for bulk import.
- Explicit transaction boundaries for publish, manual edits, ToO, withdrawal, weather processing, rollback, import. No partially applied changes.
- Quotas: lock program rows with `SELECT … FOR UPDATE` **always in ascending Id order** (deadlock avoidance). Decision and alternatives documented in ARCHITECTURE.md.
- Concurrent plan edits use row versioning (optimistic concurrency, `xmin`). Conflicts are handled explicitly (retry or 409) — never lost silently.
- `Idempotency-Key` supported for publish, ToO, weather updates (by update id), and import.

## 10. Background jobs

- One shared mechanism for weather (M6), forecast (M12), import (M14): a DB jobs table with status, progress, result, error; claimed via `FOR UPDATE SKIP LOCKED`.
- A job is persisted before returning 202. Post-restart behavior is defined and documented (weather → reprocessed; import → Failed).
- Updates for one site run strictly sequentially in arrival order; different sites run in parallel.
- One job's failure never stops others. Cancellation via `CancellationToken`.

## 11. Tests

- `Domain` and `Scheduling` are tested without a DB or web server.
- Every rule I1–I14: valid and invalid cases. Every spec example 1–10 is its own test, e.g. `Example03_TooPicksMinimalPreemption`.
- Property-based (CsCheck): any strategy's output, with and without order optimization, satisfies all rules.
- Efficient algorithms are cross-checked against naive/brute-force versions on small random inputs (M4, M11, M13, M14).
- Mandatory edge cases: night across midnight, touching intervals, quota exactly at limit, duration == visibility window, hours without forecast, empty OB pool, site closed all night, zero denominator in reports, empty import file.
- Integration (Testcontainers): end-to-end flow, two concurrent publishes, ToO with repeated key, weather with restart and resend, import, rollback with 409, foreign program → 403.
- **No `Thread.Sleep` / `Task.Delay` for synchronization.** Time only via `FakeTimeProvider`. Tests isolate DB state.
- Naming: `Method_Scenario_Expected` or `ExampleNN_...`.

## 12. Docs (updated together with code, not at the end)

- `README.md` — run, data generation, tests, demo users, done/not done, **Assumptions**.
- `docs/ARCHITECTURE.md` (+ `docs/adr/NNN-*.md`) — structure, module boundaries, transactions, concurrency, background jobs, alternatives considered.
- `docs/ALGORITHMS.md` — sections for M2–M8, M10–M14 plus comparisons for M3, M4, M11, M12, M13.

## 13. Commands

```bash
docker compose up                                   # API + Postgres + frontend
dotnet build
dotnet test --project tests/NightPlanner.Scheduling.Tests   # fast unit tests (Microsoft.Testing.Platform, xUnit v3)
dotnet test                                                 # all tests (Docker required for Testcontainers)
dotnet tool restore
dotnet ef migrations add <Name> --project src/NightPlanner.Infrastructure --output-dir Persistence/Migrations
dotnet run -c Release --project tests/NightPlanner.Benchmarks
dotnet run --project src/NightPlanner.Api -- seed --scale small --seed 42
```
(Update as soon as commands change.)

## 14. How the agent works

- Re-read the relevant Mxx section of the spec before each task instead of relying on memory.
- Split large tasks into steps; build and tests stay green after each step.
- New rule or strategy = new file + registration. If an existing rule must change, stop and explain why first.
- After implementing an algorithm, immediately update ALGORITHMS.md (complexity + measurements) and add the spec-example tests.
- Changes stay uncommitted unless the developer said otherwise.

## 15. Bug hunt after every step/phase

Before reporting a step as done, review the step's own diff and actively look for bugs in the places they usually hide. Every bug found gets a regression test first, then the fix.

Checklist (check what applies to the diff):
- **Intervals and time:** half-open boundaries (touching ≠ overlapping), nights across UTC midnight, night date vs `Start` date, minute truncation, `DateTimeKind`/UTC, hours without forecast treated as unusable.
- **Off-by-one and limits:** quota exactly at the limit (I9), 3rd failure → Abandoned, `⌊K/3⌋` missed instances, `min(2×WaitingNights, 30)`, negative WaitingNights, inclusive vs exclusive ranges (`EarliestStart ≤ Start ≤ LatestStart`, series `[S+iP−T, S+iP+T]`), pagination edges, `limit` handling.
- **Quota and state consistency:** every transition that must reserve/release/consume does so exactly once; no path leaves Reserved out of sync with Scheduled/InProgress OBs; cascade releases each OB once.
- **SQL and EF:** CHECKs that evaluate to NULL pass silently; constraint/index name collisions (EF keeps one silently); read the generated migration SQL; N+1, missing `AsNoTracking`, client-side evaluation, accidental full-table loads, missing indexes for new queries.
- **Concurrency and transactions:** operation fully inside one transaction; row locks in ascending Id order; optimistic concurrency conflicts surfaced (not swallowed); idempotent retry with the same key returns the same result; behavior after restart.
- **Determinism:** every sort has a full tie-break; no reliance on `Dictionary`/`HashSet` order, `DateTime.UtcNow`, unseeded `Random`, or thread completion order.
- **Async:** `CancellationToken` passed all the way down; no sync-over-async; no fire-and-forget tasks; no `async void`.
- **Rules:** no rule logic duplicated outside its `IPlacementRule`; correct rule subset for ToO; unscheduled reason = first empty step in the fixed order.
- **Math and algorithms:** `acos` clamp, division by zero → `null` in reports, overflow in `long` sums, recursion depth, accidental O(n²) in hot paths.
- **API and security:** correct status code + `code` in ProblemDetails; PI resource check (foreign program → 403); request size limits; no secrets or personal data in logs.

Then do a quick mutation check on the step's key logic: temporarily break one line (flip a comparison, drop a release), confirm a test fails, restore it.

In the step report, list under **"Bug hunt"** what was checked, what was found and fixed (with the test that now covers it), and anything suspicious left open.