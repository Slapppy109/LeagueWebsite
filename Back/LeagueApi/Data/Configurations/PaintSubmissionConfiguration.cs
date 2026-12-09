using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PaintSubmissionConfiguration : IEntityTypeConfiguration<PaintSubmission>
{
    public void Configure(EntityTypeBuilder<PaintSubmission> e)
    {
        e.ToTable("PaintSubmissions");
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.PhaseId, x.PlayerId }).IsUnique();
        e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.PhaseId);
        e.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
        e.HasOne(x => x.BeforePhoto).WithMany().HasForeignKey(x => x.BeforePhotoId);
        e.HasOne(x => x.AfterPhoto).WithMany().HasForeignKey(x => x.AfterPhotoId);
    }
}
