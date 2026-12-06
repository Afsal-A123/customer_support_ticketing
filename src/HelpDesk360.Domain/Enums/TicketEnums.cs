namespace HelpDesk360.Domain.Enums;

public enum TicketStatus
{
    Open = 0,
    Assigned = 1,
    InProgress = 2,
    WaitingForCustomer = 3,
    Resolved = 4,
    Closed = 5,
    Reopened = 6
}

public enum TicketChannel
{
    Web = 0,
    Email = 1,
    Chat = 2
}

public enum ReplyVisibility
{
    Public = 0,
    Internal = 1
}

public enum EscalationType
{
    NearingBreach = 0,
    Breached = 1,
    Manual = 2
}

public enum ChatSessionStatus
{
    Active = 0,
    ConvertedToTicket = 1,
    Closed = 2
}

public enum KnowledgeArticleStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2
}
