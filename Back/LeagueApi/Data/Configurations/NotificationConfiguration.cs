using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> e)
    {
        e.ToTable("Notifications");
        e.HasKey(x => x.Id);
        e.HasOne(x => x.Recipient).WithMany().HasForeignKey(x => x.RecipientPlayerId);
        e.HasOne<League>().WithMany().HasForeignKey(x => x.LeagueId);
        e.HasOne(x => x.Match).WithMany().HasForeignKey(x => x.MatchId);
        e.HasOne<LeaguePhase>().WithMany().HasForeignKey(x => x.PhaseId);
        e.HasOne<Invite>().WithMany().HasForeignKey(x => x.InviteId);
    }
}
