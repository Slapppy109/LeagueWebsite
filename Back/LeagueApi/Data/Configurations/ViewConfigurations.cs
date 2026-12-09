using LeagueApi.Data.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeagueApi.Data.Configurations;

// The four SQL views, mapped as read-only keyless entities.

public class PlayerMatchPointsRowConfiguration : IEntityTypeConfiguration<PlayerMatchPointsRow>
{
    public void Configure(EntityTypeBuilder<PlayerMatchPointsRow> e) => e.HasNoKey().ToView("vw_PlayerMatchPoints");
}

public class LeagueStandingRowConfiguration : IEntityTypeConfiguration<LeagueStandingRow>
{
    public void Configure(EntityTypeBuilder<LeagueStandingRow> e) => e.HasNoKey().ToView("vw_LeagueStandings");
}

public class PhaseStandingRowConfiguration : IEntityTypeConfiguration<PhaseStandingRow>
{
    public void Configure(EntityTypeBuilder<PhaseStandingRow> e) => e.HasNoKey().ToView("vw_PhaseStandings");
}

public class PlayerRecordRowConfiguration : IEntityTypeConfiguration<PlayerRecordRow>
{
    public void Configure(EntityTypeBuilder<PlayerRecordRow> e) => e.HasNoKey().ToView("vw_PlayerRecord");
}
