using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class LeaguePhaseConfiguration : IEntityTypeConfiguration<LeaguePhase>
{
    public void Configure(EntityTypeBuilder<LeaguePhase> e)
    {
        e.ToTable("LeaguePhases");
        e.HasKey(x => x.Id);
        e.Property(x => x.Status).HasConversion<string>();
        e.HasIndex(x => new { x.LeagueId, x.PhaseNumber }).IsUnique();
        e.HasOne(x => x.League).WithMany(l => l.Phases).HasForeignKey(x => x.LeagueId);
    }
}
