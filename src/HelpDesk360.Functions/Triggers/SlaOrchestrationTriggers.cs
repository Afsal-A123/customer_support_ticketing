using System.Text.Json;
using HelpDesk360.Functions.Models;
using HelpDesk360.Functions.Orchestrators;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Functions.Triggers;

public sealed class SlaOrchestrationTriggers
{
    private readonly ILogger<SlaOrchestrationTriggers> _logger;

    public SlaOrchestrationTriggers(ILogger<SlaOrchestrationTriggers> logger)
    {
        _logger = logger;
    }

    [Function("StartTicketSlaOrchestration")]
    public async Task<HttpResponseData> StartAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "sla/orchestrations")] HttpRequestData req,
        [DurableClient] DurableTaskClient client,
        CancellationToken cancellationToken)
    {
        var input = await JsonSerializer.DeserializeAsync<TicketSlaWorkflowInput>(
            req.Body,
            new JsonSerializerOptions(JsonSerializerDefaults.Web),
            cancellationToken);

        if (input is null || input.TicketId == Guid.Empty)
        {
            var bad = req.CreateResponse(System.Net.HttpStatusCode.BadRequest);
            await bad.WriteStringAsync("Valid TicketSlaWorkflowInput payload is required.", cancellationToken);
            return bad;
        }

        var instanceId = $"ticket-sla-{input.TicketId:N}-v{input.WorkflowVersion}";
        await client.ScheduleNewOrchestrationInstanceAsync(
            nameof(TicketSlaOrchestrator.RunTicketSlaClock),
            input,
            new Microsoft.DurableTask.StartOrchestrationOptions { InstanceId = instanceId },
            cancellationToken);

        _logger.LogInformation(
            "Started Durable SLA orchestration {InstanceId} for Ticket={TicketId} CorrelationId={CorrelationId}",
            instanceId,
            input.TicketId,
            input.CorrelationId);

        var response = req.CreateResponse(System.Net.HttpStatusCode.Accepted);
        await response.WriteAsJsonAsync(new { instanceId }, cancellationToken);
        return response;
    }

    [Function("SupersedeTicketSlaOrchestration")]
    public async Task<HttpResponseData> SupersedeAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "sla/orchestrations/{instanceId}/supersede")] HttpRequestData req,
        string instanceId,
        [DurableClient] DurableTaskClient client,
        CancellationToken cancellationToken)
    {
        await client.RaiseEventAsync(
            instanceId,
            TicketSlaOrchestrator.SupersededEventName,
            true,
            cancellationToken);

        var response = req.CreateResponse(System.Net.HttpStatusCode.Accepted);
        return response;
    }
}
