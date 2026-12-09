using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PointAdjustmentConfiguration : IEntityTypeConfiguration<PointAdjustment>
{
    public void Configure(EntityTypeBuilder<PointAdjustment> e)
    {
        e.ToTable("PointAdjustments");
        e.HasKey(x => x.Id);
        e.HasOne<League>().WithMany().HasForeignKey(x => x.LeagueId);
        e.HasOne(x => x.Phase).WithMany().HasForeignKey(x => x.PhaseId);
        e.HasOne(x => x.Player).WithMany().HasForeignKey(x => x.PlayerId);
        e.HasOne(x => x.Match).WithMany().HasForeignKey(x => x.MatchId);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.IssuedBy);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.RevokedBy);
    }
}
