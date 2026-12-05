# HelpDesk360

Enterprise customer-support ticketing platform built incrementally using **.NET 10 LTS**, **ASP.NET Core Web API**, **PostgreSQL**, **Entity Framework Core**, and **React + TypeScript**.

## Current Status

- **Milestone 1 (Complete — Slices 1–5): Core Ticketing, Assignment, SLA, Conversation & Reports**
  - Clean Architecture solution (`Contracts`, `Domain`, `Application`, `Infrastructure`, `API`)
  - Domain model & PostgreSQL EF Core migrations (`InitialCreate`, `AddTicketNumberSequence`)
  - ASP.NET Core Identity + JWT Bearer authentication & role/resource authorization (`Customer`, `SupportAgent`, `TeamLead`)
  - Auth & Metadata: `/api/v1/auth/register`, `/api/v1/auth/login`, `/api/v1/users/me`, `/api/v1/priorities`, `GET/POST/PUT /api/v1/sla-policies`
  - Ticketing, Assignment & Lifecycle: `POST /api/v1/tickets`, `GET /api/v1/tickets/mine`, `GET /api/v1/tickets`, `GET /api/v1/tickets/{id}`, `POST /api/v1/tickets/{id}/assignments`, `PATCH /api/v1/tickets/{id}/status`, `POST /api/v1/tickets/{id}/resolve`, `POST /api/v1/tickets/{id}/reopen`
  - Conversation & Attachments: `GET/POST /api/v1/tickets/{id}/replies`, `POST /api/v1/tickets/{id}/internal-notes`, `POST /api/v1/tickets/{id}/attachments`, `GET /api/v1/tickets/{id}/attachments/{attachmentId}`
  - Teams, Agents & Reports: `GET/POST /api/v1/teams`, `GET/POST /api/v1/teams/{id}/agents`, `PATCH /api/v1/agents/{id}`, `GET /api/v1/agents/me/tickets`, `GET /api/v1/reports/{dashboard,sla-breaches,at-risk,agent-performance}`
  - Health checks (`/health`, `/health/live`), OpenAPI/Swagger UI (`/swagger`), and [Postman Collection](postman/HelpDesk360.postman_collection.json)
  - React + TypeScript + Vite + Tailwind CSS frontend with Customer Portal, Support Agent workspace, and Team Lead SLA/Reports console
  - Unit, Integration (`WebApplicationFactory`), and Clean Architecture tests
- See [M1 Implementation Plan](docs/m1-implementation-plan.md) and [Database Design](docs/database-design.md) for details and upcoming vertical slices.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/) (`10.0.401` via `global.json`)
- [Node.js 24+](https://nodejs.org/) & `npm`
- PostgreSQL 17 (via Docker Compose or local installation)

## Local Development Setup

### 1. Start PostgreSQL

Using Docker Compose:

```bash
cp .env.example .env
docker compose up -d postgres
```

Or ensure a local PostgreSQL 17 instance is running and matching the `ConnectionStrings:DefaultConnection` in `src/HelpDesk360.API/appsettings.Development.json` (or via `dotnet user-secrets` / environment variables).

### 2. Run the Backend API

```bash
dotnet restore HelpDesk360.sln
dotnet build HelpDesk360.sln
dotnet run --project src/HelpDesk360.API
```

On startup in Development, EF Core migrations are applied automatically and default roles (`Customer`, `SupportAgent`, `TeamLead`), priorities (`Critical`, `High`, `Medium`, `Low`), and default SLA policies are seeded.

- Swagger UI: `http://localhost:5000/swagger` (or the port printed in console)
- OpenAPI JSON: `/openapi/v1.json`
- Health check: `/health` and `/health/live`

### 3. Run the Frontend

```bash
cd frontend
npm install
npm run dev
```

Frontend runs at `http://localhost:5173` and proxies `/api` and `/health` requests to `http://localhost:5000`.

### 4. Run Tests

```bash
dotnet test HelpDesk360.sln
```

Build frontend production bundle:

```bash
cd frontend && npm run build
```
