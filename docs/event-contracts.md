# HelpDesk360 — Event Contracts & Durable SLA Clock (Milestone 2)

## 1. Versioned Event Contracts

Defined in [TicketEvents.cs](../src/HelpDesk360.Contracts/Events/TicketEvents.cs). Every event implements `IIntegrationEvent` with:
- `EventId` (`Guid`) — unique identifier used for consumer idempotency
- `SchemaVersion` (`int`, currently `1`)
- `CorrelationId` (`Guid`) — distributed tracing correlation
- `CausationId` (`Guid?`)
- `OccurredAtUtc` (`DateTimeOffset`)

| Event | Producer | Purpose |
| --- | --- | --- |
| `TicketCreatedEvent` | `TicketWorkflowStore` | Ticket created with initial SLA deadlines |
| `TicketAssignedEvent` | `TicketWorkflowStore` | Ticket auto-assigned or manually reassigned |
| `TicketReplyAddedEvent` | `TicketConversationWorkflowStore` | Public customer/agent reply added |
| `TicketStatusChangedEvent` | `TicketConversationWorkflowStore` | Lifecycle state transition |
| `TicketNearingBreachEvent` | `SlaEscalationService` | SLA approaching deadline within warning threshold |
| `SlaBreachedEvent` | `SlaEscalationService` | SLA deadline elapsed without completion |
| `TicketResolvedEvent` | `TicketConversationWorkflowStore` | Ticket resolved with SLA outcome |
| `TicketReopenedEvent` | `TicketConversationWorkflowStore` | Ticket reopened with incremented `WorkflowVersion` |

## 2. Outbox & Idempotency Flow

1. Business state, `AuditLog`, and `OutboxMessage` are persisted inside the same database transaction.
2. `OutboxPublisherHostedService` invokes `OutboxProcessor` to publish pending messages through `IEventBusPublisher` (`InProcessEventBus` locally; pluggable for Azure Service Bus).
3. Failed publishes increment `RetryCount`, store `LastError`, and mark `DeadLetteredAtUtc` after `MaxRetries = 5`.
4. Consumers (such as `IdempotentAuditEventConsumer`) record `(EventId, ConsumerName)` in `ProcessedEvents` so duplicate deliveries are safely skipped.

## 3. Durable Functions SLA Clock

Implemented in [src/HelpDesk360.Functions](../src/HelpDesk360.Functions):
- **Orchestrator**: `RunTicketSlaClock` in [TicketSlaOrchestrator.cs](../src/HelpDesk360.Functions/Orchestrators/TicketSlaOrchestrator.cs) uses deterministic `context.CurrentUtcDateTime` and `context.CreateTimer(...)`, plus `WaitForExternalEvent("SlaSuperseded")` so resolved or reopened tickets never emit stale warnings.
- **Activities**: `EvaluateNearingBreachActivity` and `EvaluateBreachActivity` call `ISlaEscalationService` to re-check authoritative PostgreSQL state before escalating or notifying.
- **Local Development**: `LocalSlaMonitorHostedService` runs the same `ISlaEscalationService` evaluation loop locally without requiring Azure Functions Core Tools or Azure credentials.
