namespace DotnetMcp.Tests;

public sealed class GitOutputFilterTests
{
    private static readonly DenyList Deny = new(DenyList.Defaults);
    private static bool IsDenied(string path) => Deny.IsDenied(path);

    [Fact]
    public void FilterStatus_HidesDeniedFilesAndCountsThem()
    {
        var status = " M Program.cs\n?? .env\nR  old.txt -> src/.env.local\n?? NewFile.cs\n";

        var result = GitOutputFilter.FilterStatus(status, IsDenied);

        Assert.Equal(" M Program.cs\n?? NewFile.cs\n[2 file(s) hidden by the deny list]", result);
    }

    [Fact]
    public void FilterStatus_NothingDenied_ReturnsLinesUnchanged()
    {
        var result = GitOutputFilter.FilterStatus(" M Program.cs\n", IsDenied);

        Assert.Equal(" M Program.cs", result);
    }

    [Fact]
    public void FilterDiff_RemovesDeniedSectionOnly()
    {
        var diff = string.Join('\n',
            "diff --git a/Program.cs b/Program.cs",
            "--- a/Program.cs",
            "+++ b/Program.cs",
            "+visible",
            "diff --git a/.env b/.env",
            "--- a/.env",
            "+++ b/.env",
            "+TOKEN=secret-value",
            "diff --git a/src/Other.cs b/src/Other.cs",
            "+also visible");

        var result = GitOutputFilter.FilterDiff(diff, IsDenied);

        Assert.DoesNotContain("secret-value", result);
        Assert.Contains("+visible", result);
        Assert.Contains("+also visible", result);
        Assert.Contains("[diff of .env hidden by the deny list]", result);
    }
}
