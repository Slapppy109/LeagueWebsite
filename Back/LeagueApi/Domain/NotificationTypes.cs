namespace LeagueApi.Domain;

/// <summary>
/// Every bell item's Type (Notifications.Type). The front end compares some of these strings too
/// (Front/src/components/NotificationBell.vue), so a rename needs both sides.
/// </summary>
public static class NotificationTypes
{
    public const string MatchConfirmationRequested = "MatchConfirmationRequested";
    public const string MatchNoShowReported = "MatchNoShowReported";
    public const string MatchConfirmed = "MatchConfirmed";
    public const string MatchDisputed = "MatchDisputed";
    public const string MatchNoShowRecorded = "MatchNoShowRecorded";
    public const string MatchDisputeSettled = "MatchDisputeSettled";
    public const string MatchNotPlayed = "MatchNotPlayed";
    public const string MatchScheduled = "MatchScheduled";
    public const string BeforePhotoRequested = "BeforePhotoRequested";
    public const string LeagueInviteReceived = "LeagueInviteReceived";
    public const string InviteAccepted = "InviteAccepted";
    public const string InviteDeclined = "InviteDeclined";
    public const string PaintPointsAwarded = "PaintPointsAwarded";
    public const string PointsAdjusted = "PointsAdjusted";
    public const string RulesUpdated = "RulesUpdated";
}
