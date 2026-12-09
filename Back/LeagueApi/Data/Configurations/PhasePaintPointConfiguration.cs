using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PhasePaintPointConfiguration : IEntityTypeConfiguration<PhasePaintPoint>
{
    public void Configure(EntityTypeBuilder<PhasePaintPoint> e)
    {
        e.ToTable("PhasePaintPoints");
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.PhaseId, x.PlayerId }).IsUnique();
        e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.PhaseId);
        e.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.ConfirmedBy);
    }
}
