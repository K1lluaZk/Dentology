# Dentology

Multi-tenant management system for dental clinics: scheduling, clinical records, treatment plans, billing and inventory.

- **API:** ASP.NET Core (.NET 11), layered architecture, EF Core + SQLite (local only for now, no cloud services)
- **Client:** Blazor WebAssembly SPA, Spanish UI
- **Plan:** [`docs/work-plan.md`](docs/work-plan.md) · **Decisions:** [`docs/decisions.md`](docs/decisions.md) · **Rules:** [`AGENTS.md`](AGENTS.md)

## Prerequisites

- .NET SDK 11.0 (see `global.json`)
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

### Sign in with demo data

In Development the API creates a demo clinic ("Clínica Dental Demo", branch "Sede principal") with one
user per role, the first time it starts on an empty database. Choose their password once with
User Secrets (it never goes in the code or in `appsettings`), then start the API:

```bash
dotnet user-secrets set "DevSeed:Password" "Demo1234" --project Src/Dentology/Dentology.API
```

| Email | Role | Menu |
|---|---|---|
| `admin@dentology.local` | Admin | everything except Atención |
| `dentista@dentology.local` | Dentist | Agenda, Sala de espera, Atención, Pacientes |
| `recepcion@dentology.local` | Receptionist | Agenda, Sala de espera, Pacientes, Caja |
| `asistente@dentology.local` | Assistant | Agenda, Sala de espera, Atención, Pacientes |

The demo clinic also gets two placeholder insurers and 8 demo patients (Pacientes); three of them come
with an anamnesis and medical alerts. The Agenda gets three chairs, working hours, a second dentist
(`dentista2@dentology.local`, same password) and appointments for today and the next two working days.
They are added on the next start even if the database was created before.
Sala de espera shows today's arrivals live: open it as `recepcion@` and the Agenda as `dentista@` in two
browser windows to see changes appear on both.

The password needs at least 8 characters with letters and digits. If the database already has a clinic,
nothing is seeded: delete `dentology.db` to start over.

Access tokens are signed with `Jwt:SigningKey`. In Development, if it is not set, the API generates a
random key at startup, so everyone is signed out when the API restarts. To keep sessions across restarts:

```bash
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random characters>" --project Src/Dentology/Dentology.API
```

Outside Development the API refuses to start without `Jwt:SigningKey`.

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

API contract tests (with the API running). The "signed in" requests use the demo accounts, so pass
the `DevSeed:Password` you chose:

```bash
npx newman run Tests/Postman/Dentology.postman_collection.json -e Tests/Postman/local.postman_environment.json --env-var demoPassword=Demo1234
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
