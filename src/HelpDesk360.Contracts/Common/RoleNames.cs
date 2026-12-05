namespace HelpDesk360.Contracts.Common;

/// <summary>
/// Canonical application role names.
/// </summary>
public static class RoleNames
{
    public const string Customer = "Customer";
    public const string SupportAgent = "SupportAgent";
    public const string TeamLead = "TeamLead";

    public static readonly IReadOnlyList<string> All =
    [
        Customer,
        SupportAgent,
        TeamLead
    ];
}
