using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

/// <summary>The signed-in player's leagues: Active (and Draft) leagues as cards, Finished leagues as archived rows.</summary>
public record MyLeagues(List<MyActiveLeague> Active, List<MyArchivedLeague> Archived);

/// <summary>NextUp is null when the player has no scheduled game in the active phase ("Not paired yet").</summary>
public record MyNextUp(int MatchId, int OpponentId, string OpponentName, string? OpponentFaction);

public record MyActiveLeague(
    int LeagueId, string Name, LeagueStatus Status, MemberRole Role, int PlayerId,
    int? PhaseNumber, int PhaseCount, int? PointsLimit, DateOnly? StartDate,
    int Rank, int PlayerCount, double Elo, double EloChangeThisPhase,
    LeaguePointsBreakdown LeaguePoints, PlayerRecord Record,
    MyNextUp? NextUp, bool ResultToConfirm);

/// <summary>Final standing in a finished league. IsChampion = the player finished first.</summary>
public record MyArchivedLeague(
    int LeagueId, string Name, MemberRole Role, int PlayerId,
    DateOnly? StartDate, DateOnly? EndDate,
    int Rank, int PlayerCount, double Elo, PlayerRecord Record,
    int? WinnerId, string? WinnerName, bool IsChampion);
