# HelpDesk360 Architecture Diagrams

## 1. Clean Architecture & Adapter Seams

```mermaid
flowchart TB
    React["React + TypeScript SPA (Vite / Nginx)"] -->|"REST JSON + SignalR (/api/v1, /hubs/chat)"| API["HelpDesk360.API (ASP.NET Core 10)"]
    API --> Application["HelpDesk360.Application (Use Cases & Validators)"]
    API --> Infrastructure["HelpDesk360.Infrastructure (EF Core + Cloud/Local Adapters)"]
    Application --> Domain["HelpDesk360.Domain (Entities, SLA Rules, AiSafetyGuard, KnowledgeTextChunker)"]
    Application --> Contracts["HelpDesk360.Contracts (DTOs & Versioned Events)"]
    Infrastructure --> Application
    Infrastructure --> Domain
    Infrastructure --> Contracts

    Functions["HelpDesk360.Functions (.NET Isolated Durable Worker)"] --> Application
    Functions --> Infrastructure

    Infrastructure -->|"PostgreSQL"| DB[("PostgreSQL 17 / Flexible Server")]
    Infrastructure -->|"Config Switch: AzureOpenAI:Enabled"| OAI["AzureOpenAiDraftGenerator / LocalGroundedAiDraftGenerator"]
    Infrastructure -->|"Config Switch: AzureSearch:Enabled"| Search["AzureAiSearchIndex / LocalKnowledgeSearchIndex"]
    Infrastructure -->|"Config Switch: Email:Provider"| Email["SmtpEmailSender / LoggingEmailSender"]
    API -->|"KeyVault:VaultUri"| KV["Azure Key Vault (Managed Identity)"]
```

## 2. Outbox & Durable SLA Escalation Flow

```mermaid
sequenceDiagram
    participant C as Customer
    participant API as HelpDesk360.API
    participant DB as PostgreSQL (Outbox + SLA)
    participant DF as Durable SLA Orchestrator
    participant Esc as ISlaEscalationService

    C->>API: POST /api/v1/tickets
    API->>DB: Save Ticket, Round-Robin Assignment, TicketSlaInstance, OutboxMessage
    API->>DF: Schedule TicketSlaOrchestrator(ticketId, workflowVersion)
    DF->>DF: Durable Timer until Warning Threshold
    DF->>Esc: EvaluateNearingBreachAsync(ticketId, expectedWorkflowVersion)
    alt Active & Unresponded & Matching Version
        Esc->>DB: Insert TicketEscalation + OutboxMessage (TicketNearingBreachEvent)
    else Resolved / Superseded / Responded
        Esc-->>DF: Skip (No stale warning)
    end
```

## 3. Grounded RAG & AI Safety Pipeline

```mermaid
flowchart LR
    KB["Team Lead Publishes KB Article"] --> Chunker["KnowledgeTextChunker (500 chars / 100 overlap)"]
    Chunker --> Emb["IEmbeddingGenerator"]
    Emb --> Index["IKnowledgeSearchIndex (Published Chunks Only)"]

    Req["Agent Requests Draft (POST /ai-drafts)"] --> Filter["Exclude Internal Notes & Other Customers"]
    Filter --> Guard["AiSafetyGuard (Redact Injection & Escape Markup)"]
    Guard --> Query["Hybrid Lexical + Vector Search (topK=3)"]
    Index --> Query
    Query --> LLM["IAiDraftGenerator (Untrusted-Data Prompt Isolation)"]
    LLM --> Verify["Verify CitedArticleIds Against Retrieved Chunks"]
    Verify --> Audit["Persist AiDraftAudit + AuditLog"]
    Audit --> Human["Display Draft & Sources in Agent UI (Requires Explicit Send)"]
```
