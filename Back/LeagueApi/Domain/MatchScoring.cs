using LeagueApi.Data.Entities;

namespace LeagueApi.Domain;

public enum Outcome
{
    Win,
    Loss,
    Draw
}

/// <summary>League points (LP) for a result, from the phase's scoring rules.</summary>
public static class MatchScoring
{
    public static Outcome OutcomeFor(int myVp, int opponentVp) =>
        myVp > opponentVp ? Outcome.Win : myVp < opponentVp ? Outcome.Loss : Outcome.Draw;

    public static int LeaguePoints(LeaguePhase phase, Outcome outcome) => outcome switch
    {
        Outcome.Win => phase.WinPoints,
        Outcome.Loss => phase.LossPoints,
        _ => phase.DrawPoints
    };
}
