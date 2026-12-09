namespace LeagueApi.Data.Entities;

/// <summary>
/// AuditLog (optional table): manager actions such as match overrides and adjustments.
/// Only use this after running Tables/AuditLog.sql, since 00_run_all.sql skips it by default.
/// </summary>
public class AuditLogEntry
{
    public int Id { get; set; }
    public int? LeagueId { get; set; }
    public int ActorPlayerId { get; set; }
    public string Action { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public string EntityId { get; set; } = null!;
    /// <summary>JSON of the old and new values.</summary>
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
