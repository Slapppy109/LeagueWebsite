namespace LeagueApi.Data.Enums;

/// <summary>
/// Warhammer 40,000 (11th edition) Force Disposition: what an army is trying to do in a battle. Each player picks one
/// per battle, and the pair decides their primary missions. Stored as text in PhaseRosters / MatchArmies.ForceDisposition.
/// </summary>
public enum ForceDisposition
{
    TakeAndHold,
    Disruption,
    PurgeTheFoe,
    PriorityAssets,
    Reconnaissance
}
