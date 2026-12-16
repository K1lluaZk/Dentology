# Work Plan — Dental Clinic Management System (.NET + Blazor WebAssembly)

> **Version:** 4.1 (Blazor WebAssembly frontend) — aligned with Mario Suero's `AGENTS.md` — December 2026
> **Project type:** **Personal** (own product) → code, comments, commits and docs in **English**; end-user UI in **Spanish**
> **Owner:** Mario Suero (sole developer) + 1 dentist advisor at a pilot clinic
> **Assumed capacity:** ~30 productive hours/week
> **Estimated duration:** MVP in production in **~4.5 months**; full system in **~14 months**
> **Total estimated effort:** **~1,810 hours** (≈ 2,170 h with a 20% buffer)
> **Backend architecture reference:** RealEase, original version, commit `98ba728`
> **Working name:** `OdontoSystem` (rename before creating the repo if you want a product name)

> **Update 2026-12-10:** product name is **Dentology**; for now it runs locally with **SQLite** and **no Azure**. Where this plan and [`decisions.md`](decisions.md) disagree, `decisions.md` wins.

---

## Table of Contents

1. [Goal](#1-goal)
2. [Decisions and assumptions](#2-decisions-and-assumptions)
3. [Project rules (from AGENTS.md)](#3-project-rules-from-agentsmd)
4. [Tech stack and library justification](#4-tech-stack-and-library-justification)
5. [Architecture](#5-architecture)
6. [Git Flow, commits and CI/CD](#6-git-flow-commits-and-cicd)
7. [Testing strategy](#7-testing-strategy)
8. [Modules and users](#8-modules-and-users)
9. [Appointment lifecycle (state machine)](#9-appointment-lifecycle-state-machine)
10. [Core clinical-financial flow](#10-core-clinical-financial-flow)
11. [Initial data model and glossary](#11-initial-data-model-and-glossary)
12. [Roles and permissions](#12-roles-and-permissions)
13. [Work plan by phase](#13-work-plan-by-phase)
14. [Effort and milestones summary](#14-effort-and-milestones-summary)
15. [Product and business strategy](#15-product-and-business-strategy)
16. [Non-functional requirements](#16-non-functional-requirements)
17. [Risks and mitigation](#17-risks-and-mitigation)
18. [Definition of Done](#18-definition-of-done)
19. [Kickoff checklist](#19-kickoff-checklist)

---

## 1. Goal

Build a multi-tenant web application for dental clinics covering the full patient cycle: **scheduling → clinical care → treatment plan → billing → follow-up**, with real-time tracking of each appointment's status from the front desk and from the dentist's chair.

**MVP success criteria:**
- The front desk schedules, confirms and checks in patients without paper.
- The dentist sees in real time who is in the waiting room and for how long.
- No appointment reaches billing without a closed clinical note.
- The day's payments match the cash register closing.

---

## 2. Decisions and assumptions

| # | Decision | Options | Plan assumption | Status |
|---|---|---|---|---|
| **D0** | Who is it for? | Client-owned / License / Own product (SaaS) | ✅ **Own SaaS product**, validated with a pilot clinic | Decided (personal project) |
| **D-Lang** | Language | Spanish / English | ✅ **English** for code, comments, commits and docs; **Spanish** for UI text (via `.resx` localization) | ✅ Decided |
| D1 | Single clinic or many? | Single / Multi-tenant | ✅ **Multi-tenant from day 1** (`ClinicId` on `BaseEntity`) | Follows from D0 |
| D2 | Multiple branches? | Yes / No | ✅ **Yes, in the data model** (`BranchId`) | Assumed |
| D3 | Tax invoicing (Dominican Republic) | NCF / e-CF (Law 32-23) | ✅ **NCF in Phase 2, designed to support e-CF**. Confirm the e-CF mandatory timeline with DGII or an accountant | To validate |
| D4 | Presentation layer | MVC (like RealEase) / React / Blazor | ✅ **Blazor WebAssembly SPA** consuming the API (React discarded) | ✅ Decided |
| D5 | Database | SQL Server / PostgreSQL | ✅ **SQL Server** (Azure SQL), same as RealEase | Assumed |
| D6 | Hosting | Azure / Vercel / VPS | ✅ **API on Azure App Service**, **Blazor WASM on Azure Static Web Apps** | Assumed |
| D7 | WhatsApp reminders | .NET (Hangfire) / n8n | ✅ **.NET**, so it is tested and versioned with the code | Assumed |
| D8 | DICOM X-rays | Images only / DICOM | ✅ **Images only (JPG/PNG)**; DICOM in backlog | Assumed |
| D9 | Backlog | Jira / GitHub Projects | ✅ **Jira** (Scrum, 2-week sprints) | Assumed |

---

## 3. Project rules (from AGENTS.md)

These rules go into the repo's `AGENTS.md` and `CLAUDE.md` on day 1:

1. **Don't break what works:** minimal, localized changes. If a change affects another module, say so in the PR before doing it.
2. **Good practices:** clear names, separated responsibilities per layer, no duplicated logic, **no secrets in code** (User Secrets / `.env.local` locally, Azure Key Vault in the cloud).
3. **Every new feature or bug fix ships with a test.** Run the full suite before closing a task.
4. **Git Flow:** `main`, `dev`, `feature/*`, `release/*`, `hotfix/*`. Never work directly on `main` or `dev`. Conventional Commits, one logical change per commit.
5. **CI/CD:** every PR runs **lint + tests + build**. No green pipeline, no merge.
6. **No new library without a written justification** (see §4.2).
7. **Architecture:** backend replicates the RealEase `98ba728` layered structure (see §5).
8. **Language:** everything in English except user-facing UI text (Spanish, through `.resx` resource files).

---

## 4. Tech stack and library justification

### 4.1 Base stack (all within your current stack)

| Layer | Technology |
|---|---|
| Runtime | **.NET 10 (LTS)**, C# |
| API | ASP.NET Core Web API + Swagger/OpenAPI |
| Frontend | **Blazor WebAssembly** (standalone SPA in C#) + component library (§4.2) |
| Real time | **SignalR** (the .NET equivalent of Socket.io) + `Microsoft.AspNetCore.SignalR.Client` in the WASM app |
| Auth | ASP.NET Core Identity + **JWT** (short-lived access token in memory, refresh token in an httpOnly cookie) + `AuthenticationStateProvider` in the client |
| Persistence | **EF Core** + **SQL Server** (Azure SQL) |
| Files | Azure Blob Storage (temporary SAS URLs) |
| Logging/monitoring | Native `ILogger` + Azure Application Insights |
| Testing | xUnit, Postman + Newman, Selenium (see §7) |
| CI/CD | GitHub Actions → Azure App Service + Azure Static Web Apps |
| Containers | Docker for local development (SQL Server, Azurite) |
| Design | Figma |
| Management | Jira (Scrum) |

### 4.2 New libraries: justification

**Backend**

| Library | Purpose | Why not hand-roll it | Rejected alternative |
|---|---|---|---|
| ~~**Stateless**~~ *(not used — Sprint 5 uses a tested transition table, see decisions.md 2026-12-12)* | Appointment state machine | Transitions and guards declared in one place, easy to test and to diagram | Manual `switch`: logic gets scattered and rules get bypassed |
| **Hangfire** (SQL Server storage) *(not added yet — No-Show is manual since Sprint 5)* | 24h reminders, automatic No-Show, low-stock alerts | Retries, persistence and dashboard built in | `BackgroundService`: you'd have to build retries and persistence |
| **QuestPDF** *(added in Sprint 7 for receipts, see decisions.md 2026-12-12)* | Quotes, receipts, prescriptions, consent forms | Code-first PDFs with consistent layout | HTML → PDF: fragile and heavy. Community license: free under USD 1M annual revenue (checked in Sprint 7) |
| **ExcelDataReader** *(added in Sprint 8, see decisions.md 2026-12-13)* | Patient import from `.xlsx`/`.xls` | Reads both Excel formats without Office; MIT | ClosedXML / OpenXML SDK: heavier, no `.xls` or much more code |
| **Moq** (tests only) | Repository mocks in Application tests | Standard with xUnit | Hand-written fakes everywhere |
| **Selenium.WebDriver** (tests only, *added in Sprint 8*) | End-to-end test of the full visit in a real browser | Standard WebDriver client, Apache-2.0 | Playwright: fine too, but the plan (§15) already chose Selenium |
| **Testcontainers** (tests only) | Real SQL Server in integration tests | Tests real migrations and queries | EF InMemory: doesn't behave like SQL Server |

**Frontend (Blazor WebAssembly)**

| Library | Purpose | Why | Rejected alternative |
|---|---|---|---|
| ~~**Syncfusion Blazor**~~ *(not used — Sprint 4 built its own day view, see decisions.md 2026-12-12)* | Multi-chair / multi-dentist calendar and general UI | Resource views (chairs), drag & drop, blocked slots: weeks of work saved; one library for all UI. *Verify Community license terms* | MudBlazor (free) has no resource scheduler; building one is too costly |
| **Microsoft.AspNetCore.SignalR.Client** | Live agenda and waiting room (`ScheduleHub`); also used by the API integration tests | Official client of the SignalR server we already run | Polling the agenda: slower than 2 s or wasteful |
| **bUnit** (tests only) | Razor component tests | Standard for Blazor; runs with xUnit | Testing components only through Selenium: slow and brittle |

**Built-in, no extra library needed:** routing (`@page`), forms and validation (`EditForm` + DataAnnotations on the shared DTOs), HTTP (`HttpClient` typed clients with a JWT `DelegatingHandler`), localization (`IStringLocalizer` + `.resx`), auth state (`AuthenticationStateProvider`). Three.js (STL viewer) is the only JS, via JS interop, justified when added in Phase 3.

> **Intentionally excluded:** MediatR, AutoMapper, FluentValidation (backend), Fluxor/state-management libraries in the client (scoped services + hub events are enough). Add only if a concrete need appears, with justification.

---

## 5. Architecture

### 5.1 Backend layers (same as RealEase)

| Project | Responsibility | References |
|---|---|---|
| `OdontoSystem.Domain` | Entities, `BaseEntity`, `IRepository<T>`, enums, **appointment state machine** | — |
| `OdontoSystem.Persistence` | `DbContext`, EF configurations, migrations | Domain |
| `OdontoSystem.Infrastructure` | `BaseRepository<T>`, `UnitOfWork`, repositories, exceptions, external services (Blob, WhatsApp, Email, PDF) | Domain, Persistence |
| `OdontoSystem.Application` | Use-case services, manual entity ↔ DTO mapping | Domain, Infrastructure, Contracts |
| `OdontoSystem.API` | REST controllers, SignalR hubs, Hangfire jobs, Swagger, CORS, JWT | Application, Infrastructure, Persistence, Domain |

The RealEase `Web` (MVC) project is **replaced by a Blazor WebAssembly client**, plus a shared contracts project:

| Project | Responsibility | References |
|---|---|---|
| `OdontoSystem.Contracts` | DTOs, request/response models, enums shared by API and client (DataAnnotations validation) | — |
| `OdontoSystem.Client` | Blazor WASM SPA: pages, components, typed API clients, SignalR hub service, `.resx` resources | Contracts |

### 5.2 Repository structure

```
OdontoSystem/
├── AGENTS.md                          # Project rules (from templates/)
├── CLAUDE.md                          # Imports @AGENTS.md
├── README.md
├── .editorconfig
├── docker-compose.yml                 # SQL Server + Azurite
├── .github/workflows/
│   ├── ci.yml                         # lint + tests + build (api + client)
│   └── deploy.yml                     # dev → QA, tag on main → Production
├── Src/OdontoSystem/
│   ├── OdontoSystem.sln
│   ├── Directory.Packages.props       # Single version per NuGet package
│   ├── OdontoSystem.Domain/
│   │   ├── Core/BaseEntity.cs         # Id, ClinicId, audit fields, IsDeleted
│   │   ├── Entities/                  # Patient.cs, Appointment.cs, ClinicalNote.cs, …
│   │   ├── Enums/                     # AppointmentStatus.cs, PaymentMethod.cs, …
│   │   ├── StateMachines/             # AppointmentStateMachine.cs (Stateless)
│   │   └── Repository/IRepository.cs
│   ├── OdontoSystem.Persistence/
│   │   ├── Context/OdontoSystemDbContext.cs
│   │   ├── Configurations/            # IEntityTypeConfiguration per entity
│   │   └── Migrations/
│   ├── OdontoSystem.Infrastructure/
│   │   ├── Core/BaseRepository.cs
│   │   ├── Core/UnitOfWork.cs
│   │   ├── Interfaces/                # IAppointmentRepository.cs, IUnitOfWork.cs, IFileStorage.cs, …
│   │   ├── Repositories/
│   │   ├── Exceptions/                # AppointmentException.cs, …
│   │   └── Services/                  # WhatsAppService.cs, EmailService.cs, BlobStorageService.cs, PdfService.cs
│   ├── OdontoSystem.Application/
│   │   ├── Interfaces/                # IAppointmentService.cs, …
│   │   ├── Services/                  # AppointmentService.cs, BillingService.cs, …
│   │   └── Mappings/                  # Manual entity ↔ DTO mapping (DTOs live in Contracts)
│   ├── OdontoSystem.API/
│   │   ├── Controllers/               # AppointmentsController.cs, …
│   │   ├── Hubs/                      # ScheduleHub.cs (SignalR)
│   │   ├── Jobs/                      # AppointmentReminderJob.cs, NoShowJob.cs
│   │   ├── Middleware/                # Global error handling (ProblemDetails)
│   │   └── Program.cs
│   ├── OdontoSystem.Contracts/
│   │   └── Dtos/                      # Appointment/AppointmentDto.cs, Patient/PatientDto.cs, …
│   └── OdontoSystem.Client/           # Blazor WebAssembly SPA
│       ├── Program.cs                 # HttpClient, auth, localization, hub service
│       ├── Layout/                    # MainLayout.razor, NavMenu.razor
│       ├── Features/                  # One folder per module
│       │   ├── Appointments/          # Pages/, Components/, AppointmentsApiClient.cs
│       │   ├── Patients/
│       │   ├── ClinicalRecords/       # Clinical notes, Odontogram.razor, Periodontogram.razor
│       │   ├── TreatmentPlans/
│       │   ├── Imaging/
│       │   ├── Billing/
│       │   └── Inventory/
│       ├── Shared/
│       │   ├── Components/            # Reusable Razor components
│       │   ├── Auth/                  # JwtAuthenticationStateProvider.cs, AuthHandler.cs
│       │   └── Realtime/              # ScheduleHubService.cs
│       ├── Resources/                 # SharedResource.es.resx (all Spanish UI text)
│       └── wwwroot/                   # index.html, css, js/stlViewer.js (Phase 3)
└── Tests/
    ├── OdontoSystem.Domain.Tests/
    ├── OdontoSystem.Application.Tests/
    ├── OdontoSystem.API.IntegrationTests/
    ├── OdontoSystem.Client.Tests/     # bUnit
    ├── OdontoSystem.E2E/              # Selenium
    └── Postman/                       # Collection + environments for Newman
```

### 5.3 What is replicated from RealEase and what is fixed

Replicated: **layer structure, folders and patterns** (BaseEntity, IRepository, BaseRepository, UnitOfWork, Services, per-entity Dtos, per-entity exceptions). Fixed: details of the reference commit that conflict with `AGENTS.md` rules:

| In RealEase `98ba728` | In OdontoSystem | Why |
|---|---|---|
| Services receive **concrete** repositories (`VisitRepository`) and `UnitOfWork` without an interface | Inject **interfaces** (`IAppointmentRepository`, `IUnitOfWork`) | Without interfaces, the unit tests required by rule 3 can't be written |
| Repositories call `SaveChangesAsync()` themselves | Only `UnitOfWork.CompleteAsync()` saves | Prevents half-done transactions (critical in Billing) |
| `catch { return 0; }` in services | Domain exceptions + global middleware with ProblemDetails + logging | Errors are not silently swallowed |
| Mixed EF Core versions (8.x and 9.x), unused packages (Umbraco, 51Degrees) | One version, pinned in `Directory.Packages.props` | Reproducible builds |
| `Infraestructure` folder vs `Infrastructure` project name | Folder = project name | Consistency |
| Routes like `GetVisits`, `AddVisit` | REST routes: `GET /api/appointments`, `POST /api/appointments/{id}/check-in` | Standard REST conventions |
| Spanish identifiers and messages | English code; Spanish only in `.resx` files | Personal project language rule |
| `Dtos/` inside Application | DTOs in `OdontoSystem.Contracts` | The WASM client can't reference Application (it depends on EF Core); Contracts is shared by API and Client |
| MVC `Web` project | Blazor WASM `Client` project | SPA chosen (D4) |

### 5.4 Cross-cutting rules

- **Multi-tenant:** `BaseEntity.ClinicId` + EF Core global query filter; tenant resolved from the JWT.
- **Audit:** EF Core interceptor fills `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt` and writes `AuditLog` for clinical and financial entities.
- **Soft delete:** `IsDeleted` + global filter. Nothing clinical or financial is physically deleted.
- **Dates in UTC** in the database; displayed in the branch's time zone (America/Santo_Domingo by default).
- **Real time:** the API publishes events to `ScheduleHub` per branch; the client's `ScheduleHubService` raises C# events and the affected components reload their data and re-render.

---

## 6. Git Flow, commits and CI/CD

### 6.1 Branches

| Branch | Purpose | Deploys to |
|---|---|---|
| `main` | Production. Only receives merges from `release/*` and `hotfix/*` | **Production** (on tag) |
| `dev` | Integration. Receives PRs from `feature/*` | **QA** |
| `feature/<jira-id>-<description>` | One user story. E.g. `feature/ODO-23-appointment-state-machine` | — |
| `release/x.y.0` | Stabilization at the end of each phase | QA (final validation) |
| `hotfix/x.y.z` | Urgent fix from `main`; merged into `main` **and** `dev` | Production |

**Per story:** `dev` → `feature/*` → PR to `dev` (green CI + self-review checklist) → merge → auto-deploy to QA → demo.
**Per phase:** `dev` → `release/x.y.0` → fixes → merge to `main` + tag `vX.Y.0` → merge back to `dev`.

### 6.2 Conventional Commits (one logical change per commit)

```
feat(appointments): add check-in transition to waiting room
fix(billing): correct balance when payment exceeds charge
test(appointments): cover invalid state machine transitions
refactor(patients): extract national ID validation to service
feat(client): add waiting room screen with live timers
chore(ci): add dotnet format to pipeline
docs: document docker-compose setup in README
```

### 6.3 Pipelines

**`ci.yml`** (every PR and push to `dev`, `release/*`, `main`), two parallel jobs:

| Job | Lint | Build | Tests |
|---|---|---|---|
| **api** | `dotnet format --verify-no-changes` | `dotnet build -c Release` (warnings as errors in Domain/Application) | xUnit unit + integration (Testcontainers) + coverage; then **Newman** against the API started in the pipeline |
| **client** | `dotnet format --verify-no-changes` | `dotnet publish` of the WASM project (trimmed, compressed) | bUnit component tests + coverage |

**`deploy.yml`:**
- Push to `dev` → API to App Service (QA slot) + migrations + Newman smoke test; SPA to Static Web Apps (QA environment)
- Tag `v*` on `main` → Production with manual approval + migrations + smoke test
- Selenium E2E runs nightly against QA (does not block PRs, to keep CI fast)

**Branch protection:** no direct pushes to `main` or `dev`; PR with green CI required.

---

## 7. Testing strategy

**Rule:** every new feature or bug fix ships with a test.

| Level | Tool | Covers | Project |
|---|---|---|---|
| Unit — Domain | xUnit | State machine (every valid and invalid transition), balance calculation, plan progress, odontogram rules | `Domain.Tests` |
| Unit — Application | xUnit + Moq | Services: validation, orchestration, exceptions | `Application.Tests` |
| Integration | xUnit + `WebApplicationFactory` + Testcontainers (SQL Server) | Endpoints, migrations, tenant filters, permissions, billing transactions | `API.IntegrationTests` |
| API contract | **Postman + Newman** | One collection per module, happy and error paths | `Tests/Postman` |
| Frontend | **bUnit** + xUnit | Forms, odontogram component, state-dependent UI | `Client.Tests` |
| E2E | **Selenium** | Critical flows only: schedule → check-in → treatment → payment; cash closing | `E2E` |

**Coverage targets:** Domain ≥ 90%, Application ≥ 80%, client features ≥ 70%.
**Mandatory security test per endpoint:** a user from another clinic or without permission gets 403/404.

> Tests add ~15% to each story. This is already included in §13 hours.

---

## 8. Modules and users

| Module | Main features | Key users |
|---|---|---|
| Scheduling & Front Desk | Multi-chair/dentist calendar, blocked slots, appointment statuses, waitlist, reminders (WhatsApp/Email) | Receptionist, Assistant |
| Clinical Records (EHR) | Medical history with alerts, interactive odontogram, periodontogram, clinical note per visit | Dentist |
| Treatment Plans & Quotes | Phased quotes, patient approval, digital consent signature, progress (%) | Dentist, Receptionist |
| Imaging & Files | X-rays, intraoral photos, 3D models (STL), PDF prescriptions | Dentist, Assistant |
| Billing & Cash Register | Partial payments, balances, ARS/insurance (coverage and authorizations), NCF, daily cash closing | Receptionist, Admin |
| Inventory & Sterilization | Supplies, minimum stock, autoclave cycle traceability | Assistant, Admin |

---

## 9. Appointment lifecycle (state machine)

### 9.1 States

| `AppointmentStatus` | UI label (es) | Meaning | System effect |
|---|---|---|---|
| `Scheduled` | Agendada | Created on the calendar | Schedules the 24h reminder |
| `Confirmed` | Confirmada | Patient replied to the reminder | Visual indicator on the calendar |
| `InWaitingRoom` | En Sala de Espera | Patient checked in | **Starts the wait timer**; real-time notice to the dentist |
| `InTreatment` | En Atención | Dentist opened the record and started | Stops wait timer, starts chair timer; shows medical alerts banner |
| `PendingPayment` | Finalizada / Por Cobrar | Clinical note closed, procedures sent to billing | Creates charges on the patient account; appears in the billing queue |
| `Completed` | Completada | Payment or partial payment recorded | Recalculates plan progress; alert if active plan has no next appointment |
| `Cancelled` | Cancelada | Cancelled by patient or clinic | Frees the slot; suggests waitlist |
| `NoShow` | No Asistió | Patient didn't arrive | Counts in the patient's no-show history |

### 9.2 Allowed transitions

| From | To | Trigger / Who |
|---|---|---|
| Scheduled | Confirmed | Patient WhatsApp reply, or receptionist manually |
| Scheduled, Confirmed | InWaitingRoom | Receptionist (check-in) |
| InWaitingRoom | InTreatment | Dentist opens the record |
| InTreatment | PendingPayment | Dentist closes the clinical note (requires ≥ 1 procedure or "no charge") |
| PendingPayment | Completed | Cashier records payment, partial payment or authorized "charge to account" |
| Scheduled, Confirmed | Cancelled | Receptionist or patient (**reason required**) |
| Scheduled, Confirmed | NoShow | Automatic (Hangfire) after X configurable minutes, or manual |
| Cancelled, NoShow | — | Final states. Rescheduling = new appointment linked to the original |

### 9.3 Business rules

- **`Confirmed` is optional**: `Scheduled` → `InWaitingRoom` is allowed.
- **`Completed` does not require a next appointment.** If there is an active plan without a future appointment, a **follow-up alert** is created instead of blocking.
- **`Completed` accepts partial payments**: the balance stays on the patient account.
- Every transition is stored in `AppointmentStatusHistory` (from, to, user, timestamp, comment).
- The state machine lives in `Domain/StateMachines/AppointmentStateMachine.cs`, with one test per transition.
- Every status change is broadcast through `ScheduleHub` to all screens in the branch.

---

## 10. Core clinical-financial flow

```
1. Odontogram (diagnosis per tooth/surface, FDI notation)
        ↓
2. Treatment Plan (items per tooth/surface, grouped in phases, priced)
        ↓
3. Quote → patient approval → signed informed consent
        ↓
4. Appointment: dentist marks which plan items were done + writes the clinical note
        ↓
5. Clinical note closed → charges in Billing (insurance share + patient share)
        ↓
6. Payment / partial payment → appointment Completed → plan progress (%) recalculated
```

- **Odontogram:** FDI notation (11–48 permanent, 51–85 primary), 5 surfaces per tooth, SVG Razor component. Finding (red) vs. completed (blue). **Versioned**: never overwritten.
- **ARS (Dominican health insurers):** procedure code, coverage per insurer, authorization number, insurer/patient split; supports *"authorization pending"*.
- **Digital consent:** signature image + timestamp + user + IP + **SHA-256 hash of the generated PDF**.
- **Sterilization:** kit → batch → autoclave cycle → appointment where it was used.

---

## 11. Initial data model and glossary

All entities inherit from `BaseEntity` (`Id`, `ClinicId`, audit fields, `IsDeleted`).

| Module | Entities |
|---|---|
| Identity | `Clinic`, `Branch`, `User`, `Role`, `Permission`, `RolePermission` |
| Patients | `Patient`, `MedicalHistory`, `MedicalAlert`, `EmergencyContact`, `PatientInsurance` |
| Scheduling | `Dentist`, `Chair`, `DentistSchedule`, `BlockedSlot`, `Appointment`, `AppointmentStatusHistory`, `WaitlistEntry`, `Reminder` |
| Clinical records | `ClinicalNote`, `Odontogram`, `OdontogramVersion`, `ToothSurfaceState`, `Periodontogram`, `PeriodontalMeasurement` |
| Treatment | `Procedure`, `TreatmentPlan`, `TreatmentPhase`, `TreatmentPlanItem`, `Quote`, `ConsentTemplate`, `Consent` |
| Imaging | `FileAsset`, `Prescription`, `PrescriptionItem` |
| Billing | `InsuranceProvider`, `InsuranceCoverage`, `InsuranceAuthorization`, `Charge`, `Payment`, `PatientAccount`, `Invoice`, `FiscalSequence`, `CashClosing` |
| Inventory | `Supply`, `SupplyCategory`, `InventoryMovement`, `Supplier`, `AutoclaveCycle`, `SterilizationKit`, `KitUsage` |
| Cross-cutting | `AuditLog` |

### Glossary (Spanish domain term → code name)

| Spanish (UI / business) | Code |
|---|---|
| Cita | `Appointment` |
| Sillón | `Chair` |
| Sucursal | `Branch` |
| Anamnesis | `MedicalHistory` |
| Evolución | `ClinicalNote` |
| Odontograma / Periodontograma | `Odontogram` / `Periodontogram` |
| Plan de tratamiento / Presupuesto | `TreatmentPlan` / `Quote` |
| Consentimiento informado | `Consent` |
| Abono | `Payment` (partial) |
| Saldo / Cuenta del paciente | `Balance` / `PatientAccount` |
| ARS | `InsuranceProvider` |
| Autorización de ARS | `InsuranceAuthorization` |
| NCF / Secuencia de NCF | `FiscalReceiptNumber` / `FiscalSequence` |
| Corte de caja | `CashClosing` |
| Insumo | `Supply` |
| Ciclo de autoclave | `AutoclaveCycle` |
| Lista de espera | `WaitlistEntry` |
| Cédula | `NationalId` |

---

## 12. Roles and permissions

| Permission / Action | Admin | Dentist | Receptionist | Assistant |
|---|:-:|:-:|:-:|:-:|
| View / manage schedule | ✔ | ✔ (own) | ✔ | ✔ |
| Check-in / change appointment status | ✔ | ✔ | ✔ | ✔ |
| View clinical notes and odontogram | ✔ | ✔ | ✖ | Read-only |
| Edit clinical note / odontogram | ✔ | ✔ | ✖ | ✖ |
| Create treatment plan | ✔ | ✔ | ✖ | ✖ |
| Present quote / sign consent | ✔ | ✔ | ✔ | ✖ |
| Upload images | ✔ | ✔ | ✖ | ✔ |
| Record payments | ✔ | ✖ | ✔ | ✖ |
| Void payments / invoices | ✔ | ✖ | ✖ | ✖ |
| Cash closing | ✔ | ✖ | ✔ | ✖ |
| Inventory and sterilization | ✔ | ✖ | ✖ | ✔ |
| Settings and reports | ✔ | Partial | ✖ | ✖ |

> 2026-12-13 (owner decision): the Admin holds **every** permission. Users and roles are managed in the admin console
> (`/administracion`). See `docs/decisions.md` "Admin console".

---

## 13. Work plan by phase

> 2-week Scrum sprints (~60 h) in Jira, with a demo to the pilot clinic at the end of each.
> Hours **include tests** (§7) and both backend and frontend work.

### Phase 0 — Setup (Weeks 1–2 · ~70 h)

| Task | Hours | Deliverable |
|---|:-:|---|
| Close remaining decisions (D2, D3, D5–D9) | 3 | Decision log in the repo (`docs/decisions.md`) |
| Observe one morning at the pilot clinic (front desk, chair, cashier) | 6 | Process notes + current paper forms |
| **Figma** wireframes: calendar, waiting room, clinical note, billing | 12 | Wireframes validated by the dentist |
| Backend solution with RealEase structure (§5.2), `Directory.Packages.props`, `.editorconfig` | 8 | Solution builds |
| Blazor WASM scaffold: Contracts project, Syncfusion, layout, `.resx` localization, auth state provider, bUnit project | 8 | Client runs and shows the layout |
| `AGENTS.md` + `CLAUDE.md` for the project; README | 3 | Agent-ready repo |
| Protected `main`/`dev`; `ci.yml` (api + client jobs) | 8 | Green pipeline on a test PR |
| Azure: App Service (QA/Prod), Static Web Apps, Azure SQL, Blob, Key Vault, App Insights; `deploy.yml` | 14 | QA URL deployed from `dev` |
| `docker-compose` (SQL Server + Azurite) | 4 | Local environment in one command |
| Jira backlog (epics per module, Phase 1 stories) | 4 | Prioritized backlog |

---

### Phase 1 — MVP: daily operations (Weeks 3–18 · ~500 h)

**Goal:** the clinic runs its full day without paper, **including basic billing**.

| Sprint | Weeks | Scope | Hours | Acceptance criteria |
|---|:-:|---|:-:|---|
| **1** | 3–4 | Core: `BaseEntity`, `BaseRepository`, `UnitOfWork`, multi-tenant, audit, soft delete, error middleware, Identity + JWT + refresh, roles/permissions, clinic and branch admin; SPA login + auth guard | 70 | Integration tests for tenant filter and 403s; changes logged in AuditLog; login/logout working in the SPA |
| **2** | 5–6 | Patients: create, search, insurance | 55 | Search by name, national ID or phone; no duplicate national IDs (test) |
| **3** | 7–8 | Medical history + **medical alerts**; Patients Postman collection | 55 | Red alerts banner; Newman green in CI |
| **4** | 9–10 | Scheduling I: dentists, chairs, schedules, blocked slots, multi-chair Scheduler, create/move/cancel | 65 | No double-booking (domain tests); drag & drop rescheduling |
| **5** | 11–12 | Scheduling II: **`AppointmentStateMachine`** + history + **`ScheduleHub`** + waiting room screen with timers | 65 | One test per transition; front-desk change visible on dentist screen in < 2 s |
| **6** | 13–14 | Simple procedure catalog + **clinical note per appointment** + close → PendingPayment | 60 | No PendingPayment without a closed note; corrections only as addenda |
| **7** | 15–16 | **Basic billing**: charges, payments, partial payments, patient balance, PDF receipt, simple daily closing | 65 | Balance and partial-payment tests; closing matches payments |
| **8** | 17–18 | `release/0.9.0`: Selenium E2E of the full flow, fixes, patient import from Excel/CSV, staff training | 65 | E2E green; schedule → check-in → treatment → payment verified at the clinic |

**🏁 Milestone 1 — Pilot in production** (week 18, ~4.5 months) · tag `v0.9.0`

---

### Phase 2 — Full clinical cycle (Weeks 19–36 · ~550 h)

| Sprint | Weeks | Scope | Hours | Acceptance criteria |
|---|:-:|---|:-:|---|
| **9** | 19–20 | Full procedure catalog (per tooth or surface, per-branch prices) + pilot feedback | 60 | Price changes don't alter approved plans (test) |
| **10–11** | 21–24 | **Interactive odontogram** (SVG Razor component, FDI, permanent and primary, 5 surfaces, findings, versioning, PDF) | 130 | Usable on tablet; view odontogram as of any date; component tests |
| **12** | 25–26 | Treatment plan: items from odontogram, phases, PDF quote, full or partial approval | 65 | Odontogram item → plan item in one click |
| **13** | 27–28 | Appointment ↔ plan link: completed items in the clinical note, automatic progress (%) | 60 | Progress recalculated when the note closes (tests) |
| **14–15** | 29–32 | **NCF invoicing** (sequences, receipt types), voids with permission, formal **cash closing** per cashier | 130 | Closing balances; void requires permission and reason; NCF sequence tests (no gaps, no duplicates) |
| **16** | 33–36 | `release/1.0.0`: stabilization, extended E2E, deploy | 105 | No open critical bugs |

**🏁 Milestone 2 — Version 1.0** (week 36, ~8.5 months) · tag `v1.0.0`

---

### Phase 3 — Automation and files (Weeks 37–46 · ~310 h)

| Sprint | Weeks | Scope | Hours | Acceptance criteria |
|---|:-:|---|:-:|---|
| **17** | 37–38 | **Reminders**: Hangfire + WhatsApp Cloud API (Meta templates) + email; auto-confirmation; automatic No-Show | 65 | "Confirmo" reply changes the status; jobs tested with a fake clock |
| **18** | 39–40 | Waitlist + follow-up alerts (active plan without appointment) | 55 | On cancellation, compatible candidates are shown |
| **19** | 41–42 | **Digital consent**: templates, tablet signature, hashed PDF | 65 | Signed PDF tamper-evident (hash verification test) |
| **20** | 43–46 | **Imaging**: Blob upload, gallery per patient/appointment, image viewer, STL viewer (Three.js via JS interop, *justify when added*), PDF prescriptions + `release/1.5.0` | 125 | 50 MB uploads without blocking the UI; SAS-URL access |

**🏁 Milestone 3 — Version 1.5** (~11 months) · tag `v1.5.0`

---

### Phase 4 — Advanced management (Weeks 47–59 · ~380 h)

| Sprint | Weeks | Scope | Hours | Acceptance criteria |
|---|:-:|---|:-:|---|
| **21** | 47–49 | **Full ARS support**: coverage, authorizations (incl. pending), insurer/patient split, claims report per insurer | 95 | Invoice separates insurer and patient amounts (tests) |
| **22** | 50–51 | **Periodontogram** (6 sites per tooth, bleeding, mobility, furcation, comparison) | 65 | Compare two dates |
| **23** | 52–54 | **Inventory and sterilization**: supplies, movements, minimum stock, autoclave, kits ↔ appointments | 95 | Low-stock alert (job); exposed patients per cycle query |
| **24** | 55–59 | **Reports and dashboard** (production per dentist, chair occupancy, no-shows, wait times, receivables) + `release/2.0.0` | 125 | Dashboard filterable by date and branch |

**🏁 Milestone 4 — Version 2.0** (~14 months) · tag `v2.0.0`

---

### Future backlog

- **SaaS self-service:** clinic sign-up, onboarding wizard, subscription billing
- **e-CF** electronic invoicing with DGII (move earlier if it becomes mandatory for pilot clinics)
- DICOM viewer
- Patient portal and online booking
- **Flutter mobile app** (following the Tasky structure) consuming the same API
- Clinic automations with **n8n** or Power Automate (email reports, satisfaction surveys)
- AI assistant to draft clinical notes or summarize patient history
- Automatic supply consumption per procedure; dental lab integration

---

## 14. Effort and milestones summary

| Phase | Weeks | Hours | With buffer (+20%) | Milestone | Tag |
|---|:-:|:-:|:-:|---|---|
| 0 — Setup | 1–2 | 70 | 84 | Repo, CI/CD, Azure, wireframes | — |
| 1 — MVP | 3–18 | 500 | 600 | **Pilot in production (~4.5 months)** | `v0.9.0` |
| 2 — Clinical cycle | 19–36 | 550 | 660 | **v1.0 (~8.5 months)** | `v1.0.0` |
| 3 — Automation | 37–46 | 310 | 372 | v1.5 (~11 months) | `v1.5.0` |
| 4 — Advanced | 47–59 | 380 | 456 | v2.0 (~14 months) | `v2.0.0` |
| **Total** | **59** | **~1,810 h** | **~2,170 h** | | |

> At part time (~15 h/week), durations double.

---

## 15. Product and business strategy

Since this is your own product, the pilot clinic is a **design partner**, not a client paying for custom development.

### 15.1 Pilot clinic agreement

- Free or discounted use during the pilot in exchange for **feedback, demo time every 2 weeks and real data to validate flows**.
- You keep **full ownership** of the code; the clinic gets a usage license.
- Agreed price after the pilot (e.g. discounted monthly fee for the first year).
- **Data processing agreement:** the clinic is the data controller; you are the processor. Backups, confidentiality and what happens to the data if they leave (export).

### 15.2 Monetization (to validate during Phase 2)

| Model | Notes |
|---|---|
| **Monthly subscription per clinic** | Main model; tiers by number of dentists or chairs |
| Add-on modules | WhatsApp reminders, ARS, inventory as optional paid modules |
| Onboarding / migration fee | One-time fee to import patients and configure the clinic |

### 15.3 Validation milestones

- **After v0.9 (pilot):** is the front desk actually using it every day?
- **After v1.0:** would the pilot clinic pay? Do 2–3 more clinics want a demo?
- **Before Phase 4:** prioritize by what paying clinics ask for, not by the original list.

> Have a lawyer review the pilot agreement, terms of service and data processing terms, especially for health data.

---

## 16. Non-functional requirements

| Area | Requirement |
|---|---|
| Security | HTTPS, short-lived JWT + refresh token in httpOnly cookie, 2FA for admins, account lockout, secrets in Key Vault, CORS restricted to the SPA domain |
| Privacy | Compliance with **Law 172-13** (Dominican personal data protection); EHR access logged in audit |
| Tenant isolation | Global query filters + integration tests ensuring no cross-clinic data access |
| Clinical integrity | EHR is never deleted; corrections via addenda or voids with reason |
| Backups | Azure SQL point-in-time restore + **restore tested monthly** |
| Performance | Calendar loads in < 2 s; status changes propagated in < 2 s; WASM first load < 5 s on the clinic's connection (trimming, Brotli, lazy-loaded assemblies) |
| Usability | Responsive; odontogram and signature work on tablets; Spanish UI |
| Observability | Application Insights with email alerts on critical errors |
| Deployments | Migrations tested on QA before Production; Production only from a tag on `main` |

---

## 17. Risks and mitigation

| Risk | Prob. | Impact | Mitigation |
|---|:-:|:-:|---|
| **Sole developer** (illness, internship, other work) | Medium | High | Documented repo, `AGENTS.md`, reproducible infra, realistic buffers |
| Scope creep | High | High | Phase scope fixed; new ideas go to the backlog |
| Odontogram harder than expected | High | High | Figma prototype in Phase 0; validate with the dentist before building |
| Pilot clinic loses interest | Medium | High | Deliver real value early (MVP includes billing); biweekly demos |
| Tax rules change (e-CF) | Medium | High | `IFiscalProvider` abstraction in Infrastructure |
| WhatsApp template approval delays | Medium | Medium | Start Meta registration during Phase 1; email fallback |
| ARS rules differ by insurer | High | Medium | Start with the pilot clinic's 2–3 main insurers |
| Blazor WASM first load is heavy on slow clinic internet | Medium | Medium | Trimming, Brotli compression, lazy-loaded assemblies per module, loading screen; measure in Phase 0 |
| "Test everything" slows progress | Medium | Medium | Already in estimates; prioritize domain and integration tests over UI |
| Syncfusion / QuestPDF license terms stop applying | Low | Medium | Verify at kickoff; wrap Syncfusion components in own Razor components so they can be swapped |
| Data loss | Low | Critical | Point-in-time restore + tested restores |

---

## 18. Definition of Done

A user story is **done** when:

- [ ] Built on `feature/<jira-id>-...` and merged into `dev` via PR
- [ ] Commits follow Conventional Commits (one logical change each), in English
- [ ] **Has tests** (unit and/or integration; bUnit tests if it touches the client) and **the full suite passes**
- [ ] CI is green: lint + tests + build for api and client (+ Newman if the API changed)
- [ ] Respects permissions and tenant isolation (with an unauthorized-access test)
- [ ] No secrets in code; UI text lives in `.resx` resources
- [ ] Doesn't break other modules; cross-module impact explained in the PR
- [ ] Deployed to QA and shown in the demo
- [ ] Docs updated (README, Postman collection, release notes)

---

## 19. Kickoff checklist

- [ ] Pick the product name and rename `OdontoSystem` if needed
- [ ] Close decisions D2, D3, D5–D9
- [ ] Find the pilot clinic and sign the pilot agreement
- [ ] Collect current clinic forms (medical history, consents, quotes, receipts)
- [ ] Get the real procedure list and prices
- [ ] Export existing patients for migration
- [ ] Identify the pilot clinic's 2–3 main ARS
- [ ] Start WhatsApp Business registration (verified Meta Business account)
- [ ] Check NCF/e-CF requirements with an accountant
- [ ] Verify Syncfusion and QuestPDF Community license terms
- [ ] Create the Azure subscription, Jira project and repo from `templates/`
