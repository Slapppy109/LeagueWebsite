using LeagueApi.Data.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

// The SQL views the API reads, mapped as read-only keyless entities (vw_LeagueStandings is built on
// vw_PlayerMatchPoints, which the API doesn't read itself).

public class LeagueStandingRowConfiguration : IEntityTypeConfiguration<LeagueStandingRow>
{
    public void Configure(EntityTypeBuilder<LeagueStandingRow> e) => e.HasNoKey().ToView("vw_LeagueStandings");
}

public class PlayerRecordRowConfiguration : IEntityTypeConfiguration<PlayerRecordRow>
{
    public void Configure(EntityTypeBuilder<PlayerRecordRow> e) => e.HasNoKey().ToView("vw_PlayerRecord");
}
