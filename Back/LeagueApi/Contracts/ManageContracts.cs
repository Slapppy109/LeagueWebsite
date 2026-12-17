using LeagueApi.Data.Enums;

namespace LeagueApi.Contracts;

// The Manage page (league managers and site admins): paint points, pairings, league point adjustments, rules.

/// <summary>A phase as the Paint points tab shows it. UploadsCloseAt: when photos stop being accepted (null: when a manager ends it).</summary>
public record ManagePhase(int Id, int PhaseNumber, string Name, int PointsLimit, int MaxPaintPoints, PhaseStatus Status, DateTime? UploadsCloseAt);

/// <summary>
/// One player's painting for the phase. Photos are fetched from GET /api/photos/{id}. PointsAwarded null: not scored
/// yet (it can be scored once both photos are in; scoring closes their uploads).
/// </summary>
public record ManagePaintRow(int PlayerId, string DisplayName, Guid? BeforePhotoId, Guid? AfterPhotoId, int? PointsAwarded, DateTime? AwardedAt);

public record ManagePainting(ManagePhase Phase, List<ManagePaintRow> Players);

/// <summary>Points: 0 up to the phase's MaxPaintPoints (checked by the API). Scoring again changes the points.</summary>
public record AwardPaintPointsRequest(int PhaseId, int Points);

/// <summary>A league point adjustment. Points is signed: negative for a deduction, positive for a reward.</summary>
public record ManageAdjustment(int Id, DateTime CreatedAt, int PlayerId, string PlayerName, int Points, string Reason, string IssuedByName, bool Revoked);

/// <summary>Points: −10 to 10, not 0 (negative deducts). Reason (up to 140 characters) is public: it shows on the player's page.</summary>
public record AdjustPointsRequest(int PlayerId, int Points, string? Reason)
{
    public const int MaxPoints = 10;
    public const int MaxReason = 140;
}

/// <summary>A player as the Pairings tab shows them: rank and league points (round robin), wins and Elo.</summary>
public record PairingPlayer(int PlayerId, string DisplayName, int Rank, int LeaguePoints, int Wins, double Elo);

/// <summary>A round of the league. LeagueRound counts through every phase (round 8 of 16).</summary>
public record PairingSlot(int LeagueRound, int PhaseId, int PhaseNumber, int RoundNumber, int PointsLimit, DateOnly? StartsOn, DateTime? PlayBy);

public record PairingGame(int Player1Id, int Player2Id);

/// <summary>A drawn round. ByePlayerId: the one player with no game, when there is exactly one.</summary>
public record PairingRound(PairingSlot Slot, List<PairingGame> Games, int? ByePlayerId);

/// <summary>A game of the round a Swiss round is waiting for. State: "Entered" (waiting to be confirmed), "NotPlayed" or "Disputed".</summary>
public record PairingOpenGame(int MatchId, int Player1Id, int Player2Id, string State);

/// <summary>
/// The Pairings tab. Rounds: every round of the league. SwissStartRound: the first Swiss round (past the last round:
/// round robin throughout); DefaultSwissStartRound: the same from the league's SwissFromPoints; Changed: a manager
/// moved it. NextRound: the first round that hasn't started (null once all have). CanChangePlan: Swiss hasn't started
/// and a round is still to come (never without phases). FutureRounds: round-robin rounds drawn ahead. NextSwissRound:
/// the next Swiss round to pair; WaitingOnRound: the round it waits for, once that has started, with its games still
/// open (OpenGames) out of WaitingOnGames. Round numbers are LeagueRound values.
/// </summary>
public record PairingPlan(bool UsesPhases, int SwissFromPoints, int SwissStartRound, int DefaultSwissStartRound, bool Changed,
    List<PairingSlot> Rounds, int? NextRound, bool CanChangePlan, List<PairingRound> FutureRounds, int? NextSwissRound,
    int? WaitingOnRound, int WaitingOnGames, List<PairingOpenGame> OpenGames, List<PairingPlayer> Players);

/// <summary>SwissStartRound: the league round Swiss starts from; null goes back to the league setting.</summary>
public record PairingPlanRequest(int? SwissStartRound);

/// <summary>The player who didn't turn up.</summary>
public record RecordNoShowRequest(int? AbsentPlayerId);

/// <summary>
/// A disputed result on the Disputes tab. Round: where it sits in the league (null for a game outside the dated
/// rounds). ResultType "Played" (VP as entered, WinnerId null for a draw) or "NoShow" (NoShowPlayerId didn't turn up,
/// by EnteredBy's report). DisputedAt and Reason are null for disputes made before migration 011. HoldsUpSwiss: the next
/// Swiss round waits for this game.
/// </summary>
public record ManageDispute(int MatchId, PairingSlot? Round, int Player1Id, string Player1Name, int Player2Id, string Player2Name,
    string ResultType, int? Player1VP, int? Player2VP, int? WinnerId, int? NoShowPlayerId,
    int? EnteredById, string? EnteredByName, DateTime? EnteredAt, int? DisputedById, string? DisputedByName, DateTime? DisputedAt,
    string? Reason, string? Mission, string? BattleReportUrl, bool HoldsUpSwiss);

/// <summary>
/// Remedy: "Keep" (the entered result stands), "Change" (Player1VP and Player2VP, 0-100), "NoShow" (AbsentPlayerId) or
/// "Void" (cancelled as not played). Message: optional, up to 280 characters, shown to both players.
/// </summary>
public record SettleDisputeRequest(string? Remedy, int? Player1VP, int? Player2VP, int? AbsentPlayerId, string? Message);

/// <summary>A league's current rules. Version counts up from 1 with each import.</summary>
public record RulesVersion(int Version, string FileName, string Markdown, DateTime PublishedAt, string PublishedByName);

/// <summary>An imported .md file (up to 200 KB). Notify: tell the league's players in the bell (on by default).</summary>
public record PublishRulesRequest(string? FileName, string? Markdown, bool Notify = true)
{
    public const int MaxBytes = 200 * 1024;
}
