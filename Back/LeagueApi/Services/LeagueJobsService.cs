namespace LeagueApi.Services;

/// <summary>
/// The site's clock-driven jobs. When the API starts and then every minute, in this order:
/// <list type="number">
/// <item>LeagueSchedule: leagues and phases start and finish on their dates (within a minute).</item>
/// <item>BeforePhotoRequests: players in newly active phases are asked for their before photo. Straight away when the
/// schedule just changed something, otherwise every 15 minutes (that check reads every request ever made, and phases a
/// manager switches by hand need it too).</item>
/// <item>MatchPairing: rounds that have ended are closed and what's due is paired (round robin drawn ahead, Swiss once
/// the round before is complete).</item>
/// <item>RoundStartNotices: players hear about games whose round has just started.</item>
/// <item>Every 15 minutes, MatchWorkflow.AutoConfirmDueNoShowsAsync: no-show reports older than 48 hours that nobody
/// disputed are confirmed.</item>
/// </list>
/// A job that fails is logged and the others still run; the next minute tries again (e.g. before the database exists).
/// </summary>
public class LeagueJobsService(IServiceScopeFactory scopes, ILogger<LeagueJobsService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private const int SlowJobEveryRuns = 15;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        var run = 0;
        do
        {
            var slowRun = run++ % SlowJobEveryRuns == 0;
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;

            var moved = await RunAsync("League schedule", "Updated {Count} league/phase status(es) from the schedule.",
                () => services.GetRequiredService<LeagueSchedule>().SyncAsync(stoppingToken));
            if (moved > 0 || slowRun)
            {
                await RunAsync("Before photos", "Asked {Count} player(s) for their before photo.",
                    () => services.GetRequiredService<BeforePhotoRequests>().SyncAsync(stoppingToken));
            }
            await RunAsync("Pairing", "Pairing: {Count} game(s) drawn or closed.",
                () => services.GetRequiredService<MatchPairing>().SyncAsync(stoppingToken));
            await RunAsync("Round-start notices", "Told {Count} player(s) about a game in a round that has started.",
                () => services.GetRequiredService<RoundStartNotices>().SyncAsync(stoppingToken));
            if (slowRun)
            {
                await RunAsync("No-show auto-confirm", "Auto-confirmed {Count} no-show result(s).",
                    () => services.GetRequiredService<MatchWorkflow>().AutoConfirmDueNoShowsAsync(stoppingToken));
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Runs one job; logs what it did (when it did anything) or why it failed. Returns its count, 0 on failure.</summary>
    private async Task<int> RunAsync(string job, string doneMessage, Func<Task<int>> work)
    {
        try
        {
            var count = await work();
            if (count > 0) logger.LogInformation(doneMessage, count);
            return count;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "{Job} run failed.", job);
            return 0;
        }
    }
}
