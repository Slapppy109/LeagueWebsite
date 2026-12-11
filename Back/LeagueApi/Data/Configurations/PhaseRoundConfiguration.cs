using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PhaseRoundConfiguration : IEntityTypeConfiguration<PhaseRound>
{
    public void Configure(EntityTypeBuilder<PhaseRound> e)
    {
        e.ToTable("PhaseRounds");
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.PhaseId, x.RoundNumber }).IsUnique();
        e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.PhaseId);
    }
}
