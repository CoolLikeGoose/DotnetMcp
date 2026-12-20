namespace DotnetMcp.Tests;

public sealed class SecretScannerTests
{
    // fake credentials are assembled from pieces so that this file does not trigger the scanner itself
    private static readonly string Aws = "AKIA" + "IOSFODNN7EXAMPLE";

    private static string Diff(string file, int startLine, params string[] added) =>
        $"diff --git a/{file} b/{file}\n--- a/{file}\n+++ b/{file}\n@@ -0,0 +{startLine},{added.Length} @@\n"
        + string.Join('\n', added.Select(l => "+" + l));

    private static readonly SecretScanner Scanner = new();

    [Fact]
    public void Scan_FindsSecretAndReportsFileLineAndKindOnly()
    {
        var findings = Scanner.Scan(Diff("src/A.cs", 1, "var x = 1;", "var key = \"" + Aws + "\";"));

        var finding = Assert.Single(findings);
        Assert.Equal(new SecretFinding("src/A.cs", 2, "AWS access key"), finding);
        Assert.DoesNotContain(Aws, finding.ToString());
    }

    [Fact]
    public void Scan_RecognizesCommonCredentialFormats()
    {
        (string Kind, string Line)[] samples =
        [
            ("AWS access key", "key = " + Aws),
            ("GitHub token", "t = ghp" + "_" + new string('a', 36)),
            ("private key", "-----BEGIN " + "RSA PRIVATE KEY-----"),
            ("Slack token", "xoxb" + "-1234567890-abcdefghij"),
            ("Stripe key", "sk" + "_live_" + "abcdefghij0123456789"),
            ("Google API key", "AIza" + new string('a', 35)),
            ("AI provider API key", "sk" + "-ant-" + new string('a', 30)),
            ("JWT", "eyJhbGciOiJIUzI1NiJ9" + ".eyJzdWIiOiIxMjM0NTY3ODkwIn0" + ".abcdefghijk"),
            ("password in connection string", "Server=x;Pass" + "word=Sup3rS3cret;"),
            ("hard-coded secret", "var apiKey = \"" + "a1b2c3d4e5f6g7h8i9" + "\";")
        ];

        foreach (var (kind, line) in samples)
        {
            var finding = Assert.Single(Scanner.Scan(Diff("f.txt", 1, line)));
            Assert.Equal(kind, finding.Kind);
        }
    }

    [Fact]
    public void Scan_IgnoresOrdinaryCodeAndPlaceholders()
    {
        var findings = Scanner.Scan(Diff("src/A.cs", 1,
            "var x = 1;",
            "var apiKey = \"your-api-key-goes-here\";",
            "var password = \"changeme123456789\";",
            "var token = \"abcdefghijklmnopqrst\";",
            "var conn = \"Server=x;Pass" + "word={password}\";"));

        Assert.Empty(findings);
    }

    [Fact]
    public void Scan_SkipsLinesWithIgnoreMarker()
    {
        var findings = Scanner.Scan(Diff("a.txt", 1, "key = " + Aws + " // " + SecretScanner.IgnoreMarker));

        Assert.Empty(findings);
    }

    [Fact]
    public void Scan_OnlyLooksAtAddedLinesOfExistingFiles()
    {
        var diff = $"diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -3 +3 @@\n-key = {Aws}\n+key = removed\n"
            + $"diff --git a/gone.txt b/gone.txt\n--- a/gone.txt\n+++ /dev/null\n@@ -1 +0,0 @@\n-key = {Aws}";

        Assert.Empty(Scanner.Scan(diff));
    }

    [Fact]
    public void Scan_UsesTheHunkStartForLineNumbers()
    {
        var findings = Scanner.Scan(Diff("a.txt", 12, "one", "two", Aws));

        Assert.Equal(14, Assert.Single(findings).Line);
    }

    [Fact]
    public void Scan_ReportsSeveralFiles()
    {
        var diff = Diff("a.txt", 1, Aws) + "\n" + Diff("dir/b.txt", 5, "ok", Aws);

        var findings = Scanner.Scan(diff);

        Assert.Equal(new[] { ("a.txt", 1), ("dir/b.txt", 6) }, findings.Select(f => (f.File, f.Line)));
    }

    [Fact]
    public void Enabled_ReflectsConstructorArgument()
    {
        Assert.True(new SecretScanner().Enabled);
        Assert.False(new SecretScanner(enabled: false).Enabled);
    }
}
