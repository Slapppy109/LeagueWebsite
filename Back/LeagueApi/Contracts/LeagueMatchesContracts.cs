using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

/// <summary>
/// The Matches page for one league: the round being played now (if any) and every earlier round, newest first.
/// PlayedCount is the number of games with a result entered across Rounds.
/// </summary>
public record LeagueMatches(
    int LeagueId,
    string LeagueName,
    LeagueStatus LeagueStatus,
    CurrentRound? Current,
    List<MatchRound> Rounds,
    int PlayedCount);

/// <summary>
/// The earliest started round of the active phase that still has games without a confirmed result; between rounds,
/// the last round that started, until the next one starts (LeagueMatchesBuilder). PlayBy is the deadline
/// (UTC), or null if the manager hasn't set one. Byes are league members with no game this round.
/// </summary>
public record CurrentRound(
    int PhaseId,
    int PhaseNumber,
    string PhaseName,
    int PointsLimit,
    int RoundNumber,
    DateOnly? StartsOn,
    DateTime? PlayBy,
    List<LeagueMatch> Matches,
    List<PlayerRef> Byes);

/// <summary>An earlier round. With no dates set, the page shows the days its games were played.</summary>
public record MatchRound(
    int PhaseId,
    int PhaseNumber,
    string PhaseName,
    int PointsLimit,
    int RoundNumber,
    DateOnly? StartsOn,
    DateTime? PlayBy,
    List<LeagueMatch> Matches,
    List<PlayerRef> Byes);

public record PlayerRef(int PlayerId, string DisplayName, bool IsMe);

/// <summary>
/// One game. State is NotPlayed, AwaitingConfirmation, Disputed or Confirmed. WinnerId is null on a draw or before a
/// result. AutoConfirmsAt is when a reported no-show confirms itself, while it's waiting. Your own game comes first
/// in each round.
/// </summary>
public record LeagueMatch(
    int MatchId,
    string State,
    bool IsMine,
    bool NoShow,
    int? WinnerId,
    int? SubmittedById,
    DateTime? PlayedAt,
    DateTime? AutoConfirmsAt,
    string? BattleReportUrl,
    MatchSide Player1,
    MatchSide Player2);

/// <summary>
/// One player in a game. Faction, disposition and roster are the army taken to the game once a result is in, before
/// that the player's roster for the phase. Vp is only filled in once a result has been entered. NoShow: this player
/// didn't show up.
/// </summary>
public record MatchSide(
    int PlayerId,
    string DisplayName,
    bool IsMe,
    string? Faction,
    ForceDisposition? ForceDisposition,
    int? Vp,
    bool NoShow,
    MatchRoster? Roster);

/// <summary>A list is pasted text, a link, or both.</summary>
public record MatchRoster(string? Detachment, string? ListText, string? ListUrl, int TotalPoints);
