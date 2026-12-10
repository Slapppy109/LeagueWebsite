namespace LeagueApi.Contracts;

/// <summary>
/// One item in the notification dropdown.
/// Kind "Action": it stays until the match is confirmed or disputed (CanConfirm / CanDispute say which buttons to show;
///   use POST /api/matches/{matchId}/confirm or /dispute).
/// Kind "Action" with UploadBeforePhoto: the start-of-phase request; it stays until the before photo is uploaded
///   (POST /api/leagues/{leagueId}/phases/{phaseId}/painting/before), or the player ignores it (CanIgnore:
///   POST /api/notifications/{id}/ignore). Either way the player isn't asked again for that phase.
/// Kind "Action" with CanAnswerInvite: a league invite (InviteId). It stays until the player joins or declines
///   (POST /api/invites/{inviteId}/accept or /decline), or the invite is cancelled or expires.
/// Kind "Read": it stays until the user marks it as read (POST /api/notifications/{id}/read).
/// </summary>
public record NotificationItem(
    int Id, string Type, string Kind, string Title, string Message,
    int LeagueId, string LeagueName, int? MatchId, int? PhaseId,
    DateTime CreatedAt, DateTime? AutoConfirmsAt,
    bool CanConfirm, bool CanDispute, bool UploadBeforePhoto, bool CanIgnore,
    int? InviteId = null, bool CanAnswerInvite = false);

/// <summary>Everything still in the dropdown. HasAny drives the red dot.</summary>
public record NotificationList(int ActionCount, int UnreadCount, bool HasAny, List<NotificationItem> Items);

/// <summary>Just the counts, for checking the red dot without loading the list.</summary>
public record NotificationCount(int ActionCount, int UnreadCount, bool HasAny);
