# TMS Project — Tyre Manufacturing / Management System

[![CI](https://github.com/Dobi04/TMS-Project/actions/workflows/ci.yml/badge.svg)](https://github.com/Dobi04/TMS-Project/actions/workflows/ci.yml)

**TMS** is a full-stack system for tracking tyre production and sales (built with Michelin branding on the frontend), with clearly defined user roles, an audit log for all actions, and management reports. The backend is written in **.NET 10 / C#** (Clean Architecture), the frontend in **React 19 + TypeScript**, and data is stored in a **MySQL** database with master–slave replication (Docker).

---

## 📋 Table of Contents

- [About the Project](#-about-the-project)
- [Screenshots](#-screenshots)
- [Architecture](#-architecture)
- [Tech Stack](#-tech-stack)
- [User Roles & Access](#-user-roles--access)
- [Project Structure](#-project-structure)
- [API Overview](#-api-overview)
- [Prerequisites](#-prerequisites)
- [Getting Started](#-getting-started)
  - [1. Database (Docker, master–slave replication)](#1-database-docker-masterslave-replication)
  - [2. Backend (.NET API)](#2-backend-net-api)
  - [3. Frontend (React)](#3-frontend-react)
- [Environment Variables (.env)](#-environment-variables-env)
- [Authentication](#-authentication)
- [Tests](#-tests)
- [Known Limitations](#-known-limitations)
- [Contributing](#-contributing)

---

## 📖 About the Project

TMS provides:

- Tracking of tyre production by machine, shift, and operator
- Sales registration for tyres (by tyre code) with buyer and destination market details
- Machine management for the production floor
- Sales and production history views
- Summary reports (by day, shift, machine, operator, stock balance) for management
- An audit log of all critical actions in the system (create, update, delete, login, failed login)
- User registration and login with email code verification

---

## 📸 Screenshots

All data shown is made up.

| Summary reports | Production history |
|---|---|
| ![Summary reports](docs/screenshots/reports.png) | ![Production history](docs/screenshots/production-history.png) |

| Sales | Audit log |
|---|---|
| ![Sales](docs/screenshots/sales.png) | ![Audit log](docs/screenshots/audit-log.png) |

---

## 🏗 Architecture

The backend follows a **Clean Architecture** approach, split into 4 layers:

```
TMS.Domain          → Entities and enums (pure business logic, no dependencies)
TMS.Application      → DTOs, interfaces, services (use-case layer)
TMS.Infrastructure   → EF Core, MySQL, JWT/security implementations, email verification
TMS.API              → ASP.NET Core Web API — controllers, authentication, Swagger
```

The frontend is a separate **React SPA** that communicates with the backend over a REST API.

---

## 🛠 Tech Stack

**Backend**
- .NET 10 / C# (ASP.NET Core Web API)
- Entity Framework Core 9 + [Pomelo EF Core MySQL](https://github.com/PomeloFoundation/Pomelo.EntityFrameworkCore.MySql) provider
- MySQL (master–slave replication, 3 instances via Docker)
- JWT authentication (`Microsoft.AspNetCore.Authentication.JwtBearer`); the token is also accepted via an `authToken` cookie
- BCrypt.Net-Next for password hashing
- Rate limiting (separate policies for auth and general API calls)
- Swagger / OpenAPI (Swashbuckle) for API documentation in the development environment

**Frontend**
- React 19 + TypeScript
- Vite 8 (build tool)
- Tailwind CSS 4
- React Router DOM 7
- Zustand (state management)
- Axios (HTTP client)
- oxlint (linter)

**Infrastructure**
- Docker / Docker Compose (MySQL master + 2 slave instances with replication)
- GitHub Actions (build, lint and tests on every pull request)

---

## 👥 User Roles & Access

The system defines the following roles (`Roles` enum):

| Role | Description / Access |
|---|---|
| **Guest** | Default role before verification/rights are assigned |
| **ProductionOperator** | Logs tyre production (sees their own entries under "My Entries"), views machines |
| **QualitySupervisor** | Manages tyres (create, update, delete), registers sales, has access to sales/production history and the audit log — effectively acts as an admin |
| **BusinessUnitLeader** | Access to summary reports and a read-only view of all entries and sales |

Access to pages and API routes is enforced via `[Authorize(Roles = "...")]` attributes on the backend, and on the frontend through the `ProtectedRoute` component and role-based navigation visibility logic.

---

## 📁 Project Structure

```
TMS-Project/
├── backend/
│   └── src/
│       ├── TMS.API/              # Web API — Controllers, Program.cs, appsettings
│       │   └── Controllers/      # Auth, Machine, Sales, Tyre, Reports, AuditLog
│       ├── TMS.Application/      # DTOs, service interfaces
│       ├── TMS.Domain/           # Entities (User, Tyre, Sales, Machine, AuditLog...) and enums
│       └── TMS.Infrastructure/   # EF Core DbContext, migrations, security, email verification
│   └── tests/
│       ├── TMS.UnitTests/        # Service rules with substituted dependencies
│       └── TMS.IntegrationTests/ # The real API against a MySQL container
├── frontend/
│   └── src/
│       ├── components/           # FilterBar, Pagination, SearchableSelect, ProtectedRoute...
│       ├── features/auth/        # AuthModal (login/registration)
│       ├── hooks/                # useAuth, usePagedQuery, useTheme...
│       ├── layouts/              # Header, MainLayout, Sidebar
│       ├── pages/                # HomePage, MyEntrysPage, SaleHistoryPage,
│       │                         # ProductionHistoryPage, AuditLogPage, SummaryReportsPage, AllEntriesPage
│       └── types/                # TypeScript types (tyre, sale, machine, auditLog, paged)
├── docker/                       # MySQL master/slave1/slave2 container configuration
├── docker-compose.yml            # MySQL replication orchestration
├── .env.example                  # Example environment variables (root/database)
└── README.md
```

---

## 🔌 API Overview

All endpoints are under the `api/[controller]` route and (except for `AuthController`) require JWT authentication.

| Controller | Endpoints (abbreviated) | Allowed Roles |
|---|---|---|
| **Auth** | `GET /me`, `POST /register`, `POST /login`, `POST /logout`, `POST /verify-email`, `POST /resend-code` | Public (except `/me`) |
| **Tyre** | `GET /mine`, `POST /`, `GET /`, `PUT /{id}`, `DELETE /{id}` | ProductionOperator / QualitySupervisor / BusinessUnitLeader (depends on route) |
| **Sales** | `GET /mine`, `POST /`, `GET /` | QualitySupervisor (write), BusinessUnitLeader (read) |
| **Machine** | `GET /` | ProductionOperator, QualitySupervisor |
| **Reports** | `production-by-day`, `production-by-shift`, `production-by-machine`, `production-by-operator`, `stock-balance` | BusinessUnitLeader |
| **AuditLog** | `GET /`, `GET /entity/{entityName}/{entityId}` | QualitySupervisor |

Full interactive documentation is available via **Swagger UI** when the backend is running in Development mode (`/swagger`).

---

## ✅ Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 20+ and npm
- [Docker](https://www.docker.com/) and Docker Compose (for the MySQL master–slave setup)

---

## 🚀 Getting Started

### 1. Database (Docker, master–slave replication)

From the project root:

```bash
cp .env.example .env
# fill in MYSQL_ROOT_PASSWORD, REPL_USER, REPL_PASS and the other values in .env

docker compose up -d
```

This spins up three MySQL containers:
- `mysql-master` (port `3306`) — the primary database the backend connects to
- `mysql-slave1` (port `3307`)
- `mysql-slave2` (port `3308`)

Master → slave replication is configured via `docker/setup-replication.sh`.

### 2. Backend (.NET API)

```bash
cd backend/src/TMS.API
```

Set up the connection string and JWT secrets (e.g. via `dotnet user-secrets`, `appsettings.Development.json`, or environment variables), following the root `.env.example`:

```
ConnectionStrings__DefaultConnection=Server=localhost;Port=3306;Database=tms_db;User=app;Password=<password>;
Jwt__Key=<random key, at least 32 characters>
Jwt__Issuer=MichelinTMS
Jwt__Audience=MichelinTMSUsers
Jwt__ExpiresInMinutes=60
Smtp__Host=<smtp server>
Smtp__Port=587
Smtp__Username=<username>
Smtp__Password=<password>
```

SMTP is needed for registration, because the verification code is sent by email.

Run migrations and start the app:

```bash
dotnet restore
dotnet ef database update --project ../TMS.Infrastructure --startup-project .
dotnet run --launch-profile https
```

The API runs on `https://localhost:7084`.

New accounts get the `Guest` role. There is no screen for changing roles yet, so set the first ones in the database:

```sql
UPDATE User SET Role = 'QualitySupervisor' WHERE Username = '<username>';
```

### 3. Frontend (React)

```bash
cd frontend
npm ci
npm run dev
```

The app will be available at `http://localhost:5173`. The Vite dev server forwards `/api` requests to the backend, so the browser sees one origin. If the backend runs elsewhere, copy `frontend/.env.example` to `.env` and change `API_PROXY_TARGET`.

---

## 🌐 Deployment

One server with a reverse proxy is enough: the proxy serves the built frontend and forwards `/api` to the backend. Both must be on **the same site**, because the login cookie uses `SameSite=Strict`, and the site needs **HTTPS**, because the cookie is `Secure`. A single MySQL 8 server is enough; the replicas are optional.

1. Build the frontend with `npm ci && npm run build`, then copy `frontend/dist` to the server.
2. Publish the API from `backend` with `dotnet publish src/TMS.API -c Release -o publish`.
3. Set the variables from step 2 of *Getting Started* on the server, with new passwords and a new `Jwt__Key`, and add:

```
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:5100
ForwardedHeaders__KnownProxies__0=127.0.0.1
```

4. Apply the migrations with `dotnet ef database update`, using the production connection string.
5. Configure the proxy. See [docker/nginx.example.conf](docker/nginx.example.conf).

| Setting | When it is needed |
|---|---|
| `ForwardedHeaders__KnownProxies__0`, `__1`, ... | IP address of the proxy in front of the API |
| `ForwardedHeaders__KnownNetworks__0`, `__1`, ... | Network of the proxy, such as `172.18.0.0/16` in Docker, when its address can change |
| `Cors__AllowedOrigins__0`, `__1`, ... | Only when the frontend has a different address on the same site, such as `https://app.example.com` |

Without the proxy setting, all visitors share the proxy's address, and therefore one login limit. List only your own proxy: a listed address can claim to be any visitor. The API port must not be reachable from the internet.

---

## 🔐 Environment Variables (.env)

**Root `.env`** (for Docker/MySQL and the backend connection):

```
MYSQL_ROOT_PASSWORD=change-this-local-password
MYSQL_DATABASE=tms_db
ROOT_PASS=change-this-local-password
REPL_USER=repl
REPL_PASS=change-this-replication-password

ConnectionStrings__DefaultConnection=Server=localhost;Port=3306;Database=tms_db;User=app;Password=change-this-app-password;
Jwt__Key=replace-with-a-random-secret-at-least-32-characters-long
Jwt__Issuer=MichelinTMS
Jwt__Audience=MichelinTMSUsers
Jwt__ExpiresInMinutes=60
```

**Frontend `.env`**:

```
API_PROXY_TARGET=https://localhost:7084
```

> ⚠️ Don't commit a real `.env` file with actual passwords/secrets — use `.env.example` as a template.

---

## 🔑 Authentication

- Registration goes through **email verification**: the user is first stored as a `PendingUserRegistration`, receives a code by email, and only becomes a real `User` after calling `verify-email`.
- Emails are sent by a background service that tries up to three times, so registration does not wait for the mail server. Failures are written to the log.
- Every request checks that the account is active and still has the role from its token. After a role change the user must log in again.
- Login (`/login`) issues a **JWT token**, sent either as an `Authorization: Bearer <token>` header or as an `authToken` cookie (`HttpOnly`, `Secure`, `SameSite=Strict`). Because of `SameSite=Strict`, the frontend and the API must be served from the same site in production.
- Passwords are stored hashed using **BCrypt**.
- Sensitive routes (login/register) are protected by a rate-limiting policy (10 requests/min per IP address).
- A verification code allows 5 attempts. Requesting a new code does not reset the count; after that the user registers again once the code expires.
- Login takes the same work for unknown usernames and wrong passwords, so response time does not reveal which accounts exist.

---

## 🧪 Tests

```bash
cd backend
dotnet test tests/TMS.UnitTests
dotnet test tests/TMS.IntegrationTests   # needs Docker running
```

- **Unit tests** cover login, registration, email verification, stock checks and tyre management rules.
- **Integration tests** start a temporary MySQL container, apply the migrations and call the real API: registration to login, attempt and rate limits, role access, and production to sale to stock report, parallel sales, access after deactivation, and requests through a proxy.

---

## ⚠ Known Limitations

- The backend reads and writes only through the master; the replicas are not used for reads yet.
- Verification emails wait in memory. If the API restarts before one is sent, the user has to request a new code.
- Deactivated tyres are left out of the stock report together with their sales. The sales stay visible in the sales history.

---

## 🤝 Contributing

1. Fork the repository
2. Create a new branch (`git checkout -b feature/feature-name`)
3. Commit your changes (`git commit -m "Add new feature"`)
4. Push the branch (`git push origin feature/feature-name`)
5. Open a Pull Request

---

**Repository:** [github.com/Dobi04/TMS-Project](https://github.com/Dobi04/TMS-Project)
