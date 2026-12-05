# HelpDesk360

Enterprise customer-support ticketing platform built incrementally using **.NET 10 LTS**, **ASP.NET Core Web API**, **PostgreSQL**, **Entity Framework Core**, and **React + TypeScript**.

## Current Status

- **Milestone 1–3 (Complete): Ticketing, SLA & Durable Clock, SignalR Live Chat, Email Integration & Key Vault**
  - Clean Architecture solution (`Contracts`, `Domain`, `Application`, `Infrastructure`, `API`, `Functions`)
  - Domain model & PostgreSQL EF Core migrations (`InitialCreate`, `AddTicketNumberSequence`, `AddOutboxMetadataAndProcessedEvents`, `AddChatSessionsAndMessages`)
  - ASP.NET Core Identity + JWT Bearer authentication & role/resource authorization (`Customer`, `SupportAgent`, `TeamLead`)
  - Versioned event contracts (`HelpDesk360.Contracts.Events`), transactional Outbox + retry/dead-lettering (`OutboxProcessor`), and idempotent consumers (`ProcessedEvents`)
  - Nearing-breach & breach escalation engine (`ISlaEscalationService`), `GET /api/v1/escalations`, `POST /api/v1/escalations/{id}/acknowledge`, and Azure Durable Functions `.NET` isolated SLA orchestrator (`src/HelpDesk360.Functions`) with local dev monitor fallback
  - Real-time SignalR chat (`/hubs/chat`, `/api/v1/chats`) with persisted chat history, ticket association/conversion, Customer Live Chat Widget, and Agent Chat Inbox
  - Email delivery adapter (`IEmailSender`: `LoggingEmailSender` locally, `SmtpEmailSender` + Azure Key Vault `KeyVault:VaultUri` via Managed Identity in Azure)
  - See [Event Contracts & Durable SLA Clock](docs/event-contracts.md), [M1 Implementation Plan](docs/m1-implementation-plan.md), and [Database Design](docs/database-design.md)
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
