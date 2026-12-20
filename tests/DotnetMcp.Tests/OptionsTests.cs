namespace DotnetMcp.Tests;

public sealed class OptionsTests
{
    [Fact]
    public void Parse_RootOnly_UsesDefaultDenyList()
    {
        var options = Options.Parse(["C:/project"]);

        Assert.NotNull(options);
        Assert.Equal("C:/project", options.Root);
        Assert.True(options.DenyList.IsDenied(".env"));
    }

    [Fact]
    public void Parse_DenyArguments_AreAddedToDefaults()
    {
        var options = Options.Parse(["C:/project", "--deny", "private", "--deny", "**/db.local.json"]);

        Assert.NotNull(options);
        Assert.True(options.DenyList.IsDenied("private/a.txt"));
        Assert.True(options.DenyList.IsDenied("src/db.local.json"));
        Assert.True(options.DenyList.IsDenied(".env"));
    }

    [Fact]
    public void Parse_NoDefaultDeny_KeepsOnlyCustomPatterns()
    {
        var options = Options.Parse(["--no-default-deny", "C:/project", "--deny", "private"]);

        Assert.NotNull(options);
        Assert.False(options.DenyList.IsDenied(".env"));
        Assert.True(options.DenyList.IsDenied("private"));
    }

    [Fact]
    public void Parse_NoSecretScan_DisablesScanning()
    {
        Assert.True(Options.Parse(["C:/project"])!.SecretScan);
        Assert.False(Options.Parse(["C:/project", "--no-secret-scan"])!.SecretScan);
    }

    [Fact]
    public void Parse_InvalidArguments_ReturnsNull()
    {
        string[][] invalid =
        [
            [],
            ["--deny", "x"],
            ["C:/project", "--deny"],
            ["C:/project", "--unknown"],
            ["C:/one", "C:/two"]
        ];

        foreach (var args in invalid)
            Assert.Null(Options.Parse(args));
    }
}
