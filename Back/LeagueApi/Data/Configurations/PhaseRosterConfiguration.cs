using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PhaseRosterConfiguration : IEntityTypeConfiguration<PhaseRoster>
{
    public void Configure(EntityTypeBuilder<PhaseRoster> e)
    {
        e.ToTable("PhaseRosters");
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.PhaseId, x.PlayerId }).IsUnique();
        e.Property(x => x.ForceDisposition).HasConversion<string>();
        e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.PhaseId);
        e.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
    }
}
