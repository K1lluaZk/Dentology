# Dentology

Multi-tenant management system for dental clinics: scheduling, clinical records, treatment plans, billing and inventory.

- **API:** ASP.NET Core (.NET 10), layered architecture, EF Core + SQLite (local only for now, no cloud services)
- **Client:** Blazor WebAssembly SPA, Spanish UI
- **Plan:** [`docs/work-plan.md`](docs/work-plan.md) · **Decisions:** [`docs/decisions.md`](docs/decisions.md) · **Rules:** [`AGENTS.md`](AGENTS.md)

## Prerequisites

- .NET SDK 10.0 (see `global.json`)
- Node.js (only to run the Postman collection with Newman)

## Getting started

```bash
dotnet build Src/Dentology/Dentology.sln
```

Run the API (http://localhost:5114, health check at `/health`, OpenAPI at `/openapi/v1.json` in Development):

```bash
dotnet run --project Src/Dentology/Dentology.API --launch-profile http
```

Run the client (http://localhost:5044):

```bash
dotnet run --project Src/Dentology/Dentology.Client --launch-profile http
```

## Database

SQLite, file `dentology.db` next to the API (git-ignored). In Development the API applies pending
migrations on startup. To delete all local data, stop the API and delete the file.

Migrations use the local `dotnet-ef` tool:

```bash
dotnet tool restore
```

```bash
dotnet ef migrations add <Name> --project Src/Dentology/Dentology.Persistence --startup-project Src/Dentology/Dentology.API --output-dir Migrations
```

## Tests

```bash
dotnet test Src/Dentology/Dentology.sln
```

API contract tests (with the API running):

```bash
npx newman run Tests/Postman/Dentology.postman_collection.json -e Tests/Postman/local.postman_environment.json
```

## Repository layout

```
Src/Dentology/      Solution and source projects (Domain, Persistence, Infrastructure, Application, API, Contracts, Client)
Tests/              xUnit, integration (in-memory SQLite), bUnit and Postman tests
docs/               Work plan and decision log
.github/workflows/  CI
```

## Branching

Git Flow: `main` (production), `dev` (integration), `feature/*`, `release/*`, `hotfix/*`. Conventional Commits. See `AGENTS.md`.
