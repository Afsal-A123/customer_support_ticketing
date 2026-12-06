# HelpDesk360

Enterprise customer-support ticketing platform built incrementally using **.NET 10 LTS**, **ASP.NET Core Web API**, **PostgreSQL**, **Entity Framework Core**, and **React + TypeScript**.

## Current Status

- **Milestone 1–4 (Complete): Ticketing, SLA & Durable Clock, SignalR Live Chat, Email & Key Vault, Knowledge Base, RAG & Grounded AI Assistance**
  - Clean Architecture solution (`Contracts`, `Domain`, `Application`, `Infrastructure`, `API`, `Functions`)
  - Domain model & PostgreSQL EF Core migrations (`InitialCreate`, `AddTicketNumberSequence`, `AddOutboxMetadataAndProcessedEvents`, `AddChatSessionsAndMessages`, `AddKnowledgeBaseAndAiDrafts`)
  - ASP.NET Core Identity + JWT Bearer authentication & role/resource authorization (`Customer`, `SupportAgent`, `TeamLead`)
  - Versioned event contracts (`HelpDesk360.Contracts.Events`), transactional Outbox + retry/dead-lettering (`OutboxProcessor`), and idempotent consumers (`ProcessedEvents`)
  - Nearing-breach & breach escalation engine (`ISlaEscalationService`), `GET /api/v1/escalations`, `POST /api/v1/escalations/{id}/acknowledge`, and Azure Durable Functions `.NET` isolated SLA orchestrator (`src/HelpDesk360.Functions`) with local dev monitor fallback
  - Real-time SignalR chat (`/hubs/chat`, `/api/v1/chats`) with persisted chat history, ticket association/conversion, Customer Live Chat Widget, and Agent Chat Inbox
  - Email delivery adapter (`IEmailSender`: `LoggingEmailSender` locally, `SmtpEmailSender` + Azure Key Vault `KeyVault:VaultUri` via Managed Identity in Azure)
  - Knowledge Base management & RAG search (`/api/v1/knowledge/articles`, `/api/v1/knowledge/articles/search`) with overlapping text chunking (`KnowledgeTextChunker`), hybrid lexical + cosine-vector indexing (`LocalKnowledgeSearchIndex` / Azure AI Search adapter seam), and draft/published/archived lifecycle
  - Grounded AI reply draft generation (`POST /api/v1/tickets/{id}/ai-drafts`) and advisory-only SLA risk scoring (`GET /api/v1/tickets/{id}/ai-risk`) with prompt-injection sanitization (`AiSafetyGuard`), internal-note exclusion, citation verification, `AiDraftAudits` persistence, and human-in-the-loop review in the React UI
  - Security & Quality Hardening: rate limiting (`auth` and `ai` fixed-window policies), defensive HTTP security headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, HSTS), full Section 17 E2E Demo Scenario integration test, multi-stage Dockerfiles (`API`, `Functions`, `frontend`), and GitHub Actions CI/CD workflows (`.github/workflows/ci.yml`, `.github/workflows/deploy-azure.yml`)
  - Cloud Adapters & Azure IaC Delivery: config-driven `AzureOpenAiDraftGenerator`, `AzureOpenAiEmbeddingGenerator`, and `AzureAiSearchIndex` (activating when `AzureOpenAI:Enabled` / `AzureSearch:Enabled` are configured alongside Key Vault Managed Identity, defaulting to local adapters with zero credentials), Bicep IaC templates in [infra/](infra/README.md), and architecture diagrams in [Architecture Diagrams](docs/architecture.md)
  - See [Architecture Diagrams](docs/architecture.md), [Azure Bicep Guide](infra/README.md), [Event Contracts & Durable SLA Clock](docs/event-contracts.md), [M1 Implementation Plan](docs/m1-implementation-plan.md), and [Database Design](docs/database-design.md)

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

### 5. Run Full Stack with Docker Compose

Build and start PostgreSQL, the ASP.NET Core API, and the Nginx-served React frontend:

```bash
docker compose --profile fullstack up --build -d
```

- Frontend (Nginx): `http://localhost:3000` (proxies `/api`, `/health`, and `/hubs` to the API container)
- Backend API: `http://localhost:5080`

### 6. CI/CD Workflows

- **Pull Requests / `main` CI** ([.github/workflows/ci.yml](.github/workflows/ci.yml)): restores, builds, and runs Architecture, Unit, and Integration tests for `.NET`, builds the React TypeScript frontend, and verifies multi-stage Docker image builds.
- **Azure Deployment Template** ([.github/workflows/deploy-azure.yml](.github/workflows/deploy-azure.yml)): manual `workflow_dispatch` OIDC deployment template (`staging`/`production`) requiring explicit GitHub Environment configuration before targeting live Azure resources.

### 7. Azure Cloud Deployment (Bicep IaC & Cloud Adapters)

Infrastructure templates live under [infra/main.bicep](infra/main.bicep) (see [infra/README.md](infra/README.md) for `what-if` and Key Vault secret names). Paid cloud services (`AzureOpenAI`, `AzureSearch`, Container Apps, PostgreSQL Flexible Server, Service Bus) are never provisioned automatically; local development runs end-to-end with zero cloud credentials.
