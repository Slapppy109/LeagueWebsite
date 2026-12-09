using LeagueApi.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

public class PhotoConfiguration : IEntityTypeConfiguration<Photo>
{
    public void Configure(EntityTypeBuilder<Photo> e)
    {
        e.ToTable("Photos");
        e.HasKey(x => x.Id);
        e.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedByPlayerId);
        e.HasOne(x => x.Match).WithMany(m => m.Photos).HasForeignKey(x => x.MatchId);
    }
}
