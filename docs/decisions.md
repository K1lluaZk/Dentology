# Decision log

Decisions from the work plan (§2) plus anything decided while building. Newest last.

| # | Decision | Choice | Status | Date |
|---|---|---|---|---|
| D0 | Who is it for | Own SaaS product, validated with a pilot clinic | Decided | 2026-12 |
| D-Lang | Language | English code/docs; Spanish UI via `.resx` | Decided | 2026-12 |
| D-Name | Product name | **Dentology** (repo name), replaces the working name `OdontoSystem` | Decided | 2026-12-09 |
| D1 | Single or multi-tenant | Multi-tenant from day 1 (`ClinicId` on `BaseEntity`) | Decided | 2026-12 |
| D2 | Multiple branches | Yes, in the data model (`BranchId`) | **Open** | |
| D3 | Tax invoicing | NCF in Phase 2, designed for e-CF (Law 32-23). Confirm timeline with DGII/accountant | **Open** | |
| D4 | Presentation layer | Blazor WebAssembly SPA | Decided | 2026-12 |
| D5 | Database | SQL Server (Azure SQL) | **Open** | |
| D6 | Hosting | API on Azure App Service, SPA on Azure Static Web Apps | **Open** | |
| D7 | WhatsApp reminders | .NET (Hangfire) | **Open** | |
| D8 | X-rays | Images only (JPG/PNG); DICOM in backlog | **Open** | |
| D9 | Backlog tool | Jira (Scrum, 2-week sprints) | **Open** | |

## Phase 0 implementation notes

- **Central package management and shared build settings at the repo root** (`Directory.Packages.props`, `Directory.Build.props`), not under `Src/Dentology/` as drawn in work plan §5.2. Reason: `Tests/` sits outside `Src/`, so props files there would not apply to the test projects.
- **Syncfusion Blazor not added yet.** It needs a license key and the Community license terms are still unverified (kickoff checklist). Add it when the first Scheduler story starts, registering the key from configuration, never from code.
- **`Dentology.Application.Tests`** exists but has no tests until Sprint 1 adds the first service.
- **`Dentology.E2E` (Selenium)** not created yet. It arrives with the first end-to-end flow (Sprint 8), running nightly against QA.
- **`deploy.yml` not created yet.** It needs the Azure resources (App Service, Static Web Apps, Azure SQL, Key Vault); add it once they exist.
- **Analyzers:** `AnalysisLevel=latest-recommended`, warnings as errors in Domain and Application. `CA1707` (underscores in test names) is off for `Tests/`; `CA1716` is off because `Shared` is the folder name in the plan.
