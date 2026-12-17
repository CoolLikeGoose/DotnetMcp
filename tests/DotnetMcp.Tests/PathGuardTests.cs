using ModelContextProtocol;

namespace DotnetMcp.Tests;

public sealed class PathGuardTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly PathGuard _guard;

    public PathGuardTests() => _guard = new PathGuard(_temp.Root);

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("file.txt")]
    [InlineData("src/app/Program.cs")]
    [InlineData("src/../file.txt")]
    [InlineData(".gitignore")]
    public void Resolve_PathInsideRoot_ReturnsFullPath(string path)
    {
        var result = _guard.Resolve(path);

        Assert.Equal(Path.GetFullPath(path, _temp.Root), result);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../outside.txt")]
    [InlineData("src/../../outside.txt")]
    public void Resolve_PathOutsideRoot_Throws(string path) =>
        Assert.Throws<McpException>(() => _guard.Resolve(path));

    [Fact]
    public void Resolve_SiblingWithSamePrefix_Throws()
    {
        var sibling = _temp.Root + "-other/file.txt";

        Assert.Throws<McpException>(() => _guard.Resolve(sibling));
    }

    [Theory]
    [InlineData(".git")]
    [InlineData(".git/config")]
    [InlineData(".GIT/hooks/pre-commit")]
    [InlineData(".git./config")]
    [InlineData("src/.git/config")]
    public void Resolve_GitDirectory_Throws(string path) =>
        Assert.Throws<McpException>(() => _guard.Resolve(path));
}
