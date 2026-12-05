using HelpDesk360.Application.Abstractions;

namespace HelpDesk360.API.HostedServices;

public sealed class OutboxPublisherHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxPublisherHostedService> _logger;
    private readonly TimeSpan _pollInterval;

    public OutboxPublisherHostedService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<OutboxPublisherHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        var seconds = int.TryParse(configuration["Messaging:OutboxPollSeconds"], out var parsed) && parsed > 0
            ? parsed
            : 5;
        _pollInterval = TimeSpan.FromSeconds(seconds);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
                await processor.ProcessPendingAsync(50, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in OutboxPublisherHostedService loop.");
            }

            await Task.Delay(_pollInterval, stoppingToken);
        }
    }
}

public sealed class LocalSlaMonitorHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LocalSlaMonitorHostedService> _logger;
    private readonly TimeSpan _pollInterval;

    public LocalSlaMonitorHostedService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<LocalSlaMonitorHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        var seconds = int.TryParse(configuration["SlaClock:LocalPollSeconds"], out var parsed) && parsed > 0
            ? parsed
            : 30;
        _pollInterval = TimeSpan.FromSeconds(seconds);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var escalationService = scope.ServiceProvider.GetRequiredService<ISlaEscalationService>();
                await escalationService.EvaluatePendingSlasAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in LocalSlaMonitorHostedService loop.");
            }

            await Task.Delay(_pollInterval, stoppingToken);
        }
    }
}
