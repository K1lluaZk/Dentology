# AGENTS.md — Dentology

Rules for every contributor, human or AI agent. Full context: [`docs/work-plan.md`](docs/work-plan.md).
Decisions: [`docs/decisions.md`](docs/decisions.md).

## What this is

Multi-tenant web app for dental clinics: scheduling → clinical care → treatment plan → billing → follow-up.
.NET 11 API (layered, RealEase `98ba728` structure) + Blazor WebAssembly SPA.
Runs locally only for now: **SQLite** database, no cloud services (see `docs/decisions.md`).

## Rules

1. **Don't break what works.** Minimal, localized changes. If a change affects another module, say so in the PR before doing it.
2. **Good practices.** Clear names, one responsibility per layer, no duplicated logic. **No secrets in code**: use User Secrets locally.
3. **Every new feature or bug fix ships with a test.** Run the full suite before closing a task.
4. **Git Flow.** `main`, `dev`, `feature/<jira-id>-<description>`, `release/x.y.0`, `hotfix/x.y.z`. Never work directly on `main` or `dev`. Conventional Commits, one logical change per commit.
   **AI agents never commit to, push to or merge into `main` or `dev`.** Work on a separate branch and push it; only the owner merges.
5. **CI/CD.** Every PR runs lint + tests + build. No green pipeline, no merge.
6. **No new library without a written justification** (add it to `docs/decisions.md` and the work plan §4.2 table).
7. **Architecture.** Respect the layers below. Don't add references that skip or invert them.
8. **Language.** Code, comments, commits and docs in **English**. User-facing UI text in **Spanish**, only through `.resx` resources (`IStringLocalizer<SharedResource>`), never hard-coded in `.razor` files.

## Layers

| Project | Responsibility | May reference |
|---|---|---|
| `Dentology.Domain` | Entities, `BaseEntity`, `IRepository<T>`, enums, state machines | — |
| `Dentology.Persistence` | `DbContext` (EF Core + SQLite), EF configurations, migrations | Domain |
| `Dentology.Infrastructure` | Repositories, `UnitOfWork`, exceptions, external services (file storage, WhatsApp, Email, PDF) | Domain, Persistence |
| `Dentology.Application` | Use-case services, manual entity ↔ DTO mapping | Domain, Infrastructure, Contracts |
| `Dentology.API` | Controllers, SignalR hubs, Hangfire jobs, middleware | Application, Infrastructure, Persistence, Domain |
| `Dentology.Contracts` | DTOs shared by API and Client (DataAnnotations validation) | — |
| `Dentology.Client` | Blazor WASM SPA, one folder per module under `Features/` | Contracts |

Fixed patterns (work plan §5.3):

- Services depend on **interfaces** (`IAppointmentRepository`, `IUnitOfWork`), never concrete classes.
- Repositories never call `SaveChangesAsync()`. Only `IUnitOfWork.CompleteAsync()` commits.
- No `catch { return 0; }`. Throw domain exceptions; the global middleware returns ProblemDetails and logs.
- REST routes: `GET /api/appointments`, `POST /api/appointments/{id}/check-in`.
- Every entity inherits `BaseEntity` (`ClinicId`, audit fields, soft delete). Clinical and financial data is never physically deleted.
- Dates are stored in UTC.
- Every endpoint gets a test proving a user from another clinic or without permission gets 403/404.
- Package versions live only in `Directory.Packages.props`.

## Commands

```bash
dotnet build Src/Dentology/Dentology.sln
dotnet test Src/Dentology/Dentology.sln
dotnet format Src/Dentology/Dentology.sln --verify-no-changes
```

## Definition of Done

See work plan §18: tests pass, CI green, permissions and tenant isolation tested, no secrets, UI text in `.resx`, docs and Postman collection updated.
