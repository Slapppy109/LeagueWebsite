using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

// ---------- League ----------

public record PhaseInfo(
    int Id, int PhaseNumber, string Name, int PointsLimit,
    int WinPoints, int LossPoints, int DrawPoints, int MaxPaintPoints, double EloKFactor,
    DateOnly? StartDate, DateOnly? EndDate, PhaseStatus Status);

/// <summary>The round being played in the active phase: the first whose deadline hasn't passed (else the last).</summary>
public record RoundInfo(int RoundNumber, int RoundCount, DateOnly? StartsOn, DateTime? PlayBy);

/// <summary>
/// UsesPhases false: a league of rounds only, with no painting. It has one phase, which pages don't show;
/// they show CurrentRound instead.
/// </summary>
public record LeagueDetail(
    int Id, string Name, string? Description, string GameSystem, LeagueStatus Status,
    DateOnly? StartDate, DateOnly? EndDate, double StartingElo, int NoShowWinnerScore,
    int? CurrentPhaseId, List<PhaseInfo> Phases, bool UsesPhases, RoundInfo? CurrentRound);

/// <summary>One row of the league's player list (standings order). Record counts confirmed games; wins include wins by default.</summary>
public record PlayerListItem(
    int PlayerId, string DisplayName, string? Faction, ForceDisposition? ForceDisposition,
    double Elo, int LeaguePoints, int Position, MemberRole Role, bool IsMe,
    PlayerRecord Record);

// ---------- Player summary (card + at a glance) ----------

public record LeaguePointsBreakdown(int Total, int FromMatches, int FromPainting, int FromAdjustments);

public record PlayerRecord(int Games, int Wins, int Losses, int Draws, int WinsByDefault);

public record RosterStatus(bool CanEdit, string Reason);

public record AtAGlance(
    RosterStatus Roster, int? ListPoints, int? PointsLimit,
    string PaintStatus, int PaintPointsEarned, int PaintPointsMax);

public record PointAdjustmentItem(
    int Id, int Points, string Reason, int PhaseId, string PhaseName,
    string IssuedByName, string IssuedByRole, DateTime CreatedAt, int? MatchId);

public record PlayerSummary(
    int PlayerId, string DisplayName, string? AvatarUrl, MemberRole Role, bool IsMe,
    string? Faction, ForceDisposition? ForceDisposition,
    double Elo, double EloChangeThisPhase, double PeakElo,
    int Rank, int PlayerCount,
    LeaguePointsBreakdown LeaguePoints,
    PlayerRecord Record,
    PhaseInfo? CurrentPhase, int GamesThisPhase,
    AtAGlance AtAGlance,
    List<PointAdjustmentItem> Adjustments);

// ---------- Elo history (chart) ----------

/// <summary>Index 0 is the starting rating; each confirmed game adds one point (no-shows are flat).</summary>
public record EloPoint(
    int Index, int? MatchId, int? PhaseId, DateTime? Date, string? OpponentName,
    string? Result, double Elo, double Delta, bool NoShow);

public record EloPhaseBand(int PhaseId, int PhaseNumber, string Name, double KFactor, int FirstIndex, int LastIndex);

public record EloHistory(double StartingElo, List<EloPoint> Points, List<EloPhaseBand> Phases);

// ---------- Matches tab ----------

/// <summary>MyDisposition / OpponentDisposition: from each roster, used as the defaults when the result is entered.</summary>
public record NextUpMatch(
    int MatchId, int PhaseId, string PhaseName, int PointsLimit,
    int OpponentId, string OpponentName, string? OpponentFaction, ForceDisposition? OpponentDisposition,
    ForceDisposition? MyDisposition,
    bool CanSubmit);

/// <summary>
/// Status: Confirmed, AwaitingConfirmation or Disputed. Result: W, L or D from this player's side.
/// The dispositions are the ones picked for that battle (null for no-shows and older games).
/// </summary>
public record MatchRow(
    int MatchId, DateTime? PlayedAt,
    int OpponentId, string OpponentName, string? OpponentFaction, ForceDisposition? OpponentDisposition,
    ForceDisposition? MyDisposition,
    string Result, int MyVp, int OpponentVp,
    double? EloDelta, int? LeaguePoints,
    string? BattleReportUrl, string Status,
    bool NoShow, bool NoShowWasMe,
    bool SubmittedByMe, bool CanConfirm, DateTime? AutoConfirmsAt);

public record PhaseMatches(
    int PhaseId, int PhaseNumber, string Name, int PointsLimit, PhaseStatus Status,
    int Wins, int Losses, int Draws, int LeaguePoints, double EloChange,
    List<MatchRow> Matches);

public record PlayerMatches(NextUpMatch? NextUp, List<PhaseMatches> Phases);

// ---------- Roster tab ----------

public record CurrentRoster(
    string? Faction, ForceDisposition? ForceDisposition, string? ListText, string? ListUrl, int? TotalPoints, int? PointsLimit,
    int? PhaseId, string? PhaseName, DateTime? UpdatedAt,
    bool CanEdit, string? LockReason);

/// <summary>A list actually used in league games. Label: Current or Retired.</summary>
public record UsedRoster(
    string Faction, ForceDisposition? ForceDisposition, string? ListText, string? ListUrl, int TotalPoints,
    List<string> Phases, DateTime? FirstUsed, DateTime? LastUsed, string Label);

public record PlayerRosters(CurrentRoster Current, List<UsedRoster> History);

// ---------- Painting tab ----------

public record PaintPhoto(Guid Id, string Url, DateTime? UploadedAt);

/// <summary>UploadsCloseAt: when uploads close (the phase's last deadline, UTC); null when a manager ends the phase by hand.</summary>
public record PaintPhase(
    int PhaseId, int PhaseNumber, string Name, int PointsLimit, PhaseStatus Status,
    PaintPhoto? Before, PaintPhoto? After,
    int? PointsAwarded, int MaxPoints, string? Notes,
    string PaintStatus, bool CanUpload, DateTime? UploadsCloseAt);

// ---------- Actions ----------

/// <summary>List is plain text, or a single https:// link (shown as a link). ForceDisposition is required.</summary>
public record UpdateRosterRequest(string Faction, int TotalPoints, string List, ForceDisposition? ForceDisposition);

/// <summary>The dispositions picked for this battle; each defaults to that player's roster when left out.</summary>
public record SubmitResultRequest(
    int MyVp, int OpponentVp, string? BattleReportUrl,
    ForceDisposition? MyDisposition = null, ForceDisposition? OpponentDisposition = null);

public record DisputeRequest(string? Reason);
