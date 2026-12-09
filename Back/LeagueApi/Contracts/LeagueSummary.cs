using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

/// <summary>A league as shown in the landing page's list.</summary>
public record LeagueSummary(
    int Id,
    string Name,
    string? Description,
    string GameSystem,
    LeagueStatus Status,
    DateOnly? StartDate,
    DateOnly? EndDate,
    int PlayerCount,
    string? CurrentPhase,
    int? CurrentPointsLimit);
