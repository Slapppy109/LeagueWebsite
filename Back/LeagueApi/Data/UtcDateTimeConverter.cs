using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LeagueApi.Data;

/// <summary>
/// SQLite stores dates as text with no time zone, so EF reads them back as DateTimeKind.Unspecified.
/// Every timestamp in this database is UTC, so mark values as UTC when reading (and convert local times when writing).
/// That way they serialize to JSON with a trailing "Z" and the browser shows the right local time.
/// </summary>
public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}
