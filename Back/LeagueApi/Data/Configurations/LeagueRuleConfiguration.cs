using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class LeagueRuleConfiguration : IEntityTypeConfiguration<LeagueRule>
{
    public void Configure(EntityTypeBuilder<LeagueRule> e)
    {
        e.ToTable("LeagueRules");
        e.HasKey(x => x.Id);
        e.HasOne(x => x.League).WithMany(l => l.Rules).HasForeignKey(x => x.LeagueId);
    }
}
