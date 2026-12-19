using LeagueApi.Data.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

// The SQL views the API reads, mapped as read-only keyless entities (vPlayerMatchPoints and vPhaseStandings exist in
// the database too, but nothing here reads them).

public class LeagueStandingRowConfiguration : IEntityTypeConfiguration<LeagueStandingRow>
{
    public void Configure(EntityTypeBuilder<LeagueStandingRow> e) => e.HasNoKey().ToView("vw_LeagueStandings");
}

public class PlayerRecordRowConfiguration : IEntityTypeConfiguration<PlayerRecordRow>
{
    public void Configure(EntityTypeBuilder<PlayerRecordRow> e) => e.HasNoKey().ToView("vw_PlayerRecord");
}
