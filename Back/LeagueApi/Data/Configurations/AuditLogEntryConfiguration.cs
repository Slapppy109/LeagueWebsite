using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> e)
    {
        e.ToTable("AuditLog");
        e.HasKey(x => x.Id);
        e.HasOne<League>().WithMany().HasForeignKey(x => x.LeagueId);
        e.HasOne<Player>().WithMany().HasForeignKey(x => x.ActorPlayerId);
    }
}
