using System.Text;
using DotnetMcp.Tools;
using ModelContextProtocol;

namespace DotnetMcp.Tests;

public sealed class ReplaceInFileTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FileTools _tools;
    private readonly string _file;

    public ReplaceInFileTests()
    {
        _tools = new FileTools(new PathGuard(_temp.Root));
        _file = Path.Combine(_temp.Root, "file.txt");
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void ReplacesSingleOccurrence()
    {
        File.WriteAllText(_file, "one two three");

        _tools.ReplaceInFile("file.txt", "two", "2");

        Assert.Equal("one 2 three", File.ReadAllText(_file));
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing")]
    [InlineData("a")]
    [InlineData("aa")]
    public void InvalidOldText_ThrowsAndKeepsFile(string oldText)
    {
        File.WriteAllText(_file, "aaa");

        Assert.Throws<McpException>(() => _tools.ReplaceInFile("file.txt", oldText, "b"));
        Assert.Equal("aaa", File.ReadAllText(_file));
    }

    [Fact]
    public void KeepsCrlfLineEndings()
    {
        File.WriteAllText(_file, "one\r\ntwo\r\nthree\r\n");

        _tools.ReplaceInFile("file.txt", "one\ntwo", "1\n2");

        Assert.Equal("1\r\n2\r\nthree\r\n", File.ReadAllText(_file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KeepsBomAsItWas(bool withBom)
    {
        File.WriteAllText(_file, "привет", new UTF8Encoding(withBom));

        _tools.ReplaceInFile("file.txt", "привет", "пока");

        var encoding = new UTF8Encoding(withBom);
        byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes("пока")];
        Assert.Equal(expected, File.ReadAllBytes(_file));
    }
}
