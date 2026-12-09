using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PlayerConfiguration : IEntityTypeConfiguration<Player>
{
    public void Configure(EntityTypeBuilder<Player> e)
    {
        e.ToTable("Players");
        e.HasKey(x => x.Id);
        e.HasIndex(x => x.UserId).IsUnique();
    }
}
