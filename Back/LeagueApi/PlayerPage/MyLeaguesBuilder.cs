using LeagueApi.Contracts;
using LeagueApi.Data.Enums;

namespace LeagueApi.PlayerPage;

/// <summary>
/// Builds the My leagues page from the same data and calculations as the Player page,
/// so the numbers on both pages always agree. No database access here.
/// </summary>
public static class MyLeaguesBuilder
{
    public static MyActiveLeague Active(PlayerPageData d, int playerId, bool resultToConfirm)
    {
        var summary = PlayerPageBuilder.Summary(d, playerId, playerId, avatarUrl: null);
        var next = PlayerPageBuilder.Matches(d, playerId, playerId).NextUp;
        var phase = d.ActivePhase;
        return new MyActiveLeague(
            d.League.Id, d.League.Name, d.League.Status, summary.Role, playerId,
            phase?.PhaseNumber, d.Phases.Count, phase?.PointsLimit, d.League.StartDate,
            summary.Rank, summary.PlayerCount, summary.Elo, summary.EloChangeThisPhase,
            summary.LeaguePoints, summary.Record,
            next is null ? null : new MyNextUp(next.MatchId, next.OpponentId, next.OpponentName, next.OpponentFaction, next.OpponentDisposition),
            resultToConfirm, d.League.UsesPhases, PlayerPageBuilder.CurrentRound(d), PlayerPageBuilder.NextRoundStartsOn(d));
    }

    public static MyArchivedLeague Archived(PlayerPageData d, int playerId)
    {
        var summary = PlayerPageBuilder.Summary(d, playerId, playerId, avatarUrl: null);
        var winner = d.Standings.FirstOrDefault(s => s.Position == 1);
        // End date: the league's own, else the last phase's.
        var end = d.League.EndDate ?? d.Phases.Select(p => p.EndDate).LastOrDefault(e => e is not null);
        return new MyArchivedLeague(
            d.League.Id, d.League.Name, summary.Role, playerId,
            d.League.StartDate, end,
            summary.Rank, summary.PlayerCount, summary.Elo, summary.Record,
            winner?.PlayerId, winner?.DisplayName, winner?.PlayerId == playerId);
    }

    public static bool IsArchived(LeagueStatus status) => status == LeagueStatus.Finished;
}
