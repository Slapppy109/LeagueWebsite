using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class RuleVersionConfiguration : IEntityTypeConfiguration<RuleVersion>
{
    public void Configure(EntityTypeBuilder<RuleVersion> e)
    {
        e.ToTable("RuleVersions");
        e.HasKey(x => x.Id);
        e.HasOne<League>().WithMany().HasForeignKey(x => x.LeagueId);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.PublishedBy);
    }
}
