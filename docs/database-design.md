# HelpDesk360 — Initial Database Design (M1 Foundation)

All primary keys use `uuid` (`Guid`), and all timestamps use `timestamp with time zone` (`DateTimeOffset` in UTC).

## Entity Relationship Diagram

```mermaid
erDiagram
    AspNetUsers ||--o| Customers : "profile"
    AspNetUsers ||--o| Agents : "profile"
    Teams ||--o{ Agents : "contains"
    Teams ||--o| AssignmentStates : "round-robin cursor"
    Customers ||--o{ Tickets : "creates"
    Agents ||--o{ Tickets : "assigned to"
    Priorities ||--o{ Tickets : "classifies"
    Priorities ||--o{ SlaPolicies : "configures"
    Tickets ||--|| TicketSlaInstances : "tracks SLA"
    Tickets ||--o{ TicketReplies : "conversation"
    Tickets ||--o{ TicketAttachments : "files"
    TicketReplies ||--o{ TicketAttachments : "reply files"
    Tickets ||--o{ TicketAssignments : "history"
    Agents ||--o{ TicketAssignments : "assigned"
    Tickets ||--o{ TicketEscalations : "escalated"

    AspNetUsers {
        uuid Id PK
        string Email
        string DisplayName
        bool IsActive
        datetime CreatedAtUtc
    }

    Customers {
        uuid Id PK
        uuid UserId FK
        string CompanyName
        string PhoneNumber
        datetime CreatedAtUtc
    }

    Teams {
        uuid Id PK
        string Name
        uuid TeamLeadUserId FK
        bool IsActive
        datetime CreatedAtUtc
    }

    Agents {
        uuid Id PK
        uuid UserId FK
        uuid TeamId FK
        bool IsAvailable
        int MaxConcurrentTickets
        datetime CreatedAtUtc
    }

    Priorities {
        uuid Id PK
        string Name
        int SortOrder
        bool IsActive
    }

    SlaPolicies {
        uuid Id PK
        uuid PriorityId FK
        int FirstResponseMinutes
        int ResolutionMinutes
        int WarningThresholdMinutes
        bool IsActive
        datetime CreatedAtUtc
    }

    Tickets {
        uuid Id PK
        string TicketNumber UK
        uuid CustomerId FK
        uuid AssignedAgentId FK
        uuid PriorityId FK
        string Category
        string Subject
        string Description
        string Status
        string Channel
        datetime CreatedAtUtc
        datetime UpdatedAtUtc
        datetime ResolvedAtUtc
    }

    TicketSlaInstances {
        uuid Id PK
        uuid TicketId FK
        string PolicySnapshotJson
        datetime ResponseDueAtUtc
        datetime ResolutionDueAtUtc
        datetime FirstRespondedAtUtc
        datetime ResolvedAtUtc
        bool IsResponseBreached
        bool IsResolutionBreached
        datetime PausedAtUtc
        int TotalPausedSeconds
        int WorkflowVersion
    }

    TicketReplies {
        uuid Id PK
        uuid TicketId FK
        uuid SenderUserId FK
        string Message
        string Visibility
        datetime CreatedAtUtc
    }

    TicketAttachments {
        uuid Id PK
        uuid TicketId FK
        uuid ReplyId FK
        string FileName
        string ContentType
        long SizeBytes
        string StorageKey
        datetime CreatedAtUtc
    }

    TicketAssignments {
        uuid Id PK
        uuid TicketId FK
        uuid AgentId FK
        uuid AssignedByUserId FK
        string Reason
        datetime AssignedAtUtc
        datetime UnassignedAtUtc
    }

    AssignmentStates {
        uuid Id PK
        uuid TeamId FK
        uuid LastAssignedAgentId
        datetime UpdatedAtUtc
    }

    TicketEscalations {
        uuid Id PK
        uuid TicketId FK
        uuid TeamLeadUserId FK
        string EscalationType
        string Reason
        datetime CreatedAtUtc
        datetime AcknowledgedAtUtc
    }

    AuditLogs {
        uuid Id PK
        uuid AggregateId
        string EventType
        uuid ActorUserId
        jsonb PayloadJson
        datetime CreatedAtUtc
    }

    OutboxMessages {
        uuid Id PK
        string EventType
        jsonb PayloadJson
        datetime CreatedAtUtc
        datetime ProcessedAtUtc
        int RetryCount
        string LastError
    }
```
