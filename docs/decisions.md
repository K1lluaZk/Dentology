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
| D5 | Database | **SQLite** for now (EF Core, file `dentology.db`). Revisit SQL Server/PostgreSQL before going to production | Decided | 2026-12-10 |
| D6 | Hosting | **Local only for now, no Azure or other cloud services.** Revisit before the pilot goes live | Decided | 2026-12-10 |
| D7 | WhatsApp reminders | .NET (Hangfire) | **Open** | |
| D8 | X-rays | Images only (JPG/PNG); DICOM in backlog | **Open** | |
| D9 | Backlog tool | Jira (Scrum, 2-week sprints) | **Open** | |

## Phase 0 implementation notes

- **Central package management and shared build settings at the repo root** (`Directory.Packages.props`, `Directory.Build.props`), not under `Src/Dentology/` as drawn in work plan §5.2. Reason: `Tests/` sits outside `Src/`, so props files there would not apply to the test projects.
- **Syncfusion Blazor not added yet.** It needs a license key and the Community license terms are still unverified (kickoff checklist). Add it when the first Scheduler story starts, registering the key from configuration, never from code.
- **`Dentology.Application.Tests`** exists but has no tests until Sprint 1 adds the first service.
- **`Dentology.E2E.Tests` (Selenium)** created in Sprint 8; it runs nightly and on demand (`e2e.yml`), not on every PR.
- **`deploy.yml` not created.** No hosting yet (D6).
- **Analyzers:** `AnalysisLevel=latest-recommended`, warnings as errors in Domain and Application. `CA1707` (underscores in test names) is off for `Tests/`; `CA1716` is off because `Shared` is the folder name in the plan.

## 2026-12-10 — Local-only setup with SQLite

- Personal project: everything runs on the developer machine for now. No Azure (App Service, Static Web Apps, Azure SQL, Blob Storage, Key Vault, Application Insights).
- `docker-compose.yml` (SQL Server + Azurite) removed: SQLite needs no server.
- **New library: `Microsoft.EntityFrameworkCore.Sqlite`.** EF Core was already planned (§4.1); this is only the provider for D5. `Microsoft.EntityFrameworkCore.Design` is added to the API for `dotnet ef migrations`.
- **New library: `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`.** Adds the database to `/health` with one line instead of a hand-written check.
- **Integration tests use SQLite in memory** instead of Testcontainers + SQL Server: same engine as the app, no Docker needed.
- SQLite does not store `DateTime.Kind`, so the `DbContext` marks every `DateTime` read back from the database as UTC.
- Files (Phase 3 imaging) will go to local disk behind `IFileStorage` until a cloud store is chosen.

## 2026-12-10 — Move from .NET 10 to .NET 11

- **Runtime: .NET 11** (`net11.0`, SDK pinned in `global.json` to 11.0.1xx). Reason: the development machine only has the .NET 11 SDK.
- Trade-off: .NET 11 is an STS release (shorter support than the .NET 10 LTS chosen in work plan §4.1). Upgrade to .NET 12 (LTS) when it ships.
- All Microsoft packages move to 11.0.1 (ASP.NET Core, EF Core, `dotnet-ef`). Test libraries are unchanged.

## 2026-12-10 — Phase 1 screen review (Agenda, Waiting room, Treatment)

Decided while reviewing the first designs. Design canvas: https://claude.ai/artifact/MBd8vvxBfRsd5jnDeqRdue

- **Product name stays Dentology** (the first mock-ups said "Nexo Dental").
- **Walk-in patients (no prior appointment).** "Register arrival" → "No prior appointment" creates an `Appointment` on the spot (start = arrival time, reason entered at the front desk, dentist optional) and moves it straight to `InWaitingRoom`. The appointment records that it was a walk-in. No new status: the rest of the state machine (§9) is unchanged.
- **Chair is optional until treatment starts.** An appointment may have no `ChairId` while `Scheduled`, `Confirmed` or `InWaitingRoom` (walk-ins get one later with "Assign chair"). `InWaitingRoom → InTreatment` requires a chair.
- **UI labels for every status** (Spanish, in `.resx`), each with its own colour and always shown with text, never colour alone:

  | Status | Label |
  |---|---|
  | `Scheduled` | Agendada |
  | `Confirmed` | Confirmada |
  | `InWaitingRoom` | En sala de espera |
  | `InTreatment` | En atención |
  | `PendingPayment` | Por cobrar |
  | `Completed` | Completada |
  | `Cancelled` | Cancelada |
  | `NoShow` | No asistió |
  | (blocked slot, not a status) | Bloqueado |

- **Actions offered per status** (appointment panel): Scheduled → Confirm, Register arrival, Move, Cancel, No-show · Confirmed → Register arrival, Move, Cancel, No-show · InWaitingRoom → Start treatment · InTreatment → (dentist closes the note) · PendingPayment → Record payment · Completed, Cancelled, NoShow → Reschedule (new appointment linked to the original). Cancel and No-show ask for a reason.
- **Menu by role** follows §12: the Receptionist menu has no "Atención" (clinical notes); the Dentist menu has no "Caja".
- **Clinical note uses plain text fields**, Reason / Findings / Treatment done, not a rich-text editor (no extra library; easier to print and audit).
- **Closing the note** requires at least one procedure or the "No charge" box (§9.2). Procedures can be removed while the note is a draft.
- **Leaving the treatment screen** ("Salir sin cerrar") keeps the appointment `InTreatment` and saves the draft; it does not go back to the waiting room.
- **Addenda** become available only after the note is closed.

### Login, patients and cash register screens

- **Login:** email + password, "keep me signed in" (keeps the refresh-token cookie), forgot password. After repeated failures the account locks for a while; the screen says how many attempts remain. Starting values: **5 attempts, 15-minute lockout** (ASP.NET Core Identity defaults), to confirm.
- **Patient list:** one search box for name, national ID or phone; quick filters "with balance due" and "with medical alerts"; patients with active alerts are marked in the list.
- **Medical history (anamnesis) is versioned:** editing creates a new version and keeps the old ones. Medical alerts have a severity (Severe / Caution) and are deactivated with a reason, never deleted.
- **Record payment:** the cashier selects which pending charges the payment covers; the amount may be lower than the total (partial payment). The appointment then moves to `Completed` and the rest stays as balance on the patient account (§9.3). Card and transfer payments ask for an approval/reference number.
- **Cash closing per shift:** expected cash = **opening float** + cash payments; the cashier enters the counted cash and the difference is shown. A note is required when the difference is not zero. After closing, no more payments can be recorded in that shift.

## 2026-12-10 — Client app shell

- **Bootstrap removed** from the Blazor client (it came with the project template, ~8 MB in `wwwroot/lib`). The app uses its own small stylesheet with the design tokens of the Phase 1 canvas (`wwwroot/css/app.css` + scoped `.razor.css`). Smaller first load (§16) and no unused framework.
- **Role names** live in `Dentology.Contracts.Auth.Roles` (Admin, Dentist, Receptionist, Assistant), shared by the API and the client.
- **Side menu by role** (`Layout/NavigationItems.cs`): Treatment for Dentist and Assistant; Cash register for Admin and Receptionist; Settings for Admin; everyone else sees Schedule, Waiting room and Patients. An anonymous user only sees Home until login exists (Sprint 1).
- Icons are inline SVG (`Shared/Components/Icon.razor`), no icon library. Fonts: Inter if installed, otherwise the system font; no external font download.

## 2026-12-10 — Sprint 1: multi-tenant core, sign-in and permissions

- **Tenant isolation:** named query filter `Tenant` on every `BaseEntity` (next to `SoftDelete`), reading the
  clinic from the JWT through `ICurrentUserContext`. With no tenant (startup, anonymous) filtered queries
  return nothing. Only sign-in and refresh ignore it, by name. Rows of another clinic answer **404**, not 403,
  so their existence is not revealed.
- **Audit:** an EF Core `SaveChangesInterceptor` assigns the clinic to new rows, fills `CreatedAt/By` and
  `UpdatedAt/By`, turns deletes into soft deletes and writes `AuditLog` rows for entities marked
  `IAuditedEntity` (Clinic, Branch, User for now). `[AuditIgnore]` keeps password hashes and failed-attempt
  counters out of the log.
- **Users are a Dentology entity, not ASP.NET Core Identity's `IdentityUser`.** Every entity must inherit
  `BaseEntity` and the Domain has no framework dependencies, so the full Identity stores do not fit.
  We use Identity's `PasswordHasher` (PBKDF2, from the shared framework, no new package) and implement the
  lockout ourselves with Identity's defaults: **5 failed attempts lock the account for 15 minutes**.
- **Emails are unique across all clinics.** Sign-in is by email before the tenant is known.
- **Roles are fixed** (Admin, Dentist, Receptionist, Assistant) and stored on the user. The §12 matrix lives in
  `Dentology.Contracts.Auth.Permissions`, shared by API and client; the API registers one policy per permission.
  The `Role`, `Permission` and `RolePermission` tables of §11 are postponed until a clinic needs custom roles.
- **Tokens:** 15-minute HMAC-SHA256 access token, kept in memory in the client. Random refresh token in an
  **httpOnly, SameSite=Strict cookie** scoped to `/api/auth`, stored as a SHA-256 hash and rotated on every
  refresh. "Keep me signed in" makes the cookie persistent (14 days); otherwise it is a session cookie and the
  token lives 12 hours. Signing key from User Secrets; random per start in Development if missing.
- **New library: `Microsoft.AspNetCore.Authentication.JwtBearer`** (work plan §4.1 already lists JWT). It also
  brings `Microsoft.IdentityModel.JsonWebTokens`, used to issue the tokens. `Microsoft.Bcl.Cryptography` is pinned
  to the patched version because JwtBearer's IdentityModel dependency asks for a vulnerable one
  (GHSA-jhxf-6qff-p2jg).
- **The login says how many attempts are left** (as decided for the screen). This tells whoever knows a
  colleague's email that the account exists; accepted for a staff-only app. Unknown emails get the plain
  "incorrect email or password" message without a count.
- **Forgot password:** no email service yet, so the link explains that the clinic's admin resets passwords.
- **Demo data** only in Development and only when `DevSeed:Password` is set in User Secrets.
- **Migrations** are generated with `dotnet ef`; a test fails if the model changes without a new migration.

## 2026-12-11 — Sprint 2: patients

- **Cédula is optional and checked for format only** (11 digits, shown as `000-0000000-0`). Minors and
  foreigners often have none, and the check digit is not validated, so a mistyped one is not blocked. When
  present it is **unique per clinic** (filtered unique index); a duplicate answers 409 `national_id_taken`
  with the existing patient's id and record number, and the form links to that record.
- **Phone is required** (10 digits, a leading `1`/`+1` is dropped) because confirmations and reminders need it.
- **Record numbers** are per clinic: `HC-0001`, `HC-0002`, … (unique index on clinic + number).
- **Insurance history is kept:** changing a patient's insurer ends the current `PatientInsurance` row and adds
  a new one, so billing can later know which insurer covered a past visit. "Privado" means no current row.
  Inactive insurers cannot be newly assigned but stay on the patients that already have them.
- **Emergency contact is stored as owned columns** on `Patients`, not a separate table: one contact per
  patient for now. Name and phone go together.
- **New permission `patients.manage`** (create and edit): Admin, Dentist, Receptionist. Every signed-in role
  can view patients. Insurers are managed with the existing `settings` permission.
- **Search:** letters match every word against a normalized name (upper case, no accents); 3 or more digits
  match the cédula or the phone. Results are paged (20 by default, 100 at most) and ordered by name.
- **EF keys:** every `BaseEntity` key is `ValueGeneratedNever()`, so a child added to a loaded entity with a
  preset `Guid` is inserted instead of being treated as an update.
- **Unique-index violations** from SQLite (error 19) become a 409 `ConflictException` in `UnitOfWork`, as a
  safety net for races the services' own checks miss.
- **Postponed list columns and filters:** last visit, next appointment, balance and the "alerts" filter of
  the screen review need appointments, clinical notes and billing; they come with those sprints.
- **Demo insurers** ("ARS Demo Salud", "ARS Demo Plus") are placeholders, not real companies.
  Development seeds them and 8 demo patients into the demo clinic once, also on an existing database.

## 2026-12-11 — Sprint 3: medical history and medical alerts

- **Anamnesis is versioned with immutable rows** (`MedicalHistory`: one row per version, never updated).
  Saving unchanged answers adds no version. Fields follow the screen review: diseases, current medications,
  allergies, previous surgeries, pregnancy (yes / no / not recorded), habits, notes; free text up to 1000
  characters each.
- **Concurrent edits:** the form sends the version it was opened on (`baseVersion`). If someone saved in between,
  the API answers 409 `medical_history_outdated` and the screen offers to reload instead of overwriting. A unique
  index on (patient, version) catches the remaining race.
- **Who can do what** (not in the §12 table, decided here):
  - Anamnesis: read by Admin, Dentist and Assistant (`clinical.view`), edited only by the Dentist (`clinical.edit`).
    The receptionist does not see it.
  - Alerts are the safety summary everyone needs: **every role reads and adds** alerts (`medical-alerts.add`), so
    whoever hears about an allergy records it. **Only the Dentist deactivates** one (`medical-alerts.deactivate`),
    with a mandatory reason; deactivated alerts stay visible on request and in the audit log.
- **Alerts and anamnesis are separate:** writing "penicilina" in the anamnesis does not create an alert. The
  dentist adds the alert, so the banner shows only what someone decided must be seen.
- **Banner:** red, at the top of the patient record, with every active alert, severe ones in bold; also reused
  later on the treatment screen. If the alerts cannot be loaded the page says so instead of showing no banner.
- **Patient list:** a "▲ n" pill (with hidden text for screen readers) marks patients with active alerts, and
  "Con alertas médicas" filters them (the alerts filter postponed in Sprint 2).
- **Authors are shown by name**, resolved from the audit `CreatedBy` user id; data created by the seed has no author.
- **Postman/Newman now signs in:** CI starts the API with a throwaway `DevSeed__Password` so the collection runs a
  real flow with the demo receptionist and dentist (create patient, alerts, anamnesis, 403s, 409). Locally pass
  your demo password with `--env-var demoPassword=...`.

## 2026-12-12 — Sprint 4: agenda I (chairs, hours, blocks, appointments)

- **No Syncfusion.** The work plan listed the Syncfusion Scheduler, but it needs a vendor license key and its
  Community license terms are still unverified. Sprint 4 builds a small day view of its own instead: one column
  per chair, a 15-minute grid at 64 px per hour, blocks colored by status, and native HTML5 drag and drop through
  Blazor's `@ondragstart` / `@ondrop`. No new library. The geometry (`AgendaLayout`) is pure and unit tested.
  Week view and resource-by-dentist views wait until they are needed.
- **Dentists are users with the Dentist role.** There is no separate dentist entity. Weekly hours
  (`DentistSchedule`) are local times per weekday and branch. Two periods of the same dentist cannot overlap on
  one weekday, even at different branches.
- **No double booking** (`SchedulingRules`, domain-tested), checked in this order:
  1. Blocked slots: a block covers a chair, a dentist, or the whole branch.
  2. The dentist's working hours. Checked only once the dentist has any hours, so a new clinic can book before
     setting them up. The appointment must fit inside one period on the same local day.
  3. Overlap with another appointment on the same chair, then the same dentist (any branch), then the same
     patient (any branch).

  Intervals are half-open, so 9:00–10:00 and 10:00–11:00 do not clash. Cancelled and no-show appointments free
  their slot. A clash is a 409 with `code` (`chair_busy`, `dentist_busy`, `patient_busy`, `slot_blocked`,
  `outside_working_hours`) and `conflictWithId`.
- **Blocking over active appointments is refused** (409 `block_covers_appointments`). Move or cancel them first.
- **Times on the wire are the branch's local time** with no offset (`2026-12-14T10:00:00`). The API converts them
  with the branch's `TimeZoneId` and stores UTC. The agenda also returns `now` in branch time, so the red "now"
  line does not depend on the browser's time zone.
- **Appointment rules:** a 5-minute grid, 5 minutes to 8 hours long, within one local day (it may end at
  midnight), and not on a past day. Only appointments that are booked or confirmed can be moved or cancelled.
  Cancelling needs a reason, which stays on the appointment. Numbers are `CT-0001` per clinic.
- **Permissions:** every role books, moves, cancels and blocks (`schedule.manage`), but a **Dentist acts only on
  their own appointments and blocks** (403 `not_your_appointment`; work plan §12 "own"). The client applies the
  same rule: a dentist only drags their own appointments and can only block their own time. Chairs and working
  hours are Admin only (`settings`), on the new Configuración page.
- **Concurrent bookings:** two people booking the same slot at the same instant both pass the check. SQLite
  serializes writes and the clinic is small, so this is accepted for now; the plan is to recheck inside a
  transaction when the database changes.
- **Out of scope until Sprint 5:** status changes (confirm, check-in, no-show), walk-ins, the status history, and
  the week view. The legend already shows every status.
- **Demo data:** chairs Sillón 01–03, a second dentist (`dentista2@dentology.local`, Dra. Ana Gómez), Monday to
  Saturday hours, a block, and appointments for today and the next two working days. They are added on the next
  start even if the database was created before.

## 2026-12-12 — Sprint 5: agenda II (appointment lifecycle, live updates, waiting room)

- **No Stateless.** The work plan listed Stateless for the appointment state machine. The transitions fit in one
  table (`AppointmentStateMachine`), every allowed and refused pair is unit tested, and the guards (chair
  assigned, same day, after the start) live in the `Appointment` methods. No new library for that.
- **Transitions:** Scheduled → Confirmed, InWaitingRoom, Cancelled, NoShow. Confirmed → InWaitingRoom, Cancelled,
  NoShow. InWaitingRoom → InTreatment. InTreatment → PendingPayment → Completed. Completed, Cancelled and NoShow are
  final. A refused move is 409 `invalid_transition` (or `appointment_not_pending` for cancel/move).
- **History:** every change writes an `AppointmentStatusHistory` row (from, to, when in UTC, comment). Who made
  it is the row's `CreatedBy`. The booking itself is the first row (from = none). `GET /api/appointments/{id}/history`
  returns it oldest first, with names and local times.
- **Guards:**
  - Arrival (`check-in`) only on the appointment's local day (400 `not_today`). It may be late or early that day.
  - Start of treatment needs a dentist and a chair (400 `assignment_required`).
  - No-show needs a reason and only after the start time (400 `appointment_not_started`).
  - Cancel still needs a reason. Cancelled and no-show appointments free their slot.
- **No-show is manual for now.** The automatic Hangfire job from the work plan is postponed until reminders
  arrive. Hangfire is not added.
- **Walk-ins** (`POST /api/appointments/walk-in`): a patient without an appointment gets one at the current
  5-minute step, 30 minutes by default, straight into InWaitingRoom with the timer running and `isWalkIn` set.
  The dentist and the chair are optional, so `Appointment.DentistId` is now nullable. The usual clash rules
  apply; working hours are checked only once a dentist is assigned.
- **Assign** (`POST /api/appointments/{id}/assign`) sets the dentist and the chair while the appointment is pending or in
  the waiting room. It runs the same clash rules on the same time, so a walk-in cannot go to a dentist whose shift
  ends inside its 30 minutes. A dentist may take an unassigned walk-in, but only for themselves.
- **Permissions:** status changes need `appointments.status`; walk-in and assign need `schedule.manage`.
  Both are granted to every role. A Dentist acts only on their own appointments (403 `not_your_appointment`).
- **SendToBilling and Complete** exist in the domain but have no endpoint yet. The clinical-note and billing
  sprints will call them.
- **Live updates (SignalR `ScheduleHub`, `/hubs/schedule`):**
  - Clients join one group per clinic and branch. The clinic id comes from the caller's token, never from the
    request, so a user cannot listen to another clinic.
  - After every agenda change the API sends `ScheduleChanged(branchId, date, appointmentId)`. The agenda and the
    waiting room reload when the date is the one on screen.
  - The browser sends the JWT as `access_token` in the query string. This is the standard for WebSockets, and it
    is only read on `/hubs` paths.
  - If the hub is down, the pages still work and the "● En vivo" badge disappears. They reconnect automatically.
  - Measured locally: the check-in reached the dentist's agenda in about 0.1 s (acceptance: under 2 s). An
    integration test asserts it.
- **New library: `Microsoft.AspNetCore.SignalR.Client`** (client and integration tests). It is the official
  .NET client of the SignalR server we already use. There is no alternative without writing a protocol client.
  Listed in work plan §4.1 and now in §4.2.
- **Waiting room** (`/sala-de-espera`), per the Phase 1 screen review:
  - KPIs, then tabs: in the waiting room, in treatment, and upcoming.
  - Search by name or record number.
  - Live wait timers from the arrival time, based on the server's "now".
  - "Pasar a atención" appears only when a dentist and a chair are set. Otherwise "Asignar sillón" opens the
    assignment panel.
  - "Registrar llegada" finds the patient, then checks in today's appointment or registers a walk-in.
- **Agenda panel:** shows the actions the status allows and the status history:
  - Confirmar
  - Registrar llegada (today only)
  - Mover
  - No asistió (after the start)
  - Cancelar
  - Pasar a atención
  - Asignar
- **Known limit:** a walk-in registered in the last minutes before midnight is refused, because it would cross
  the day.

## 2026-12-12 — Sprint 6: procedure catalog, clinical note, close → PendingPayment

- **Procedure catalog** (`Procedure`): code (unique per clinic, stored upper case), name, one price, active flag.
  Everyone signed in may read it (`GET /api/procedures`, inactive ones only with `includeInactive=true`); only
  Admin creates and edits it (`settings.manage`). Procedures are deactivated, never deleted. The demo clinic gets
  10 common procedures with **placeholder prices in RD$**; the clinic must set its real prices in Configuración.
  Price lists per insurer are out of scope until billing needs them.
- **One clinical note per appointment** (`ClinicalNote`, unique on `AppointmentId`):
  - Text fields: reason, findings, treatment done (plain text, up to 4,000 characters each), as in the screen review.
  - It is created on the first save. `GET /api/appointments/{id}/clinical-note` returns an empty draft (id null,
    version 0) while the appointment is in treatment and nothing was saved; otherwise 404.
  - Saving is a full replace of the draft (`PUT`), guarded by `baseVersion`: a stale screen gets 409
    `clinical_note_outdated` instead of overwriting another tab's work.
  - Draft procedure lines are an owned collection (`ClinicalNoteProcedures`) replaced on every save. They are
    physically replaced only while the note is a draft; once closed they never change.
  - Each line keeps a **snapshot** of the procedure's code, name and unit price at save time, so later catalog
    changes do not change the visit. Teeth use **FDI notation** (11–48, 51–85) and are optional; quantity 1–32,
    at most 50 lines.
- **Closing** (`POST …/clinical-note/close`) needs the treatment text and either at least one procedure or the
  "Sin cargo" flag (never both). Closing the note moves the appointment to PendingPayment in the same commit,
  writes the status history row and notifies the agenda and the waiting room live.
  `Appointment.SendToBilling` now **requires a closed note of that appointment**, so the domain cannot reach
  PendingPayment any other way.
- **Corrections only as addenda** (`POST …/clinical-note/addenda`, up to 2,000 characters): only on a closed note
  (409 `clinical_note_not_closed` before), each with its author and time. The closed note itself is read-only
  (409 `clinical_note_closed`).
- **Who:** reading needs `clinical.view` (Admin, Dentist, Assistant). Writing, closing and addenda need
  `clinical.edit` (Dentist) **and** being the appointment's dentist (403 `not_your_appointment`). Receptionists
  see the status change (Por cobrar), not the note. Another clinic gets 404.
- **Charges are not created yet.** Sprint 7 (billing) turns the closed note's lines into charges; the snapshot
  prices are what it will bill.
- **Screens:**
  - `/atencion`: today's patients in treatment and already seen (a dentist sees only their own).
  - `/atencion/{appointmentId}`: the treatment screen from the design (alerts banner, note, procedures, "Sin cargo",
    save, close with confirmation, "Salir sin cerrar" saves and goes back, chair timer on the branch clock,
    addenda after closing). Read-only for assistants, admins and other dentists.
  - Links "Nota clínica →" from the agenda panel and the waiting room's treatment tab; "Evolución clínica" card on
    the patient record; "Catálogo de procedimientos" card in Configuración.
- **To review:** a visit already in PendingPayment still occupies its dentist and chair until its booked end time,
  so a new walk-in for that dentist in the remaining minutes is refused (`dentist_busy`). This is Sprint 5's clash
  rule; freeing the slot when the note closes is a possible change.
- No new library.

## 2026-12-12 — Sprint 7: basic billing (charges, payments, receipt, cash closing)

- **Charges come from the closed clinical note.** Closing the note creates one `Charge` per procedure line in the
  same commit, with a snapshot of code, name, tooth, quantity, unit price and amount, plus the appointment number and
  branch. `ChargedAt` is the note's closing time. Charges are never edited or deleted; `PaidAmount` only grows.
- **Change to Sprint 6:** a note closed as **"Sin cargo"** creates no charges and moves the appointment straight to
  **Completed** (through PendingPayment, both rows in the status history), so it never waits in the billing queue.
- **Patient balance** = sum of the unpaid part of their charges (`GET /api/patients/{id}/account`, with charges and
  payments). The billing queue (`GET /api/billing/pending`) lists every patient who owes something, largest
  balance first.
- **Payments** (`POST /api/payments`):
  - The cashier picks which pending charges the payment covers; the amount may be smaller than their balance
    (**partial payment**), never larger (400 `amount_exceeds_balance`), and never on a charge that is already
    paid or belongs to another patient (400 `invalid_charges`).
  - The amount is spread over the chosen charges **oldest first** (`PaymentAllocations`).
  - Methods: Efectivo, Tarjeta, Transferencia. Card and transfer need the approval number or reference
    (400 `reference_required`); cash has none.
  - Any payment, partial included, moves each PendingPayment appointment it touches to **Completed** (with
    history and a live update). What is left stays as the patient's balance.
  - The payment stores the patient's balance right after it (`BalanceAfter`), so the receipt never changes later.
  - No voids or refunds yet (`payments.void` exists for Admin; the endpoint is Phase 2). No credit or advance
    payments: a payment always covers existing charges.
- **Receipt numbers** `RC-000001` are consecutive per clinic, guarded by a unique index (clinic, number).
- **PDF receipt** (`GET /api/payments/{id}/receipt`): A5, clinic and branch header, patient, the lines paid, method
  and reference, balance after, who received it. It says it **is not a fiscal receipt (NCF)**; electronic
  invoicing (DGII e-CF) is a later phase. Text lives in `Infrastructure/Pdf/ReceiptText.resx`.
- **Cash shift per branch** (`CashSession`):
  - One open shift per branch (409 `cash_session_already_open`); opened with the counted float
    (`POST /api/cash-sessions`). Payments need an open shift at the chosen branch (409 `no_open_cash_session`).
  - **Closing** (`POST /api/cash-sessions/{id}/close`): expected cash = opening float + cash payments of the shift;
    the cashier types the counted cash; a difference needs a note (400 `closing_note_required`). After closing, no
    payment can enter that shift. The closing stores expected, counted and difference, and who closed it.
  - Anyone with `cash.closing` (Admin, Receptionist) may close the shift, not only who opened it.
- **Who:** billing and the cash register need `payments.record` (Admin, Receptionist); closing needs `cash.closing`
  (Admin, Receptionist). Dentists and assistants get 403. Another clinic gets 404.
- **Money on SQLite:** amounts are `decimal(12,2)` in the model; SQLite keeps them as text, so totals are summed in
  memory, not in SQL. The unpaid-charges filter is covered by an integration test where "500" vs "3500" would
  compare wrongly as text.
- **Screens:**
  - `/caja`: open the shift, the shift's totals, the billing queue with "Cobrar →", the shift's payments with their
    PDF receipts, and a branch picker for multi-branch clinics.
  - `/caja/cobrar/{patientId}`: the "Registrar pago" design (charges with checkboxes, amount, method, reference,
    note, "Imprimir recibo al registrar", summary with the partial-payment hint). Opened from the queue or from the
    agenda panel ("Registrar pago" on a Por cobrar appointment, which preselects that visit's charges).
  - `/caja/cierre`: the "Cierre de caja" design (totals by method, cash count with live difference, required note
    on difference, print summary with the browser's print dialog).
- **New library: QuestPDF** (receipts now; quotes, prescriptions and consent forms later), as planned in work plan
  §4.2. Code-first layout, no browser or HTML engine on the server. Set to the Community license in
  `ReceiptRenderer`. The package is large (~146 MB with native rendering libraries for every platform).
  **License checked** (QuestPDF `LICENSE.md`, Community License 3.0): free in production, commercial use included,
  for organisations under **USD 1M annual gross revenue** (consolidated, last fiscal year), self-certified.
  Public-sector entities and listed companies are excluded. If the clinic goes over the threshold it has 90 days to
  buy a paid license.

## 2026-12-13 — Sprint 8: end-to-end tests, patient import, staff guide

- **Patient import from Excel or CSV** (`/pacientes/importar`, Admin only through `settings`; other roles get 403,
  another clinic never sees or matches its patients):
  - Two steps: `POST /api/patients/import/preview` checks the file and saves nothing; `POST /api/patients/import`
    checks it again and creates every **ready** row in **one commit**. Rows with errors or duplicates are skipped
    and counted. Nothing is written when no row is ready.
  - Files: `.xlsx`, `.xls` and `.csv` (separator `;`, `,` or tab detected; UTF-8, falling back to Windows-1252 for
    files saved by Excel). Limits: **5,000 rows** and **5 MB**.
  - Columns are found by header name, Spanish or English, ignoring case, accents and spaces (`Cédula`, `Cedula`,
    `National ID`…). Required: a name (full name, or first + last name) and **phone**; the rest is optional.
    The first column that matches a field fills it. The screen shows which columns were recognized.
  - Rows go through the same rules as the patient form (`PatientValidation`, shared with `PatientService`), and the
    preview shows **every** problem of a row, not only the first.
  - A cédula of 9 or 10 digits gets its leading zeros back (Excel drops them). Dates take common formats and Excel
    serial numbers. Sex: F/Femenino/Mujer, M/Masculino/Hombre. Insurer by name or code; `Privado`, `Ninguno`, `N/A`
    or empty mean no insurance; an unknown insurer is an error, not a silent "no insurance".
  - **Duplicates:** a row whose cédula, or whose name plus phone, matches an existing patient (deleted ones too) is
    marked "Ya existe" with its record number and is not imported again, so re-importing the same file is safe.
    A repeated row inside the file is an error.
  - Record numbers are consecutive, continuing after the clinic's last one.
- **New library: ExcelDataReader** (MIT), Infrastructure only, to read `.xlsx`/`.xls`. Reading only, no Excel
  install, small and long maintained. Rejected: ClosedXML (bigger, built for writing), the OpenXML SDK (no `.xls`,
  much more code), and asking the clinic to save as CSV (they get Excel files from their old systems).
- **Selenium end-to-end test** (`Tests/Dentology.E2E.Tests`, work plan §15): one test walks a full visit in a real
  browser: book → check in → start care → clinical note with a procedure → close → open the cash shift → collect with
  an NCF B02 invoice → PDF receipt and invoice → cash closing that balances, then checks the invoice, balance 0,
  appointment Completed and invoice totals through the API.
  - The fixture starts the built API without restore (port 5114, temporary SQLite database, random seed password)
    and the Blazor development server (port 5044), then removes both afterwards. It refuses occupied local ports
    and verifies the temporary database exists before sending demo credentials. Setting `E2E_API_URL` and
    `E2E_APP_URL` points it at running servers instead (QA later); that mode requires `E2E_PASSWORD` so the test
    cannot submit an unknown password to an existing account.
  - It does **not** run in the PR pipeline (too slow, needs a browser); `e2e.yml` runs it every night and on demand,
    uploading screenshots. Locally it needs Chrome and a matching ChromeDriver (`E2E_CHROME_BINARY`,
    `E2E_CHROMEDRIVER`, `E2E_HEADED=1` to watch it).
  - Named `Dentology.E2E.Tests` instead of `Dentology.E2E` so the repo's test build settings apply to it.
- **New library: Selenium.WebDriver** (Apache-2.0, tests only), as planned in work plan §4.2 and §15.
- **Fix found by the E2E run:** the cash closing errors now clear while the cashier types.
- **Staff guide** `docs/guia-del-personal.md` is written in **Spanish** on purpose: its readers are the clinic
  staff. It is the one exception to "docs in English".
- **Release branch:** `release/0.9.0` is left for the owner to cut from `dev` after merging Sprints 7 and 8.

## 2026-12-13 — Sprint 9: full procedure catalog

- **Category** per procedure: Diagnóstico, Prevención, Restauradora, Endodoncia, Periodoncia, Cirugía oral, Prótesis,
  Ortodoncia, Estética, Otros. It groups the catalog in Configuración and the procedure picker in Atención.
- **Charge unit** per procedure, which also decides what a note line asks for:
  - *General* (por unidad): tooth optional, quantity 1–32. This is how every Sprint 6 procedure worked, so existing
    procedures migrate as General / Otros and behave exactly as before.
  - *Per tooth* (por pieza): tooth required, one line per tooth (quantity 1, else 400 `invalid_quantity`).
  - *Per surface* (por superficie): tooth and surfaces required; the line's quantity is the number of surfaces, so
    MOD costs three times the price. Surfaces are the five letters M, O (occlusal / incisal), D, V, L (lingual /
    palatal), stored as flags and written in that order ("MOD"); I, B and P are read as O, V and L.
  - Errors: 400 `tooth_required`, `surfaces_required`, `invalid_surfaces` (letters, or surfaces on a procedure
    that is not per surface).
  - Per quadrant / per arch units are not added; "Raspado (por cuadrante)" is a general procedure with a quantity.
- **Branch prices:** a procedure has a base price and may have a different price per branch
  (`ProcedureBranchPrices`). A note line takes the price of the **appointment's branch**. Only the clinic's own
  branches are accepted (400 `invalid_branch_price`), and a branch price equal to the base price is not stored.
  The branch price inputs appear only when the clinic has more than one branch.
- **Price changes never reach what was saved** (sprint acceptance): note lines and charges keep the code, name,
  unit price, tooth and surfaces they were saved with. Tested in Domain, Application and API. Treatment plans
  (Sprint 12) will take the same snapshot when approved.
  A draft line is re-priced when the draft is saved again, as in Sprint 6; if the admin changes a procedure's
  charge unit while a draft uses it, the next save asks for the missing tooth or surfaces.
- Charges, the payment screen, the evolution card and the PDF receipt show the surfaces ("Pieza 46 MOD").
- The demo catalog has 15 procedures with categories and units (resin per surface, extractions, root canals and
  crowns per tooth). Placeholder prices, as before; an existing database keeps its catalog.
- **Pilot feedback:** the clinic pilot has not started (Sprints 7–9 are not merged yet), so there is no feedback to
  act on in this sprint. The Sprint 6 question about PendingPayment holding the slot is still open.
- **Test fix:** the billing integration helper booked "now + 10 minutes", which is tomorrow after 23:50 branch time;
  it now books earlier in the day instead.
- No new library.

## 2026-12-13 — Sprints 10–11: interactive odontogram

- **Model:** each save is a new `OdontogramVersion` of the patient (number 1, 2, 3…, unique per patient) holding
  the whole chart: dentition and every mark. A mark is tooth (FDI) + optional surfaces + condition + status
  (*Finding* red / *Done* blue) + optional note. Versions are never updated or deleted (work plan §10). Version 0
  is the empty chart before the first save.
- **Conditions and their rules:** caries, filling and sealant need surfaces; crown, root canal, implant, missing
  and extraction are whole-tooth; fracture and "other" take either. One mark per tooth, condition and status
  (400 `duplicate_mark`); a missing tooth has no other marks (400 `missing_tooth_marked`). Up to 300 marks.
- **Dentition** (permanent, primary, mixed) only decides which teeth are drawn. Marks on teeth that are not shown
  are kept, so switching back and forth loses nothing.
- **Saving:** `PUT /api/patients/{id}/odontogram` sends the whole chart with the version it was loaded at; a newer
  version saved meanwhile is a 409 `odontogram_outdated` (same pattern as the clinical note). Saving an unchanged
  chart (marks in any order, note ignored) creates no version and returns the current one. A save may name the
  visit it was charted in (`appointmentId`, 400 `invalid_appointment` if it is not this patient's).
- **Permissions:** viewing (chart, versions, PDF) is `ClinicalRecordsView` (Dentist, Assistant, Admin); saving is
  `ClinicalRecordsEdit` (Dentist). Any dentist of the clinic may edit, not only the treating one: the chart belongs
  to the patient, not to a visit. Receptionist gets 403. Another clinic's patient is 404.
- **"View the odontogram as of any date"** (acceptance): the versions list carries each version's time (UTC); the
  screen picks the newest version recorded on or before the chosen day in the browser's time zone and loads it.
  No date endpoint was added.
- **One drawing for screen and PDF:** the chart geometry and the mark symbols live in `Dentology.Contracts`
  (`OdontogramDrawing`), as plain shapes. The client renders them as SVG elements (with tap targets); the
  Application layer writes them as an SVG string that the Infrastructure PDF renderer embeds with QuestPDF's
  `.Svg()`. Infrastructure cannot reference Contracts, so it only receives the finished SVG and text lines.
- **Tablet:** surfaces and tooth numbers are tap targets, buttons are at least 40 px, the chart scales to the
  width, and the side panel drops below the chart under 1100 px. Checked on an iPad viewport (landscape and
  portrait).
- **PDF:** A4 landscape with the chart, a color legend, the list of marks and page numbers, in the branch's time
  zone (the visit's branch, else the clinic's first). File name `odontograma-HC-XXXX-vN.pdf`.
- Not in this sprint: periodontogram (later sprint), linking marks to treatment-plan items (Sprint 12).
- No new library.

## 2026-12-13 — Sprint 12: treatment plans and quotes

- **Model:** a `TreatmentPlan` belongs to a patient, is numbered per clinic (`PT-00001`, unique per clinic,
  numbering ignores soft delete) and holds a title, a branch, the dentist who created it, 1–10 **phases** (number +
  optional name) and up to 100 **items**. An item is a catalog line (procedure, code, name, tooth, surfaces,
  quantity, unit price) plus its phase, its position in the plan and an optional note.
- **Statuses:** `Draft` → `Approved` (every item) / `PartiallyApproved` (a subset) / `Rejected`; any open plan
  (draft, approved, partially approved) can be `Cancelled` with a reason. Items are `Proposed`, then `Approved` or
  `Declined` on the decision. Decided plans are read-only; a change of mind is a new plan (the old one is cancelled).
- **Versioning:** like the clinical note and the odontogram, every save sends the version it was loaded at; a stale
  version is 409 `treatment_plan_outdated`. Editing a decided plan is 409 `treatment_plan_not_draft`, touching a
  closed plan 409 `treatment_plan_closed`. Approving needs at least one item (400 `treatment_plan_empty`) and only
  this plan's items (400 `invalid_plan_items`).
- **Prices:** items are priced at the plan's branch (branch price, else base price) and **re-priced on every draft
  save**, so a draft always shows today's price. Approval and rejection freeze the prices of the quote the patient
  saw; later catalog changes don't alter a decided plan (Sprint 9 acceptance, integration test).
- **Line rules are shared:** the validation and pricing of a procedure line (tooth required, surfaces, quantity,
  per-surface units) moved from `ClinicalNoteService` to an internal `ProcedureLines` helper used by notes and plans,
  so both return the same error codes. The clinical note behaves exactly as before (its tests are unchanged).
- **One click from the odontogram** (acceptance): each catalog procedure lists the odontogram conditions it treats
  (`SuggestedFor`, edited in the catalog card; the demo catalog fills it). On the plan screen every open finding of
  the patient's latest odontogram shows a button per suggested procedure; one tap adds that procedure on the
  finding's tooth (with its surfaces when it is charged per surface) to the chosen phase. A finding already covered
  by an item shows "En el plan". When the procedure needs surfaces the finding doesn't have, the add form opens
  prefilled instead. "Otro procedimiento…" opens the form for any catalog procedure.
- **Branch:** the plan uses the branch chosen on the screen (shown only when the clinic has more than one), else
  the plan's current branch, else the clinic's first. An unknown branch is 400 `invalid_branch`.
- **Permissions:** creating, editing and cancelling is `TreatmentPlansCreate` (Dentist; any dentist of the clinic,
  as with the odontogram). Recording approval or rejection is `QuotesPresent` (Admin, Dentist, Receptionist, work
  plan §12). Reading plans and downloading the quote needs a new permission `TreatmentPlansView`, given to **every
  role**: reception presents the quote and must see it. It is not in the §12 table; review it. Another clinic's plan
  or patient is 404.
- **Quote PDF:** A4 portrait, one table per phase with subtotals, total, approved total and decision once decided,
  declined lines greyed out, terms (prices in RD$, valid 30 days, ARS coverage not included) and signature lines for
  the patient and the dentist. File name `presupuesto-PT-XXXXX.pdf`. The terms text lives in `QuoteText.resx`.
- **Not in this sprint:** signed informed consent (Sprint 19), linking plan items to appointments and marking them
  done (Sprint 13), ARS coverage on the quote (Phase 2).
- No new library.

## 2026-12-13 — Sprint 13: plan progress from the clinical note

- **How a visit carries out a plan:** a note line may name an approved item of one of the patient's plans
  (`NoteProcedureRequest.PlanItemId`). The line then copies the item (procedure, tooth, surfaces, quantity) **at the
  price the patient approved**, not today's catalog price; the other fields of the request are ignored. So the charge
  of a planned procedure matches the quote (Sprint 9 acceptance). The line keeps the plan's id, number and item id.
- **The link appointment ↔ plan is per item:** a done item records the appointment whose note did it and when
  (`DoneInAppointmentId`, `DoneAt`). Appointments are not tied to a plan when booked; the agenda doesn't change.
  Linking a booking to planned items (and the follow-up alert "active plan without a next appointment") is for
  Sprint 18.
- **When progress moves:** when the note **closes** (acceptance: "progress recalculated when the note closes"), not
  when the draft is saved nor when the visit is paid (work plan §9.1 mentions Completed; the sprint acceptance wins,
  and a partially paid visit still did the work). Items move Approved → `Done`.
- **Progress** = done items / accepted items (approved + done), as a whole percentage rounded down, so 100% only
  when everything is done. Counted by items, not by amount: it is what the staff reads ("2 de 4 realizados"); the
  plan also shows the done amount. When no approved item is left the plan becomes `Completed` (final, not
  cancellable).
- **Checks:** saving a note with an item that is not pending in an approved plan of this patient, or twice, is 400
  `invalid_plan_item`. On closing, the items are checked again: if the plan was cancelled or the item done in
  another visit meanwhile, 409 `plan_item_unavailable` and nothing closes.
- **New endpoint** `GET /api/patients/{id}/treatment-plans/active` (approved plans with work left, for the note
  screen), `TreatmentPlansView`. The plan and summary DTOs carry `AcceptedCount`, `DoneCount`, `Progress` (and
  `DoneTotal`, `CompletedAt` on the plan); new optional fields, nothing removed.
- **Quote PDF:** done lines say "Realizado"; a completed plan says "Completado".
- **Found while testing:** a completed visit still holds its time for the patient, chair and dentist
  (`AppointmentStatus.HoldsTime`), so a second walk-in for the same patient right after the first is refused. This
  is the open Sprint 6 question; nothing changed here.
- No new library.

## 2026-12-13 — Sprints 14–15: NCF invoicing, voids and per-cashier cash closing

- **Receipt types (DGII, paper NCF):** B01 crédito fiscal, B02 consumo, B14 régimen especial, B15 gubernamental.
  An NCF is the prefix plus 8 digits (`B0200000001`). B01, B14 and B15 need the customer's RNC (9 digits) or cédula
  (11 digits); B02 does not. The clinic's own RNC must be set (**Configuración → Comprobantes fiscales**) before any
  invoice is issued: 409 `clinic_tax_id_required`. **The demo clinic has no RNC.** Credit notes (B04) and electronic
  invoicing (e-CF) are deferred to Phase 2.
- **Sequences (ranges):** the admin enters each range the DGII authorized (type, from, to, expiry). Ranges of the
  same type never share numbers (400 `fiscal_range_overlap`). A range is never edited or deleted, only retired. The
  oldest usable range (lowest `From`) is used first. A range warns when it has `max(20, size/10)` numbers or fewer
  left, or expires within 30 days. No usable range is 409 `no_fiscal_sequence`.
- **No gaps, no duplicates:** taking a number bumps the range's `Version` (EF concurrency token) in the same commit
  as the invoice, and `(ClinicId, Ncf)` is unique. Two cashiers taking a number at once: one commits, the other gets
  409 and retries; nothing is skipped. A payment or invoice that is refused for any reason takes no number (checks
  run before the number is taken, all in one commit).
- **Invoice:** issued with a payment (`RecordPaymentRequest.Invoice`, same commit) or afterwards from the account
  (`POST /api/invoices`) for charges on no valid invoice (400 `charges_already_invoiced`). It copies the lines,
  customer and NCF expiry. **ITBIS is 0 with the text "Servicios de salud exentos de ITBIS"** (health services
  are generally exempt): **confirm with the clinic's accountant** before using real ranges.
- **Voids** need `payments.void` (Admin) and a reason (400 `void_reason_required`, max 300 characters); voiding twice
  is 409 `already_voided`. A voided record is kept and marked, never deleted.
  - A **payment** can be voided only while its shift is open (409 `cash_session_closed`): the closing has already
    counted it. Its allocations are reversed, so the charges are owed again. It leaves the expected cash and the
    totals, and is listed apart in the closing.
  - Voiding a payment **does not void its invoice**: the patient may still hold the paper. The admin voids the
    invoice explicitly; its NCF stays used (reported as voided, never reused) and its charges can be invoiced again.
- **Shifts are per cashier:** each user opens their own shift at a branch (one open per user and branch) and
  records payments into it. `GET /api/cash-register` returns the user's shift plus `OtherOpen`. Only the shift's
  cashier or an admin closes it (403 `not_your_cash_session`). New endpoints under `cash.closing` (Admin,
  Receptionist): the day's shifts at a branch, one shift, its invoices and its report PDF (totals by method, cash
  count, payments, voids, invoices with the NCF range used, signature lines).
- No new library (PDFs use QuestPDF, already in place).

## 2026-12-13 — Admin console: the admin holds every permission

- **Owner decision:** the Admin can do everything. `Permissions.RolesByPermission` adds `Admin` to every permission,
  so the admin now also edits clinical notes, the anamnesis and the odontogram, creates treatment plans and
  deactivates medical alerts (before: dentist only). The "own appointments only" limit applies to dentists, not to
  the admin. Clinical records keep their author: the note stays the appointment dentist's; the audit fields record
  that the admin changed it. Work plan §12 updated.
- **Admin console** (`/administracion`, Admin only, new menu entry): users with role, branch and state (active,
  inactive, locked out), search and role filters, create, edit (role, branch, active) and reset password; and a
  read-only matrix of roles × permissions built from `Permissions.All`.
- **Roles stay fixed** (Admin, Dentist, Receptionist, Assistant): what a person can do is changed by changing their
  role. Editable permissions per role (custom roles stored per clinic) are not done: they would move authorization
  from code to the database and need permission claims in the token. Revisit if the clinic asks for it.
- **New endpoint** `POST /api/users/{id}/password` (`settings`): sets a new password (same policy as creation),
  lifts a lockout and revokes the user's refresh tokens (signed out everywhere; an access token already issued lasts
  until it expires). `UserDto` gains `IsLockedOut`. An admin still cannot change their own role or deactivate
  themselves.
- No new library.
