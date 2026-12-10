namespace LeagueApi.Domain;

/// <summary>
/// Elo for one confirmed, played game (no-shows never reach here).
///
/// Standard Elo, with the change scaled by how big the victory-point margin was, damped when the
/// higher-rated player wins (a favourite crushing an underdog is less surprising than the reverse):
///
///   expected  = 1 / (1 + 10^((opponentRating - rating) / 400))
///   score     = 1 for a win, 0.5 for a draw, 0 for a loss
///   margin    = ln(|VP difference| + 1) / ln(ReferenceMargin + 1)   (1.0 at a 20-VP win; 1.0 for draws)
///   gapDamp   = GapScale / (winnerRatingLead * 0.001 + GapScale)     (below 1 when the favourite wins)
///   change    = K × margin × gapDamp × (score − expected)
///
/// K comes from the phase (5 / 10 / 10 / 20), so 2000-point games move ratings the most.
/// The two players' changes are always equal and opposite. Ratings are rounded to 2 decimals.
/// </summary>
public static class EloCalculator
{
    /// <summary>A win by this many VP gets a margin multiplier of exactly 1.</summary>
    public const int ReferenceMargin = 20;

    /// <summary>How strongly a rating lead damps the winner's gain (FiveThirtyEight-style constant).</summary>
    public const double GapScale = 2.2;

    public readonly record struct EloChange(double DeltaA, double DeltaB, double NewRatingA, double NewRatingB);

    public static EloChange Calculate(double ratingA, double ratingB, int vpA, int vpB, double kFactor)
    {
        var expectedA = 1.0 / (1.0 + Math.Pow(10, (ratingB - ratingA) / 400.0));
        var scoreA = vpA > vpB ? 1.0 : vpA < vpB ? 0.0 : 0.5;

        var multiplier = 1.0;
        if (vpA != vpB)
        {
            var margin = Math.Log(Math.Abs(vpA - vpB) + 1) / Math.Log(ReferenceMargin + 1);
            var winnerLead = vpA > vpB ? ratingA - ratingB : ratingB - ratingA;
            var gapDamp = GapScale / (winnerLead * 0.001 + GapScale);
            multiplier = margin * gapDamp;
        }

        var deltaA = Math.Round(kFactor * multiplier * (scoreA - expectedA), 2);
        return new EloChange(deltaA, -deltaA, Math.Round(ratingA + deltaA, 2), Math.Round(ratingB - deltaA, 2));
    }
}
