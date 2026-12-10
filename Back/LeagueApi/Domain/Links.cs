namespace LeagueApi.Domain;

public static class Links
{
    /// <summary>
    /// Returns the link with a lowercase "https://" prefix (the database checks for exactly that),
    /// or null if it isn't a single absolute https address.
    /// </summary>
    public static string? NormalizeHttps(string value)
    {
        value = value.Trim();
        if (value.Length > 2000 || value.Any(char.IsWhiteSpace)) return null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host)) return null;
        return "https://" + value[8..];
    }
}
