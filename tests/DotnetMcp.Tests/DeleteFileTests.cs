using DotnetMcp.Tools;
using ModelContextProtocol;

namespace DotnetMcp.Tests;

public sealed class DeleteFileTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FileTools _tools;

    public DeleteFileTests() => _tools = new FileTools(new PathGuard(_temp.Root));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void DeletesFile()
    {
        var file = Path.Combine(_temp.Root, "file.txt");
        File.WriteAllText(file, "text");

        _tools.DeleteFile("file.txt");

        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("missing.txt")]
    [InlineData("dir")]
    [InlineData(".git/config")]
    [InlineData("../outside.txt")]
    public void InvalidPath_Throws(string path)
    {
        Directory.CreateDirectory(Path.Combine(_temp.Root, "dir"));

        Assert.Throws<McpException>(() => _tools.DeleteFile(path));
    }
}
