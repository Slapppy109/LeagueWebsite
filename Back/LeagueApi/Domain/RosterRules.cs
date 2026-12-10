using LeagueApi.Data.Entities;
using LeagueApi.Data.Enums;

namespace LeagueApi.Domain;

/// <summary>
/// When a player may change their roster for a phase:
/// - only while the phase is Active, and not if a league manager has locked it;
/// - not while one of their results is waiting for confirmation;
/// - before their first game of the phase, always;
/// - after that, only if their last confirmed game was a loss, a draw, or a game they didn't show up for.
///   A win (including a win by default) locks it until their next game.
/// </summary>
public static class RosterRules
{
    public readonly record struct RosterLock(bool CanEdit, string Reason);

    public static RosterLock Evaluate(int playerId, LeaguePhase phase, PhaseRoster? roster, IEnumerable<Match> playerMatchesInPhase)
    {
        if (phase.Status != PhaseStatus.Active)
            return new(false, "The phase isn't active.");
        if (roster?.IsLocked == true)
            return new(false, "A league manager has locked this roster.");

        var games = playerMatchesInPhase.Where(m => m.Player1Id == playerId || m.Player2Id == playerId).ToList();
        if (games.Any(m => m.SubmittedAt != null && m.ConfirmedAt == null && m.Status != MatchStatus.Disputed))
            return new(false, "A result is waiting for confirmation.");

        if (roster is null)
            return new(true, "No roster submitted yet.");

        var last = games
            .Where(m => m.ConfirmedAt != null)
            .OrderByDescending(m => m.PlayedAt ?? m.ConfirmedAt)
            .ThenByDescending(m => m.Id)
            .FirstOrDefault();

        if (last is null)
            return new(true, "No games played this phase yet.");
        if (last.ResultType == MatchResultType.NoShow)
            return last.NoShowPlayerId == playerId
                ? new(true, "You missed your last game.")
                : new(false, "Your last game was a win by default.");
        if (last.WinnerId is null)
            return new(true, "Your last game was a draw.");
        return last.WinnerId == playerId
            ? new(false, "Your last game was a win.")
            : new(true, "Your last game was a loss.");
    }
}
