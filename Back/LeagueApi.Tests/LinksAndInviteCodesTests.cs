using System.Text.RegularExpressions;
using LeagueApi.Auth;
using LeagueApi.Domain;

namespace LeagueApi.Tests;

public class LinksTests
{
    [Theory]
    [InlineData("https://www.newrecruit.eu/app/list/abc", "https://www.newrecruit.eu/app/list/abc")]
    [InlineData("  https://example.com/report  ", "https://example.com/report")]
    [InlineData("HTTPS://Example.com/Report", "https://Example.com/Report")]
    public void Keeps_https_links_with_a_lowercase_prefix(string input, string expected) =>
        Assert.Equal(expected, Links.NormalizeHttps(input));

    [Theory]
    [InlineData("http://example.com/report")]
    [InlineData("ftp://example.com/list")]
    [InlineData("example.com/report")]
    [InlineData("https://example.com/a b")]
    [InlineData("https://example.com/one https://example.com/two")]
    [InlineData("not a link")]
    [InlineData("")]
    public void Refuses_anything_but_one_https_link(string input) =>
        Assert.Null(Links.NormalizeHttps(input));

    [Fact]
    public void Refuses_links_over_2000_characters() =>
        Assert.Null(Links.NormalizeHttps("https://example.com/" + new string('a', 2000)));
}

public class InviteCodesTests
{
    [Fact]
    public void Codes_are_three_groups_of_four_without_look_alike_characters()
    {
        for (var i = 0; i < 200; i++)
        {
            var code = InviteCodes.Generate();
            Assert.Matches(new Regex("^[A-HJKMNP-Z2-9]{4}-[A-HJKMNP-Z2-9]{4}-[A-HJKMNP-Z2-9]{4}$"), code);
        }
    }

    [Fact]
    public void Codes_differ()
    {
        var codes = Enumerable.Range(0, 100).Select(_ => InviteCodes.Generate()).ToHashSet();

        Assert.Equal(100, codes.Count);
    }

    [Fact]
    public void Normalize_ignores_case_dashes_and_spaces() =>
        Assert.Equal("K7QM3XPD9TRW", InviteCodes.Normalize("k7qm 3xpd-9trw"));

    [Fact]
    public void Hash_is_the_same_however_the_code_is_typed()
    {
        Assert.Equal(InviteCodes.Hash("K7QM-3XPD-9TRW"), InviteCodes.Hash(" k7qm 3xpd 9trw "));
        Assert.NotEqual(InviteCodes.Hash("K7QM-3XPD-9TRW"), InviteCodes.Hash("K7QM-3XPD-9TRX"));
    }

    [Fact]
    public void Hash_is_lowercase_hex_sha256() =>
        Assert.Matches(new Regex("^[0-9a-f]{64}$"), InviteCodes.Hash("K7QM-3XPD-9TRW"));
}
