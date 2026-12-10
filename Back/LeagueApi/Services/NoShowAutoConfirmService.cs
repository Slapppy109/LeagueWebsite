namespace LeagueApi.Services;

/// <summary>Every 15 minutes, confirms no-show reports that are older than 48 hours and weren't disputed.</summary>
public class NoShowAutoConfirmService(IServiceScopeFactory scopes, ILogger<NoShowAutoConfirmService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var workflow = scope.ServiceProvider.GetRequiredService<MatchWorkflow>();
                var confirmed = await workflow.AutoConfirmDueNoShowsAsync(stoppingToken);
                if (confirmed > 0) logger.LogInformation("Auto-confirmed {Count} no-show result(s).", confirmed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // e.g. the database isn't created yet: try again next time.
                logger.LogWarning(ex, "No-show auto-confirm run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
