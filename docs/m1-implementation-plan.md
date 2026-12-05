# HelpDesk360 — Milestone 1 Implementation Plan & Analysis

## 1. Plan Analysis Summary

### Strengths of the Master Brief
- **Incremental Modular Monolith**: Starting with Clean Architecture (`Domain`, `Application`, `Infrastructure`, `API`, `Contracts`) avoids premature distributed-systems overhead while keeping module boundaries crisp for Milestone 2 extraction (`Ticket`, `Agent`, `SLA`).
- **Security & Auditability First**: ASP.NET Core Identity + JWT Bearer auth, resource-level authorization, explicit internal vs. public reply separation, and append-only `AuditLogs` + `OutboxMessages`.
- **Cloud-Agnostic Local Dev**: Isolating cloud adapters (Service Bus, Durable Functions, Key Vault, Azure OpenAI, Azure AI Search) behind interfaces ensures M1–M4 run locally with PostgreSQL and local adapters.

### Identified Assumptions, Risks & Open Decisions
| Category | Item | Decision / Mitigation |
| --- | --- | --- |
| **Database** | PostgreSQL 17 locally or via Docker Compose (`postgres:17-alpine`) | Provide `docker-compose.yml` for PostgreSQL + support local Homebrew PostgreSQL connection strings via `appsettings.Development.json` / environment variables. |
| **Auth Tokens** | Short-lived JWT access tokens + optional refresh token rotation | Implement short-lived JWT access tokens (e.g., 15–60 min) in Slice 1; add refresh token persistence (`RefreshTokens` table) before M1 completion if session renewal is required. |
| **SLA Pause & Reopen** | Waiting-for-customer pause behavior & reopen SLA cycle | Model `PausedAtUtc` and `TotalPausedSeconds` on `TicketSlaInstance` and document the reopen rule: reopening resumes resolution clock with an optional minimum grace period if already past due. |
| **Round-Robin Concurrency** | Concurrent ticket creation selecting the same agent | Use PostgreSQL row-level locking (`SELECT ... FOR UPDATE` on `AssignmentStates`) or optimistic concurrency token (`xmin` / `RowVersion`) inside the creation transaction. |
| **File Storage (M1)** | Attachment storage before Azure Blob Storage | Store attachments via `IFileStorageService` backed by a local directory outside `wwwroot` in M1, with strict extension/MIME/size validation. |
| **Identity Seeding** | Initial Team Lead & Default Priorities/SLAs | Seed roles (`Customer`, `SupportAgent`, `TeamLead`), default priorities (`Critical`, `High`, `Medium`, `Low`), and sample SLA policies idempotently in Development; never hardcode production credentials. |

---

## 2. Proposed Solution & Repository Structure

```text
HelpDesk360/
├── README.md
├── HelpDesk360.sln
├── global.json                        # Pins .NET 10 SDK (10.0.401, rollForward: latestMinor)
├── .editorconfig
├── .gitignore
├── docker-compose.yml                 # Local PostgreSQL 17 (+ pgAdmin optional profile)
├── docs/
│   ├── m1-implementation-plan.md
│   └── database-design.md
├── src/
│   ├── HelpDesk360.Contracts/         # Shared DTOs, API contracts, future M2 versioned events
│   ├── HelpDesk360.Domain/            # Pure entities, enums, domain exceptions, core interfaces
│   ├── HelpDesk360.Application/       # Use cases, abstractions, FluentValidation validators
│   ├── HelpDesk360.Infrastructure/    # EF Core (Npgsql), Identity, JWT provider, persistence
│   └── HelpDesk360.API/               # Composition root, controllers, middleware, health checks
├── tests/
│   ├── HelpDesk360.UnitTests/
│   ├── HelpDesk360.IntegrationTests/
│   └── HelpDesk360.ArchitectureTests/
├── frontend/                          # React + TypeScript + Vite + Tailwind CSS
└── postman/                           # HelpDesk360.postman_collection.json (added with ticket APIs)
```

---

## 3. Milestone 1 Vertical Slice Checklist

### Slice 1: Foundation & Authentication (Completed)
- [x] Inspect workspace and verify `.NET 10.0.401`, `Node v24`, `PostgreSQL 17`
- [x] Solution scaffolding (`HelpDesk360.sln`, `global.json`, `.editorconfig`, `.gitignore`, `docker-compose.yml`)
- [x] Domain layer: enums (`TicketStatus`, `TicketChannel`, `ReplyVisibility`, `EscalationType`), base entity/audit primitives, core M1 entities
- [x] Infrastructure layer: `AppDbContext` (PostgreSQL + ASP.NET Core Identity), entity configurations, initial EF Core migration, JWT token generator
- [x] Application layer: `AuthService` (register customer, login, current user profile), FluentValidation validators, custom exceptions
- [x] API layer: `AuthController` (`/api/v1/auth/register`, `/api/v1/auth/login`), `UsersController` (`/api/v1/users/me`), `/health` endpoint (with PostgreSQL check), ProblemDetails middleware, OpenAPI/Swagger UI
- [x] Seed data (roles, priorities, default SLA policies, optional dev demo accounts via config)
- [x] Frontend foundation: Vite + React + TypeScript + Tailwind CSS, auth context, Login & Register screens, role-based shell
- [x] Tests: Unit tests, Integration tests (`WebApplicationFactory`), Architecture tests

### Slice 2: Ticket Creation, Priorities & Resource Authorization (Completed)
- [x] `GET /api/v1/priorities` and `POST /api/v1/tickets` (transactional ticket + SLA instance + audit + outbox)
- [x] Unique human-readable ticket numbers (`HD-YYYY-NNNNN` backed by PostgreSQL sequence `ticket_number_seq`)
- [x] `GET /api/v1/tickets/mine`, `GET /api/v1/tickets/{id}` with resource-based authorization
- [x] Customer Portal UI: Ticket creation form, My Tickets list, and Ticket Detail view

### Slice 3: Round-Robin Assignment & Agent Queue (Completed)
- [x] Team & Agent management endpoints (`/api/v1/teams`, `/api/v1/teams/{id}/agents`, `/api/v1/agents/{id}`)
- [x] Concurrency-safe `AssignmentState` round-robin assignment + unassigned fallback + Team Lead escalation/queue
- [x] `GET /api/v1/agents/me/tickets`, `GET /api/v1/tickets`, `POST /api/v1/tickets/{id}/assignments`
- [x] Agent Workspace UI & Team Lead team/agent management views

### Slice 4: Conversation, Internal Notes, Attachments & Lifecycle (Completed)
- [x] `POST /api/v1/tickets/{id}/replies`, `GET /api/v1/tickets/{id}/replies`, `POST /api/v1/tickets/{id}/internal-notes`
- [x] Strict visibility filtering (Customers never receive `Internal` notes)
- [x] Attachment upload/download with size/MIME/extension checks (`IFileStorageService` / `LocalFileStorageService`)
- [x] Status transitions: `PATCH /api/v1/tickets/{id}/status`, `POST /api/v1/tickets/{id}/resolve`, `POST /api/v1/tickets/{id}/reopen`
- [x] First-response and resolution SLA completion, pause/resume, and reopen policy (`SlaLifecycleCalculator`)

### Slice 5: SLA Policies, Reports, Postman & M1 Hardening (Completed)
- [x] `GET/POST/PUT /api/v1/sla-policies`
- [x] Reporting endpoints (`/api/v1/reports/dashboard`, `/sla-breaches`, `/at-risk`, `/agent-performance`)
- [x] Team Lead Console UI (dashboard, SLA policies, team/agent management, breach & at-risk reports)
- [x] Postman collection (`postman/HelpDesk360.postman_collection.json`) & M1 end-to-end verification
