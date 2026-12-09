# Dentology

Multi-tenant management system for dental clinics: scheduling, clinical records, treatment plans, billing and inventory.

- **API:** ASP.NET Core (.NET 10), layered architecture, EF Core + SQL Server
- **Client:** Blazor WebAssembly SPA, Spanish UI
- **Plan:** [`docs/work-plan.md`](docs/work-plan.md) · **Decisions:** [`docs/decisions.md`](docs/decisions.md) · **Rules:** [`AGENTS.md`](AGENTS.md)

## Prerequisites

- .NET SDK 10.0 (see `global.json`)
- Docker (for SQL Server and Azurite)
- Node.js (only to run the Postman collection with Newman)

## Getting started

```bash
cp .env.example .env    # then set a strong MSSQL_SA_PASSWORD
docker compose up -d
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
Tests/              xUnit, integration, bUnit and Postman tests
docs/               Work plan and decision log
.github/workflows/  CI
```

## Branching

Git Flow: `main` (production), `dev` (integration), `feature/*`, `release/*`, `hotfix/*`. Conventional Commits. See `AGENTS.md`.
