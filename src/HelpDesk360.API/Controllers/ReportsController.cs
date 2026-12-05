using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/reports")]
[Authorize(Roles = RoleNames.TeamLead)]
public sealed class ReportsController : ControllerBase
{
    private readonly IReportService _reportService;

    public ReportsController(IReportService reportService)
    {
        _reportService = reportService;
    }

    [HttpGet("dashboard")]
    [ProducesResponseType<DashboardReportDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardReportDto>> GetDashboard(
        [FromQuery] ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var report = await _reportService.GetDashboardAsync(User.GetUserId(), filter, cancellationToken);
        return Ok(report);
    }

    [HttpGet("sla-breaches")]
    [ProducesResponseType<IReadOnlyList<SlaBreachItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SlaBreachItemDto>>> GetSlaBreaches(
        [FromQuery] ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var breaches = await _reportService.GetBreachesAsync(User.GetUserId(), filter, cancellationToken);
        return Ok(breaches);
    }

    [HttpGet("at-risk")]
    [ProducesResponseType<IReadOnlyList<AtRiskTicketDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AtRiskTicketDto>>> GetAtRisk(
        [FromQuery] ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var atRisk = await _reportService.GetAtRiskAsync(User.GetUserId(), filter, cancellationToken);
        return Ok(atRisk);
    }

    [HttpGet("agent-performance")]
    [ProducesResponseType<IReadOnlyList<AgentPerformanceDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AgentPerformanceDto>>> GetAgentPerformance(
        [FromQuery] ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var performance = await _reportService.GetAgentPerformanceAsync(User.GetUserId(), filter, cancellationToken);
        return Ok(performance);
    }
}
