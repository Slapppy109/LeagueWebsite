using LeagueApi.Data.Enums;
using LeagueApi.Domain;
using LeagueApi.Services;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.Tests;

/// <summary>
/// Results, disputes, no-shows and the end of a round, run against a real (in-memory) copy of the schema. A league
/// without phases (Swiss every round, so rounds close at their deadline), 7-day rounds from New York: round 1 runs
/// Jan 4–10 2027 (play by 04:59 UTC Jan 11), round 2 Jan 11–17. Ash manages it and plays too.
/// </summary>
public class WorkflowDatabaseTests : IDisposable
{
    private const int Ash = 1, Kat = 2, Sam = 3, Ana = 4;
    private static readonly DateTime DuringRound1 = new(2027, 1, 6, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime AfterRound1 = new(2027, 1, 11, 6, 0, 0, DateTimeKind.Utc);

    private readonly TestDb _db = new(DuringRound1);

    public WorkflowDatabaseTests()
    {
        var names = new[] { "Ash", "Kat", "Sam", "Ana" };
        for (var i = 1; i <= names.Length; i++)
        {
            _db.Exec($"INSERT INTO AspNetUsers (Id, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount) VALUES ('u{i}', 1, 0, 0, 0, 0);" +
                     $"INSERT INTO Players (Id, UserId, DisplayName) VALUES ({i}, 'u{i}', '{names[i - 1]}');");
        }
        _db.Exec("""
            INSERT INTO Leagues (Id, Name, Status, UsesPhases, RoundLengthDays) VALUES (1, 'Test League', 'Active', 0, 7);
            INSERT INTO LeaguePhases (Id, LeagueId, PhaseNumber, Name, PointsLimit, WinPoints, DrawPoints, LossPoints, EloKFactor, Status)
                VALUES (1, 1, 1, 'Season', 2000, 3, 2, 1, 20, 'Active');
            INSERT INTO LeagueMembers (LeagueId, PlayerId, Role, JoinedAt) VALUES
                (1, 1, 'Manager', '2026-12-01 00:00:00'), (1, 2, 'Player', '2026-12-01 00:00:00'),
                (1, 3, 'Player', '2026-12-01 00:00:00'), (1, 4, 'Player', '2026-12-01 00:00:00');
            INSERT INTO PhaseRounds (PhaseId, RoundNumber, StartsOn, PlayBy) VALUES
                (1, 1, '2027-01-04', '2027-01-11 04:59:00'), (1, 2, '2027-01-11', '2027-01-18 04:59:00');
            INSERT INTO Matches (Id, LeagueId, PhaseId, RoundNumber, Player1Id, Player2Id, CreatedAt) VALUES
                (1, 1, 1, 1, 2, 3, '2027-01-01 00:00:00'),
                (2, 1, 1, 1, 1, 4, '2027-01-01 00:00:00');
            """);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_long_dispute_reason_is_cut_in_the_bell_too()
    {
        await using var db = _db.NewContext();
        var workflow = _db.Workflow(db);
        Assert.True((await workflow.SubmitResultAsync(1, Kat, 60, 40, null, TestContext.Current.CancellationToken)).Ok);

        Assert.True((await workflow.DisputeAsync(1, Sam, new string('x', 5000), TestContext.Current.CancellationToken)).Ok);

        Assert.Equal(MatchWorkflow.MaxDisputeReason, _db.Count("SELECT length(DisputeReason) FROM Matches WHERE Id = 1"));
        Assert.Equal(0, _db.Count($"SELECT COUNT(*) FROM Notifications WHERE Type = '{NotificationTypes.MatchDisputed}' AND length(Message) > 700"));
        Assert.True(_db.Count($"SELECT COUNT(*) FROM Notifications WHERE Type = '{NotificationTypes.MatchDisputed}'") >= 2);   // Ash (manager) and Kat
    }

    [Fact]
    public async Task Changing_a_disputed_score_applies_league_points_and_Elo_once()
    {
        await using var db = _db.NewContext();
        var workflow = _db.Workflow(db);
        await workflow.SubmitResultAsync(1, Kat, 60, 40, null, TestContext.Current.CancellationToken);
        await workflow.DisputeAsync(1, Sam, "Wrong score", TestContext.Current.CancellationToken);

        var settled = await workflow.SettleDisputeAsync(1, Ash, MatchWorkflow.Remedy.Change, 30, 70, null, null, TestContext.Current.CancellationToken);

        Assert.True(settled.Ok, settled.Error);
        var match = await db.Matches.AsNoTracking().SingleAsync(m => m.Id == 1, TestContext.Current.CancellationToken);
        Assert.Equal((MatchStatus.Played, Sam, 1, 3, Ash), (match.Status, match.WinnerId, match.Player1LP, match.Player2LP, match.ConfirmedBy));
        Assert.Equal(2, _db.Count("SELECT COUNT(*) FROM RatingHistory WHERE MatchId = 1"));
        var elo = await db.LeagueMembers.AsNoTracking().Where(m => m.PlayerId == Kat || m.PlayerId == Sam).ToDictionaryAsync(m => m.PlayerId, m => m.CurrentElo, TestContext.Current.CancellationToken);
        Assert.True(elo[Sam] > 1500 && elo[Kat] < 1500);
        Assert.Equal(3000, elo[Sam] + elo[Kat], 6);

        Assert.False((await workflow.ConfirmAsync(1, Kat, TestContext.Current.CancellationToken)).Ok);   // locked: no second Elo
        Assert.Equal(2, _db.Count("SELECT COUNT(*) FROM RatingHistory WHERE MatchId = 1"));
    }

    [Fact]
    public async Task The_second_player_entering_a_score_gets_it_the_right_way_round()
    {
        await using var db = _db.NewContext();

        Assert.True((await _db.Workflow(db).SubmitResultAsync(1, Sam, 70, 40, null, TestContext.Current.CancellationToken)).Ok);   // Sam is player 2

        var match = await db.Matches.AsNoTracking().SingleAsync(m => m.Id == 1, TestContext.Current.CancellationToken);
        Assert.Equal((40, 70, Sam, 1, 3, Sam), (match.Player1VP, match.Player2VP, match.WinnerId, match.Player1LP, match.Player2LP, match.SubmittedBy));
    }

    [Fact]
    public async Task A_disputed_no_show_report_can_be_kept()
    {
        await using var db = _db.NewContext();
        var workflow = _db.Workflow(db);
        await workflow.ReportNoShowAsync(1, Kat, TestContext.Current.CancellationToken);
        await workflow.DisputeAsync(1, Sam, null, TestContext.Current.CancellationToken);

        Assert.True((await workflow.SettleDisputeAsync(1, Ash, MatchWorkflow.Remedy.Keep, null, null, null, null, TestContext.Current.CancellationToken)).Ok);

        var match = await db.Matches.AsNoTracking().SingleAsync(m => m.Id == 1, TestContext.Current.CancellationToken);
        Assert.Equal((80, 0, 3, 0, Kat, MatchResultType.NoShow), (match.Player1VP, match.Player2VP, match.Player1LP, match.Player2LP, match.WinnerId, match.ResultType));
        Assert.Equal(0, _db.Count("SELECT COUNT(*) FROM RatingHistory"));
    }

    [Fact]
    public async Task A_manager_no_show_scores_the_league_score_at_once_without_Elo()
    {
        await using var db = _db.NewContext();

        var result = await _db.Workflow(db).RecordNoShowAsync(1, Sam, Ash, TestContext.Current.CancellationToken);

        Assert.True(result.Ok, result.Error);
        var match = await db.Matches.AsNoTracking().SingleAsync(m => m.Id == 1, TestContext.Current.CancellationToken);
        Assert.Equal((80, 0, 3, 0, Kat, Sam, Ash), (match.Player1VP, match.Player2VP, match.Player1LP, match.Player2LP, match.WinnerId, match.NoShowPlayerId, match.ConfirmedBy));
        Assert.Equal(0, _db.Count("SELECT COUNT(*) FROM RatingHistory"));
        Assert.Equal(2, _db.Count($"SELECT COUNT(*) FROM Notifications WHERE Type = '{NotificationTypes.MatchNoShowRecorded}'"));
    }

    [Fact]
    public async Task A_result_cannot_be_entered_before_its_round_starts()
    {
        _db.Exec("INSERT INTO Matches (Id, LeagueId, PhaseId, RoundNumber, Player1Id, Player2Id, CreatedAt) VALUES (3, 1, 1, 2, 2, 4, '2027-01-01 00:00:00')");
        await using var db = _db.NewContext();

        var result = await _db.Workflow(db).SubmitResultAsync(3, Kat, 60, 40, null, TestContext.Current.CancellationToken);

        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task At_the_deadline_open_games_close_and_the_next_Swiss_round_is_paired()
    {
        await using (var db = _db.NewContext())
        {
            await _db.Workflow(db).SubmitResultAsync(2, Ash, 50, 40, null, TestContext.Current.CancellationToken);   // Ana never confirms
        }
        _db.Clock.NowUtc = AfterRound1;

        await using (var db = _db.NewContext())
        {
            await _db.Pairing(db).SyncLeagueAsync(1, TestContext.Current.CancellationToken);
        }

        await using var check = _db.NewContext();
        var notPlayed = await check.Matches.AsNoTracking().SingleAsync(m => m.Id == 1, TestContext.Current.CancellationToken);
        Assert.Equal((MatchStatus.Cancelled, MatchPairing.NotPlayedNote), (notPlayed.Status, notPlayed.Notes));
        Assert.Equal(2, _db.Count($"SELECT COUNT(*) FROM Notifications WHERE MatchId = 1 AND Type = '{NotificationTypes.MatchNotPlayed}'"));
        var entered = await check.Matches.AsNoTracking().SingleAsync(m => m.Id == 2, TestContext.Current.CancellationToken);
        Assert.True(entered.AutoConfirmed && entered.ConfirmedAt is not null);
        Assert.Equal(2, _db.Count("SELECT COUNT(*) FROM RatingHistory WHERE MatchId = 2"));
        Assert.Equal(2, _db.Count("SELECT COUNT(*) FROM Matches WHERE RoundNumber = 2 AND Status = 'Scheduled'"));
    }
}
