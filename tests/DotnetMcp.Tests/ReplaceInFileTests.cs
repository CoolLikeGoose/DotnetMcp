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

    private string Replace(string oldText, string newText) =>
        _tools.ReplaceInFile("file.txt", [new ReplaceEdit(oldText, newText)]);

    [Fact]
    public void ReplacesSingleOccurrence()
    {
        File.WriteAllText(_file, "one two three");

        Replace("two", "2");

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

        Assert.Throws<McpException>(() => Replace(oldText, "b"));
        Assert.Equal("aaa", File.ReadAllText(_file));
    }

    [Fact]
    public void AmbiguousOldText_ReportsLineNumbers()
    {
        File.WriteAllText(_file, "x\nfoo\ny\nfoo\n");

        var exception = Assert.Throws<McpException>(() => Replace("foo", "bar"));

        Assert.Contains("lines 2 and 4", exception.Message);
    }

    [Fact]
    public void AppliesSeveralEditsInOrder()
    {
        File.WriteAllText(_file, "one two three");

        var result = _tools.ReplaceInFile("file.txt",
            [new ReplaceEdit("one", "1"), new ReplaceEdit("1 two", "1 2"), new ReplaceEdit("three", "3")]);

        Assert.Equal("1 2 3", File.ReadAllText(_file));
        Assert.Contains("3 edits", result);
    }

    [Fact]
    public void FailingEdit_AppliesNothingAndNamesTheEdit()
    {
        File.WriteAllText(_file, "one two three");

        var exception = Assert.Throws<McpException>(() => _tools.ReplaceInFile("file.txt",
            [new ReplaceEdit("one", "1"), new ReplaceEdit("missing", "x")]));

        Assert.Contains("edit 2", exception.Message);
        Assert.Equal("one two three", File.ReadAllText(_file));
    }

    [Fact]
    public void EmptyEditList_Throws()
    {
        File.WriteAllText(_file, "text");

        Assert.Throws<McpException>(() => _tools.ReplaceInFile("file.txt", []));
    }

    [Fact]
    public void KeepsCrlfLineEndings()
    {
        File.WriteAllText(_file, "one\r\ntwo\r\nthree\r\n");

        Replace("one\ntwo", "1\n2");

        Assert.Equal("1\r\n2\r\nthree\r\n", File.ReadAllText(_file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KeepsBomAsItWas(bool withBom)
    {
        File.WriteAllText(_file, "привет", new UTF8Encoding(withBom));

        Replace("привет", "пока");

        var encoding = new UTF8Encoding(withBom);
        byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes("пока")];
        Assert.Equal(expected, File.ReadAllBytes(_file));
    }
}
