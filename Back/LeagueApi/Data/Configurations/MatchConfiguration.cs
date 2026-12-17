using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

// The database also has composite foreign keys (the phase must belong to the league, both players must be
// league members). EF only needs the simple ones below to load navigations; SQLite still enforces the rest.
public class MatchConfiguration : IEntityTypeConfiguration<Match>
{
    public void Configure(EntityTypeBuilder<Match> e)
    {
        e.ToTable("Matches");
        e.HasKey(x => x.Id);
        e.Property(x => x.Status).HasConversion<string>();
        e.Property(x => x.ResultType).HasConversion<string>();

        e.HasOne(x => x.League).WithMany(l => l.Matches).HasForeignKey(x => x.LeagueId);
        e.HasOne(x => x.Phase).WithMany(p => p.Matches).HasForeignKey(x => x.PhaseId);
        e.HasOne(x => x.Player1).WithMany().HasForeignKey(x => x.Player1Id);
        e.HasOne(x => x.Player2).WithMany().HasForeignKey(x => x.Player2Id);
        e.HasOne(x => x.Winner).WithMany().HasForeignKey(x => x.WinnerId);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.SubmittedBy);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.ConfirmedBy);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.DisputedBy);
    }
}
