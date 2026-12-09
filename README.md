# FreakFixer Clinic Booking

FreakFixer is a booking system for a fictional cosmetic surgery clinic in Montréal. It was built for 420-U54-LA (Cloud Computing and Cybersecurity, Fall 2026) using the **Health/clinic appointments** domain skin.

Members browse and search the clinic's services, pick a practitioner and a free time, and request an appointment. Admins approve or reject requests, manage the service catalogue, and see every booking on a weekly calendar. Doctors see their own schedule.

| | |
|---|---|
| Front end | `FreakFixer.Web`: ASP.NET Core MVC (Razor views, cookie sign-in, Google/Facebook login) |
| Back end | `FreakFixer.Api`: ASP.NET Core WebAPI, EF Core Code First, ASP.NET Identity |
| Database | SQL Server (LocalDB or Docker locally, Azure SQL Database in production) |
| Tests | `FreakFixer.Api.Tests`: 57 xUnit tests (unit + in-memory integration) |
| Hosting | Docker images on Azure Container Apps, Azure SQL, Application Insights |

## Team

| Member | Role |
|---|---|
| Mike | Frontend: MVC views, layout, member and admin UX |
| Etienne | Backend: WebAPI, data model, EF migrations, booking and conflict logic |
| Nathan | Backend / DevOps: Identity + JWT, automated tests |
| William | DevOps & Docs: Docker, Azure deployment, documentation |

---

## Quick start

### Option 1: Docker (recommended, matches production)

Needs Docker Desktop.

```bash
cp .env.example .env        # then fill in SA_PASSWORD, JWT_KEY, ADMIN_EMAIL, ADMIN_PASSWORD
docker compose up -d --build
```

Open <http://localhost:8080>. The first start takes about a minute while SQL Server starts and the API applies migrations and seeds data.

`docker compose` starts three containers: `db` (SQL Server 2022), `api` and `web`. The API is not published to the host; only the website can reach it, over the internal Docker network.

To start over with an empty database: `docker compose down -v`.

### Option 2: Visual Studio / `dotnet run`

Needs the .NET 10 SDK and SQL Server LocalDB (installed with Visual Studio).

1. Set the secrets with .NET User Secrets. Nothing secret goes in `appsettings.json`.

   ```bash
   # Same signing key in both projects (at least 32 bytes)
   dotnet user-secrets set "Jwt:SigningKey" "<random 48-byte base64 string>" --project FreakFixer.Api
   dotnet user-secrets set "Jwt:SigningKey" "<same value>"                  --project FreakFixer.Web

   # First admin account and optional demo accounts (created by the API on start-up)
   dotnet user-secrets set "BootstrapAdmin:Email"    "admin@freakfixer.test" --project FreakFixer.Api
   dotnet user-secrets set "BootstrapAdmin:Password" "<password>"            --project FreakFixer.Api
   dotnet user-secrets set "DemoUsers:Password"      "<password>"            --project FreakFixer.Api
   ```

   Generate a key in PowerShell with `[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))`.

2. Start both projects (in Visual Studio: *Configure Startup Projects → Multiple*, or two terminals):

   ```bash
   dotnet run --project FreakFixer.Api --launch-profile https   # https://localhost:7272
   dotnet run --project FreakFixer.Web --launch-profile https   # https://localhost:7210
   ```

   Open <https://localhost:7210>.

The API creates the `FreakFixerClinic` database in LocalDB and applies migrations on start-up (`Database:ApplyMigrationsOnStartup`).

### Run the tests

```bash
dotnet test
```

One command, no database or Docker needed: the tests start the API in memory (`WebApplicationFactory`) on a SQLite database.

---

## Demo accounts and seed data

The API seeds everything on start-up and seeding is repeatable (running it again adds nothing).

| Data | Seeded |
|---|---|
| Categories | 4: Consultations, Injectables & Non-surgical, Facial Surgery, Body Surgery |
| Services (bookable resources) | 22, each with a duration and price |
| Practitioners | 6 (2 plastic surgeons, 1 dermatologist, 2 nurse injectors, 1 consultant) |
| Roles | Member, Admin, Doctor |
| Admin | `ADMIN_EMAIL` / `ADMIN_PASSWORD` from `.env` (or `BootstrapAdmin:*`) |
| Demo accounts (when `DEMO_USER_PASSWORD` is set) | `alice@`, `ben@`, `chloe@freakfixer.test` (Members), `dr.morgan@freakfixer.test` (Doctor) |

Passwords only ever come from configuration, never from code.

---

## Features

| ID | Requirement | Where |
|---|---|---|
| FR-1 | Browse services (list + details) | Home page, `GET /api/catalog/services` |
| FR-2 | Search and filter by name, category, price, duration and **availability on a date** | Home page filters |
| FR-3 | Request an appointment (service, practitioner, date, free time) | *Book* page |
| FR-4 | **Conflict detection** (see below) | `AppointmentService.BookAsync` |
| FR-5 | Cancel own appointment | *My appointments* |
| FR-6 | List own appointments with status | *My appointments* |
| FR-7 | Admin service CRUD (delete = archive, so past bookings keep their service) | *Admin → Services* |
| FR-8 | Admin approve / reject pending requests | *Admin → Appointments* |
| FR-9 | Admin weekly calendar, filterable by practitioner | *Admin → Calendar* |
| FR-10 | Server-side validation with clear messages | Data annotations + API checks, shown on every form |
| FR-11 | 401/403 on restricted pages and endpoints | `[Authorize(Roles = …)]` on both apps |
| FR-12 | Seed data (≥ 20 resources, several users) | `CatalogSeed`, `AccountSeed` |

### Business rules

- **Opening hours:** Monday to Friday, 9:00 to 17:00 Montréal time. The whole appointment must fit inside one day's hours. Times are offered every 30 minutes.
- **No double booking (FR-4):** a practitioner can't have two overlapping appointments, and neither can a client. Two appointments overlap when `newStart < existingEnd && newEnd > existingStart`. Back-to-back appointments are allowed.
- **Appointment lifecycle:** `Pending` (requested by a member) → `Booked` (approved by an admin) or `Rejected`. Pending or booked appointments can be `Cancelled`. Pending and booked appointments both hold their time slot; cancelled and rejected ones free it.
- **Cancellation rule (FR-5):** a member can cancel their own pending or booked appointment **any time before it starts**. Once it has started, only an admin can cancel it. Members can never cancel someone else's appointment.

### How double booking is prevented under concurrency

1. `AppointmentService` runs the overlap check and the insert inside one **serializable transaction**, so a second request can't slip a booking in between the check and the insert.
2. **Filtered unique indexes** on `(PractitionerId, StartUtc)` and `(ClientId, StartUtc)` (only for pending/booked rows) are a database-level backstop. If two identical requests still race, the second insert fails and the API answers **409 Conflict** with "That time was just booked by someone else."
3. The transaction runs inside EF Core's retrying execution strategy, so a dropped Azure SQL connection retries the whole check-and-insert.

Tested by `Two_simultaneous_requests_for_the_same_slot_book_it_only_once` (service level) and `Two_simultaneous_HTTP_bookings_for_one_slot_give_one_201_and_one_409` (through HTTP).

---

## Architecture

```mermaid
flowchart TB
    Browser["Browser<br/>Member / Admin / Doctor"]
    OAuth["Google / Facebook<br/>OAuth 2.0"]

    subgraph Web["FreakFixer.Web (ASP.NET Core MVC)"]
        Views["Razor views + controllers"]
        Cookie["Cookie authentication<br/>(user id, email, roles)"]
        Jwt["JwtTokenFactory<br/>signs a 10-minute JWT"]
        Client["ClinicApiClient<br/>(typed HttpClient)"]
    end

    subgraph Api["FreakFixer.Api (ASP.NET Core WebAPI)"]
        Auth["JWT Bearer validation<br/>+ [Authorize(Roles)]"]
        Controllers["Controllers"]
        Services["AppointmentService · CatalogService · AccountService"]
        Identity["ASP.NET Identity<br/>(UserManager, roles)"]
        Ef["EF Core<br/>ClinicDbContext + AccountDbContext"]
    end

    Db[("SQL Server / Azure SQL<br/>clinic tables + AspNet* Identity tables")]
    Insights["Application Insights"]

    Browser -- "HTTPS, cookie" --> Views
    Browser <-. "external login" .-> OAuth
    Views --> Client
    Cookie --> Jwt --> Client
    Client -- "REST + Authorization: Bearer JWT" --> Auth
    Auth --> Controllers --> Services
    Services --> Ef
    Identity --> Ef
    Ef --> Db
    Web -. "requests, errors, logs" .-> Insights
    Api -. "requests, SQL, errors, booking logs" .-> Insights
```

**The API is the only data path.** `FreakFixer.Web` has no `DbContext`, no EF Core package and no connection string. Every catalogue, booking and account operation goes through `ClinicApiClient`. Even the website's Data Protection keys (which encrypt its sign-in cookie) are stored through the API, so sign-ins survive restarts and redeploys.

Identity lives in the API (`AccountDbContext`) rather than in the MVC app, which is what keeps the website free of any database access.

### Token flow (MVC → API)

```mermaid
sequenceDiagram
    actor U as User
    participant W as FreakFixer.Web
    participant A as FreakFixer.Api
    participant D as SQL Server

    U->>W: POST /Account/Login (email, password)
    W->>W: Sign a "Service" JWT (role = Service)
    W->>A: POST /api/auth/login + Bearer service JWT
    A->>D: Identity checks password, lockout
    A-->>W: 200 { id, email, roles } (or 401 / 423)
    W->>U: Set encrypted auth cookie

    U->>W: Book an appointment (cookie)
    W->>W: JwtTokenFactory signs a user JWT<br/>(sub, email, roles, exp = 10 min)
    W->>A: POST /api/appointments + Bearer user JWT
    A->>A: Validate signature, issuer, audience, expiry, role
    A->>D: Serializable transaction: overlap check + insert
    A-->>W: 201 Created (or 409 Conflict)
```

- Tokens are signed with HMAC-SHA256 using the shared `Jwt:SigningKey` (at least 32 bytes). Issuer is `FreakFixer.Web`, audience is `FreakFixer.Api`.
- A fresh token is created for each API call and expires after 10 minutes, with 30 seconds of clock skew allowed.
- The account endpoints (`/api/auth/*`) only accept a token in the `Service` role, which only the website can sign. A browser or Postman can't call them without the key.
- Google/Facebook sign-in happens on the website; the website then asks the API (`POST /api/auth/external`) to find or create the matching member account.

### Data model

```mermaid
erDiagram
    ServiceCategory ||--o{ ClinicService : groups
    ClinicService ||--o{ Appointment : "booked as"
    Practitioner ||--o{ Appointment : "performs"
    AspNetUsers ||--o{ Appointment : "client (ClientId)"
    AspNetUsers |o--o| Practitioner : "doctor account (UserId)"

    ServiceCategory {
        int Id PK
        string Name UK
        string Description
    }
    ClinicService {
        int Id PK
        string Name UK
        string Description
        int DurationMinutes
        decimal Price
        int CategoryId FK
        bool IsActive
    }
    Practitioner {
        int Id PK
        string Name
        string Specialty
        bool IsActive
        string UserId "unique when set"
        string AccountEmail
    }
    Appointment {
        int Id PK
        string ClientId
        string ClientEmail
        int PractitionerId FK
        int ServiceId FK
        datetime StartUtc
        datetime EndUtc
        int Status "Booked, Cancelled, Completed, Pending, Rejected"
        datetime CreatedUtc
    }
    AspNetUsers {
        string Id PK
        string Email
    }
```

Unique filtered indexes on `Appointment (PractitionerId, StartUtc)` and `(ClientId, StartUtc)` apply to pending and booked rows only.

### Solution layout

```
FreakFixer.slnx
├── FreakFixer.Web/          MVC front end (no database access)
│   ├── Controllers/         Home, Account, Appointments, AdminServices, AdminPractitioners, Schedule
│   ├── Services/            ClinicApiClient, JwtTokenFactory, ApiKeyRepository
│   └── Views/
├── FreakFixer.Api/          WebAPI back end
│   ├── Controllers/         Catalog, Appointments, Auth, AdminServices, AdminPractitioners, Schedule
│   ├── Services/            AppointmentService, CatalogService, AccountService (interfaces + DI)
│   ├── Data/                DbContexts, migrations, seeders
│   └── Models/
├── FreakFixer.Api.Tests/    xUnit tests
├── deploy/azure/            Azure deployment script and guide
├── docker-compose.yml
└── .env.example
```

All services are registered in `Program.cs` and injected through constructors (`IAppointmentService`, `ICatalogService`, `IAccountService`, `TimeProvider`, typed `HttpClient`s). Controllers never create their own dependencies.

---

## API reference

All times are UTC. Errors come back as `{ "message": "…" }` or as an ASP.NET `ValidationProblem`.

| Method | Endpoint | Who | Purpose |
|---|---|---|---|
| GET | `/api/catalog/categories` | Anyone | List categories |
| GET | `/api/catalog/services?search=&categoryId=&maxPrice=&maxDuration=&date=` | Anyone | Search and filter services; `date` keeps only services with a free time that day |
| GET | `/api/catalog/practitioners` | Anyone | List active practitioners |
| GET | `/api/appointments/availability?serviceId=&practitionerId=&date=` | Member, Admin | Free start times for that day |
| POST | `/api/appointments` | Member, Admin | Request an appointment → `201`, `400` or `409` |
| GET | `/api/appointments/mine` | Member, Admin | Own appointments with status |
| GET | `/api/appointments/{id}` | Owner or Admin | One appointment |
| POST | `/api/appointments/{id}/cancel` | Owner or Admin | Cancel → `204`, `403`, `404` or `409` |
| POST | `/api/appointments/{id}/approve` | Admin | Pending → Booked |
| POST | `/api/appointments/{id}/reject` | Admin | Pending → Rejected (frees the slot) |
| GET | `/api/appointments/admin/all?from=&to=&practitionerId=&status=` | Admin | All appointments; feeds the calendar |
| GET | `/api/admin/services` | Admin | All services, including archived ones |
| POST | `/api/admin/services` | Admin | Create a service |
| PUT | `/api/admin/services/{id}` | Admin | Update a service |
| DELETE | `/api/admin/services/{id}` | Admin | Archive a service |
| GET | `/api/admin/practitioners` | Admin | Practitioners and their linked accounts |
| PUT | `/api/admin/practitioners/{id}/account` | Admin | Link a doctor account by email |
| DELETE | `/api/admin/practitioners/{id}/account` | Admin | Unlink it |
| GET | `/api/schedule` | Doctor | The signed-in doctor's appointments |
| POST | `/api/auth/register` · `/login` · `/external` | Website only (Service token) | Accounts |
| GET/POST | `/api/internal/data-protection-keys` | Website only (Service token) | Cookie encryption keys |

### Examples

Request an appointment:

```http
POST /api/appointments
Authorization: Bearer <user JWT>
Content-Type: application/json

{ "serviceId": 1, "practitionerId": 6, "startUtc": "2026-12-14T15:00:00Z" }
```

```http
HTTP/1.1 201 Created
Location: /api/appointments/42

{ "id": 42, "service": "Initial consultation", "practitioner": "Taylor Bennett",
  "startUtc": "2026-12-14T15:00:00Z", "endUtc": "2026-12-14T15:30:00Z",
  "status": "Pending", "clientEmail": "alice@freakfixer.test", "practitionerId": 6 }
```

The same slot again:

```http
HTTP/1.1 409 Conflict

{ "message": "That time overlaps another appointment for you or the practitioner." }
```

No token, or a token signed with another key: `401 Unauthorized`. A member calling an admin endpoint: `403 Forbidden`.

`FreakFixer.Api/FreakFixer.Api.http` has ready-made requests. In Development, the OpenAPI document is at `/openapi/v1.json`.

---

## Testing

`dotnet test` runs 57 xUnit tests. They start the real API in memory with `WebApplicationFactory<Program>` on SQLite and a fake clock (`TimeProvider`), so dates are fixed and results don't depend on the day.

| File | Tests | Covers |
|---|---|---|
| `BookingRulesTests.cs` | 13 | **Conflict detection**: overlaps for practitioner and client, back-to-back allowed, opening hours, weekends, past times, archived services, the unique index, two simultaneous requests |
| `LifecycleTests.cs` | 10 | **Cancellation rule** and approve/reject: own vs. someone else's, admin override, already started, cancelling twice, slot freed after cancel or reject |
| `ApiTests.cs` | 9 | HTTP level: 401 without a token or with a wrong key, 400 validation, admin listing, two simultaneous HTTP bookings give one 201 and one 409 |
| `CatalogTests.cs` | 15 | Search, filters, availability by date, seed has ≥ 20 services and is repeatable |
| `AccountTests.cs` | 10 | Register, sign in, lockout after 5 failures, weak passwords, social login, account endpoints refuse non-website tokens, doctor linking |

---

## Deployment (Azure)

Production runs as two Docker containers on **Azure Container Apps** with an **Azure SQL Database**, both in resource group `freakfixer-rg` (France Central). The full guide is in [`deploy/azure/README.md`](deploy/azure/README.md).

| Piece | Azure resource |
|---|---|
| Website | Container App `freakfixer-web` |
| API | Container App `freakfixer-api` |
| Database | Azure SQL server `freakfixer-sql-<suffix>`, database `FreakFixerClinic` (serverless, free offer) |
| Images | Azure Container Registry `freakfixer<suffix>` |
| Monitoring | Application Insights `freakfixer-insights` on Log Analytics workspace `freakfixer-logs` |

Deploy or update from Windows PowerShell (Azure CLI and Docker Desktop needed):

```powershell
az login
./deploy/azure/deploy.ps1
```

The script is safe to run again. It builds both images from the same Dockerfiles `docker compose` uses, pushes them with a timestamp tag, and rolls both apps over. Migrations and seeding run when the API starts. It prints the website address at the end.

**Why Container Apps and France Central:** Azure for Students refused new SQL servers in Canada Central and the other North American regions we tried, and the website and database are kept in the same region because every page makes several database queries. Container Apps also scale to zero when idle, which keeps the cost at about $5 a month (the container registry).

### Secrets

No secret is in the code or the Git history.

| Where | How secrets are kept |
|---|---|
| Local, `dotnet run` | .NET User Secrets |
| Local, Docker | `.env` (git-ignored and docker-ignored); `.env.example` lists the names only |
| Azure | Container Apps secrets, injected as environment variables via `secretref:` (database connection string, JWT key, Application Insights connection string, admin password, OAuth secrets) |

Only the API receives the database connection string.

### Monitoring

Both apps send telemetry to Application Insights through OpenTelemetry (`Azure.Monitor.OpenTelemetry.AspNetCore`) when `APPLICATIONINSIGHTS_CONNECTION_STRING` is set, which the deploy script does. Locally nothing is sent.

What shows up in the portal (*freakfixer-rg → freakfixer-insights*):

- **Live metrics** and **Application map**: requests from `freakfixer-web` to `freakfixer-api` to SQL
- **Failures**: exceptions and failed requests
- **Transaction search / Logs**: structured booking logs, for example `Appointment {AppointmentId} requested`, `Booking refused (overlap)`, `Appointment {AppointmentId} approved by admin`

Example query in *Logs*:

```kusto
traces
| where message startswith "Appointment" or message startswith "Booking refused"
| order by timestamp desc
```

---

## AI disclosure

Claude (Anthropic) helped structure and word this README from the code and the team's notes. The team reviewed and edited everything.
