using LeagueApi.Data;
using LeagueApi.Data.Entities;
using LeagueApi.Data.Views;
using Microsoft.EntityFrameworkCore;

namespace LeagueApi.PlayerPage;

/// <summary>
/// Everything the Player page needs for one league, loaded with simple queries (a league has 10–20 players,
/// so it's cheaper to load the rows and work the numbers out in C# than to write clever SQL).
/// </summary>
public sealed class PlayerPageData
{
    public required League League { get; init; }
    public required List<LeaguePhase> Phases { get; init; }          // ordered by PhaseNumber
    public required List<LeagueMember> Members { get; init; }
    public required Dictionary<int, string> PlayerNames { get; init; }
    public required List<LeagueStandingRow> Standings { get; init; }
    public required List<PhaseRoster> Rosters { get; init; }          // every player's roster in every phase
    public List<PlayerRecordRow> Records { get; init; } = [];         // W–L–D per player per phase (vw_PlayerRecord)
    public Dictionary<int, DateTime> PhaseEnds { get; init; } = [];   // phase id → end (UTC), scheduled leagues only
    public List<PhaseRound> Rounds { get; init; } = [];               // every round of every phase
    public List<Match> Matches { get; init; } = [];                   // the page player's games
    public List<MatchArmy> Armies { get; init; } = [];                // armies used in those games (both sides)
    public List<RatingHistoryEntry> Ratings { get; init; } = [];      // the page player's rating changes
    public List<PaintSubmission> PaintSubmissions { get; init; } = [];
    public List<PhasePaintPoint> PaintPoints { get; init; } = [];
    public List<PointAdjustment> Adjustments { get; init; } = [];
    public Dictionary<Guid, Photo> Photos { get; init; } = [];

    public LeaguePhase? ActivePhase => Phases.FirstOrDefault(p => p.Status == Data.Enums.PhaseStatus.Active);

    /// <summary>Loads the league-wide rows. Returns null if the league doesn't exist.</summary>
    public static async Task<PlayerPageData?> LoadLeagueAsync(LeagueDbContext db, int leagueId, CancellationToken ct)
    {
        var league = await db.Leagues.AsNoTracking().SingleOrDefaultAsync(l => l.Id == leagueId, ct);
        if (league is null) return null;

        var phases = await db.LeaguePhases.AsNoTracking().Where(p => p.LeagueId == leagueId).ToListAsync(ct);
        var members = await db.LeagueMembers.AsNoTracking().Where(m => m.LeagueId == leagueId).ToListAsync(ct);
        var memberIds = members.Select(m => m.PlayerId).ToList();
        var players = await db.Players.AsNoTracking().Where(p => memberIds.Contains(p.Id)).ToListAsync(ct);
        var standings = await db.LeagueStandings.AsNoTracking().Where(s => s.LeagueId == leagueId).ToListAsync(ct);
        var phaseIds = phases.Select(p => p.Id).ToList();
        var rosters = await db.PhaseRosters.AsNoTracking().Where(r => phaseIds.Contains(r.PhaseId)).ToListAsync(ct);
        var records = await db.PlayerRecords.AsNoTracking().Where(r => r.LeagueId == leagueId).ToListAsync(ct);
        var phaseEnds = await Services.LeagueSchedule.PhaseEndsAsync(db, leagueId, ct);
        var rounds = await db.PhaseRounds.AsNoTracking().Where(r => phaseIds.Contains(r.PhaseId)).ToListAsync(ct);

        return new PlayerPageData
        {
            League = league,
            Phases = phases.OrderBy(p => p.PhaseNumber).ToList(),
            Members = members,
            PlayerNames = players.ToDictionary(p => p.Id, p => p.DisplayName),
            Standings = standings,
            Rosters = rosters,
            Records = records,
            PhaseEnds = phaseEnds,
            Rounds = rounds
        };
    }

    /// <summary>Loads the league rows plus one player's games, ratings, painting and adjustments.</summary>
    public static async Task<PlayerPageData?> LoadForPlayerAsync(LeagueDbContext db, int leagueId, int playerId, CancellationToken ct)
    {
        var data = await LoadLeagueAsync(db, leagueId, ct);
        if (data is null || data.Members.All(m => m.PlayerId != playerId)) return null;

        var phaseIds = data.Phases.Select(p => p.Id).ToList();
        var matches = await db.Matches.AsNoTracking()
            .Where(m => m.LeagueId == leagueId && (m.Player1Id == playerId || m.Player2Id == playerId))
            .ToListAsync(ct);
        var matchIds = matches.Select(m => m.Id).ToList();
        var armies = await db.MatchArmies.AsNoTracking().Where(a => matchIds.Contains(a.MatchId)).ToListAsync(ct);
        var ratings = await db.RatingHistory.AsNoTracking()
            .Where(r => r.LeagueId == leagueId && r.PlayerId == playerId).ToListAsync(ct);
        var paint = await db.PaintSubmissions.AsNoTracking()
            .Where(s => s.PlayerId == playerId && phaseIds.Contains(s.PhaseId)).ToListAsync(ct);
        var paintPoints = await db.PhasePaintPoints.AsNoTracking()
            .Where(p => p.PlayerId == playerId && phaseIds.Contains(p.PhaseId)).ToListAsync(ct);
        var adjustments = await db.PointAdjustments.AsNoTracking()
            .Where(a => a.LeagueId == leagueId && a.PlayerId == playerId && a.RevokedAt == null).ToListAsync(ct);
        var photoIds = paint.SelectMany(s => new[] { s.BeforePhotoId, s.AfterPhotoId })
            .Where(id => id is not null).Select(id => id!.Value).ToList();
        var photos = await db.Photos.AsNoTracking().Where(p => photoIds.Contains(p.Id)).ToListAsync(ct);

        return new PlayerPageData
        {
            League = data.League, Phases = data.Phases, Members = data.Members, PlayerNames = data.PlayerNames,
            Standings = data.Standings, Rosters = data.Rosters, Records = data.Records, PhaseEnds = data.PhaseEnds, Rounds = data.Rounds,
            Matches = matches, Armies = armies, Ratings = ratings,
            PaintSubmissions = paint, PaintPoints = paintPoints, Adjustments = adjustments,
            Photos = photos.ToDictionary(p => p.Id)
        };
    }
}
