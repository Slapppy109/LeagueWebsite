using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class RatingHistoryEntryConfiguration : IEntityTypeConfiguration<RatingHistoryEntry>
{
    public void Configure(EntityTypeBuilder<RatingHistoryEntry> e)
    {
        e.ToTable("RatingHistory");
        e.HasKey(x => x.Id);
        e.HasIndex(x => new { x.MatchId, x.PlayerId }).IsUnique();
        e.HasOne<League>().WithMany().HasForeignKey(x => x.LeagueId);
        e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.PhaseId);
        e.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
        e.HasOne(x => x.Match).WithMany().HasForeignKey(x => x.MatchId);
    }
}
