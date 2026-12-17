namespace LeagueApi.Services;

/// <summary>
/// When the API starts and then every minute, moves leagues and phases along their schedule (LeagueSchedule), so a
/// league or phase starts and ends within a minute of its time. Then asks players in newly active phases for their
/// before photo (BeforePhotoRequests): straight away when the schedule just changed something, otherwise every
/// 15 minutes (that check reads every request ever made, and phases a manager switches by hand need it too).
/// </summary>
public class BeforePhotoRequestService(IServiceScopeFactory scopes, ILogger<BeforePhotoRequestService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private const int BeforePhotoEveryRuns = 15;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        var run = 0;
        do
        {
            try
            {
                var regularCheck = run++ % BeforePhotoEveryRuns == 0;
                await using var scope = scopes.CreateAsyncScope();
                var moved = await scope.ServiceProvider.GetRequiredService<LeagueSchedule>().SyncAsync(stoppingToken);
                if (moved > 0) logger.LogInformation("Updated {Count} league/phase status(es) from the schedule.", moved);
                if (moved > 0 || regularCheck)
                {
                    var created = await scope.ServiceProvider.GetRequiredService<BeforePhotoRequests>().SyncAsync(stoppingToken);
                    if (created > 0) logger.LogInformation("Asked {Count} player(s) for their before photo.", created);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "League schedule / before-photo run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
