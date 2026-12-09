using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class LeagueMemberConfiguration : IEntityTypeConfiguration<LeagueMember>
{
    public void Configure(EntityTypeBuilder<LeagueMember> e)
    {
        e.ToTable("LeagueMembers");
        e.HasKey(x => new { x.LeagueId, x.PlayerId });
        e.Property(x => x.Role).HasConversion<string>();
        e.HasOne(x => x.League).WithMany(l => l.Members).HasForeignKey(x => x.LeagueId);
        e.HasOne(x => x.Player).WithMany(p => p.Memberships).HasForeignKey(x => x.PlayerId);
    }
}
