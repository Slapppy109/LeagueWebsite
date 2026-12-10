using LeagueApi.Contracts;
using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class InviteConfiguration : IEntityTypeConfiguration<Invite>
{
    public void Configure(EntityTypeBuilder<Invite> e)
    {
        e.ToTable("Invites");
        e.HasKey(x => x.Id);
        e.Property(x => x.CodeHash).HasMaxLength(64);
        e.HasIndex(x => x.CodeHash).IsUnique();
        e.Property(x => x.Note).HasMaxLength(InviteRules.NoteMaxLength);
        e.HasOne(x => x.League).WithMany().HasForeignKey(x => x.LeagueId);
        e.HasOne<Invite>().WithMany().HasForeignKey(x => x.ReplacedByInviteId);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.InvitedPlayerId);
    }
}
