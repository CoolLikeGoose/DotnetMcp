namespace DotnetMcp.Tests;

public sealed class DenyListTests
{
    private static DenyList Defaults(params string[] extra) => new([.. DenyList.Defaults, .. extra]);

    [Theory]
    [InlineData(".env")]
    [InlineData(".env.local")]
    [InlineData("src/.env.production")]
    [InlineData("certs/server.pfx")]
    [InlineData("KEY.PEM")]
    [InlineData("app/secrets.json")]
    [InlineData("home/id_rsa")]
    [InlineData("home/id_rsa.pub")]
    [InlineData(@"src\.env")]
    public void DefaultPatterns_DenySecrets(string path) =>
        Assert.True(Defaults().IsDenied(path));

    [Theory]
    [InlineData("Program.cs")]
    [InlineData("src/appsettings.json")]
    [InlineData("README.md")]
    [InlineData("monkey.cs")]
    [InlineData("environment.txt")]
    [InlineData(".")]
    public void DefaultPatterns_AllowOrdinaryFiles(string path) =>
        Assert.False(Defaults().IsDenied(path));

    [Theory]
    [InlineData(".env.example")]
    [InlineData("src/.env.sample")]
    [InlineData("secrets.json.template")]
    public void Templates_AreAllowed(string path) =>
        Assert.False(Defaults().IsDenied(path));

    [Fact]
    public void ExtraPattern_WithoutSlash_MatchesAnyDirectory()
    {
        var deny = Defaults("private");

        Assert.True(deny.IsDenied("src/private/notes.txt"));
        Assert.True(deny.IsDenied("private"));
        Assert.False(deny.IsDenied("src/public/notes.txt"));
    }

    [Theory]
    [InlineData("config/prod/db.json", true)]
    [InlineData("config/prod/nested/db.json", true)]
    [InlineData("config/dev/db.json", false)]
    [InlineData("other/config/prod/db.json", false)]
    public void ExtraPattern_WithSlash_MatchesWholePath(string path, bool denied) =>
        Assert.Equal(denied, Defaults("config/prod/**").IsDenied(path));

    [Theory]
    [InlineData("db.local.json", true)]
    [InlineData("src/db.local.json", true)]
    [InlineData("db.json", false)]
    public void DoubleStarPrefix_MatchesAtAnyDepth(string path, bool denied) =>
        Assert.Equal(denied, Defaults("**/db.local.json").IsDenied(path));

    [Fact]
    public void None_DeniesNothing() =>
        Assert.False(DenyList.None.IsDenied(".env"));
}
