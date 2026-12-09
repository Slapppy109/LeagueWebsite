namespace LeagueApi.Data.Entities;

/// <summary>PaintSubmissions: one per player per phase, with a before photo (phase start) and an after photo (phase end).</summary>
public class PaintSubmission
{
    public int Id { get; set; }
    public int PhaseId { get; set; }
    public int PlayerId { get; set; }
    public string Description { get; set; } = "";
    public Guid? BeforePhotoId { get; set; }
    public DateTime? BeforeAt { get; set; }
    public Guid? AfterPhotoId { get; set; }
    public DateTime? AfterAt { get; set; }

    public LeaguePhase Phase { get; set; } = null!;
    public Player Player { get; set; } = null!;
    public Photo? BeforePhoto { get; set; }
    public Photo? AfterPhoto { get; set; }
}
