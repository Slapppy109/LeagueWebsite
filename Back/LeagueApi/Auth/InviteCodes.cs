using System.Security.Cryptography;
using System.Text;

namespace LeagueApi.Auth;

/// <summary>
/// Invite codes look like "K7QM-3XPD-9TRW": 12 characters from an alphabet without look-alikes (no 0/O, 1/I/L),
/// about 59 bits of randomness. Only the SHA-256 hash of the normalised code is stored in Invites.CodeHash.
/// </summary>
public static class InviteCodes
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int Length = 12;
    private const int GroupSize = 4;

    /// <summary>The literal written to Invites.CreatedByUserId for the automatic first-run invite.</summary>
    public const string SystemCreator = "system";

    public static string Generate()
    {
        var chars = new char[Length];
        for (var i = 0; i < Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        var raw = new string(chars);
        return string.Join('-', Enumerable.Range(0, Length / GroupSize).Select(g => raw.Substring(g * GroupSize, GroupSize)));
    }

    /// <summary>Uppercases and removes dashes and spaces, so "k7qm 3xpd-9trw" matches "K7QM-3XPD-9TRW".</summary>
    public static string Normalize(string code) =>
        new(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Lowercase hex SHA-256 of the normalised code (64 characters).</summary>
    public static string Hash(string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(code))));
}
