namespace LeagueApi.Services;

/// <summary>
/// When the API starts and then every minute, moves leagues and phases along their schedule (LeagueSchedule), so a
/// league or phase starts and ends within a minute of its time. Then asks players in newly active phases for their
/// before photo (BeforePhotoRequests): straight away when the schedule just changed something, otherwise every
/// 15 minutes (that check reads every request ever made, and phases a manager switches by hand need it too).
/// Then, every minute, pairs what's due and closes rounds that have ended (MatchPairing): round robin drawn ahead,
/// Swiss once the round before is complete. Last, tells players about games whose round has just started
/// (RoundStartNotices), so games drawn ahead reach the bell when their round comes up.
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
                var paired = await scope.ServiceProvider.GetRequiredService<MatchPairing>().SyncAsync(stoppingToken);
                if (paired > 0) logger.LogInformation("Pairing: {Count} game(s) drawn or closed.", paired);
                var announced = await scope.ServiceProvider.GetRequiredService<RoundStartNotices>().SyncAsync(stoppingToken);
                if (announced > 0) logger.LogInformation("Told {Count} player(s) about a game in a round that has started.", announced);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "League schedule / before-photo / round-start run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
