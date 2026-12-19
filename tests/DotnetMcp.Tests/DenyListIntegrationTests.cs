using DotnetMcp.Tools;
using ModelContextProtocol;

namespace DotnetMcp.Tests;

public sealed class DenyListIntegrationTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly PathGuard _guard;
    private readonly FileTools _tools;

    public DenyListIntegrationTests()
    {
        _guard = new PathGuard(_temp.Root, new DenyList(DenyList.Defaults));
        _tools = new FileTools(_guard);

        File.WriteAllText(Path.Combine(_temp.Root, ".env"), "TOKEN=secret-value");
        File.WriteAllText(Path.Combine(_temp.Root, ".env.example"), "TOKEN=");
        File.WriteAllText(Path.Combine(_temp.Root, "Program.cs"), "// secret-value is not here");
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Resolve_DeniedFile_Throws() =>
        Assert.Throws<McpException>(() => _guard.Resolve(".env"));

    [Fact]
    public void ReadFile_DeniedFile_Throws() =>
        Assert.Throws<McpException>(() => _tools.ReadFile(".env"));

    [Fact]
    public void WriteTools_DeniedFile_Throw()
    {
        Assert.Throws<McpException>(() => _tools.CreateFile("new/.env.local", "x"));
        Assert.Throws<McpException>(() => _tools.ReplaceInFile(".env", [new ReplaceEdit("secret", "other")]));
        Assert.Throws<McpException>(() => _tools.DeleteFile(".env"));
        Assert.Equal("TOKEN=secret-value", File.ReadAllText(Path.Combine(_temp.Root, ".env")));
    }

    [Fact]
    public void ListFiles_HidesDeniedFiles()
    {
        var listing = _tools.ListFiles();

        Assert.DoesNotContain(".env\n", listing + "\n");
        Assert.Contains(".env.example", listing);
        Assert.Contains("Program.cs", listing);
    }

    [Fact]
    public void Search_DoesNotLeakDeniedFileContent()
    {
        var result = _tools.Search("secret-value");

        Assert.DoesNotContain(".env:", result);
        Assert.Contains("Program.cs", result);
    }
}
