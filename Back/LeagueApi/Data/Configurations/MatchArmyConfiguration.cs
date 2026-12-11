using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class MatchArmyConfiguration : IEntityTypeConfiguration<MatchArmy>
{
    public void Configure(EntityTypeBuilder<MatchArmy> e)
    {
        e.ToTable("MatchArmies");
        e.HasKey(x => new { x.MatchId, x.PlayerId });
        e.Property(x => x.ForceDisposition).HasConversion<string>();
        e.HasOne(x => x.Match).WithMany(m => m.Armies).HasForeignKey(x => x.MatchId);
        e.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
    }
}
