using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

/// <summary>The signed-in player's leagues: Active (and Draft) leagues as cards, Finished leagues as archived rows.</summary>
/// <summary>Managed: site admins only, the leagues they don't play in (an admin manages every league).</summary>
public record MyLeagues(List<MyActiveLeague> Active, List<MyArchivedLeague> Archived, List<MyManagedLeague> Managed);

/// <summary>A league a site admin manages but doesn't play in: no personal stats, just where the league stands.</summary>
public record MyManagedLeague(
    int LeagueId, string Name, LeagueStatus Status,
    int? PhaseNumber, int PhaseCount, int? PointsLimit,
    DateOnly? StartDate, DateOnly? EndDate, int PlayerCount, bool UsesPhases);

/// <summary>NextUp is null when the player has no scheduled game in the active phase ("Not paired yet"); the card then
/// shows NextRoundStartsOn, the start date of the league's next round that hasn't started.</summary>
public record MyNextUp(int MatchId, int OpponentId, string OpponentName, string? OpponentFaction, ForceDisposition? OpponentDisposition);

public record MyActiveLeague(
    int LeagueId, string Name, LeagueStatus Status, MemberRole Role, int PlayerId,
    int? PhaseNumber, int PhaseCount, int? PointsLimit, DateOnly? StartDate,
    int Rank, int PlayerCount, double Elo, double EloChangeThisPhase,
    LeaguePointsBreakdown LeaguePoints, PlayerRecord Record,
    MyNextUp? NextUp, bool ResultToConfirm, bool UsesPhases, RoundInfo? CurrentRound,
    DateOnly? NextRoundStartsOn);

/// <summary>Final standing in a finished league. IsChampion = the player finished first.</summary>
public record MyArchivedLeague(
    int LeagueId, string Name, MemberRole Role, int PlayerId,
    DateOnly? StartDate, DateOnly? EndDate,
    int Rank, int PlayerCount, double Elo, PlayerRecord Record,
    int? WinnerId, string? WinnerName, bool IsChampion);
