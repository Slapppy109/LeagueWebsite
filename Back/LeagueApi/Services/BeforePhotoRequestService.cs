namespace LeagueApi.Services;

/// <summary>
/// When the API starts and then every 15 minutes, asks players in newly active phases for their before photo
/// (see BeforePhotoRequests). So a phase that a manager switches to Active is picked up within 15 minutes.
/// </summary>
public class BeforePhotoRequestService(IServiceScopeFactory scopes, ILogger<BeforePhotoRequestService> logger) : BackgroundService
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
                var created = await scope.ServiceProvider.GetRequiredService<BeforePhotoRequests>().SyncAsync(stoppingToken);
                if (created > 0) logger.LogInformation("Asked {Count} player(s) for their before photo.", created);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Before-photo request run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
