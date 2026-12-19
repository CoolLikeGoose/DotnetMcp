using DotnetMcp.Tools;
using ModelContextProtocol;

namespace DotnetMcp.Tests;

public sealed class OutputFormatTests
{
    [Fact]
    public void FileTree_GroupsFilesByDirectory()
    {
        var sep = Path.DirectorySeparatorChar;

        var result = OutputFormat.FileTree(["README.md", $"src{sep}A.cs", $"src{sep}B.cs", "Makefile"]);

        Assert.Equal($".: README.md, Makefile\nsrc: A.cs, B.cs", result);
    }

    [Fact]
    public void Matches_PrintsEachFileOnceAndTruncatesLongLines()
    {
        var longLine = new string('x', 500);

        var result = OutputFormat.Matches([("a.cs", 3, "  first  "), ("a.cs", 9, longLine), ("b.cs", 1, "other")]);

        var lines = result.Split('\n');
        Assert.Equal("a.cs", lines[0]);
        Assert.Equal(" 3: first", lines[1]);
        Assert.True(lines[2].Length < 220);
        Assert.EndsWith("...", lines[2]);
        Assert.Equal("b.cs", lines[3]);
    }

    [Fact]
    public void CompactError_RemovesRootAndProjectSuffix()
    {
        var sep = Path.DirectorySeparatorChar;
        var root = $"{sep}work{sep}proj";
        var line = $"{root}{sep}src{sep}A.cs(12,5): error CS1002: ; expected [{root}{sep}src{sep}App.csproj]";

        var result = OutputFormat.CompactError(line, root);

        Assert.Equal($"src{sep}A.cs(12,5): error CS1002: ; expected", result);
    }

    [Fact]
    public void IsBinary_DetectsNullBytes()
    {
        using var temp = new TempDirectory();
        var text = Path.Combine(temp.Root, "a.txt");
        var binary = Path.Combine(temp.Root, "a.bin");
        File.WriteAllText(text, "hello");
        File.WriteAllBytes(binary, [1, 2, 0, 3]);

        Assert.False(OutputFormat.IsBinary(text));
        Assert.True(OutputFormat.IsBinary(binary));
    }
}

public sealed class FileToolsOutputTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FileTools _tools;

    public FileToolsOutputTests() => _tools = new FileTools(new PathGuard(_temp.Root));

    public void Dispose() => _temp.Dispose();

    private void Write(string name, string content) => File.WriteAllText(Path.Combine(_temp.Root, name), content);

    [Fact]
    public void ReadFile_WholeFile_HasNoHeader()
    {
        Write("a.txt", "one\ntwo\nthree");

        Assert.Equal("one\ntwo\nthree", _tools.ReadFile("a.txt"));
    }

    [Fact]
    public void ReadFile_Range_HasHeaderWithTotal()
    {
        Write("a.txt", "1\n2\n3\n4\n5");

        Assert.Equal("[lines 2-3 of 5]\n2\n3", _tools.ReadFile("a.txt", startLine: 2, lineCount: 2));
    }

    [Fact]
    public void ReadFile_BeyondEnd_ReportsLineCount()
    {
        Write("a.txt", "1\n2");

        Assert.Equal("[file has 2 lines]", _tools.ReadFile("a.txt", startLine: 10));
    }

    [Fact]
    public void ReadFile_BinaryFile_Throws()
    {
        File.WriteAllBytes(Path.Combine(_temp.Root, "a.bin"), [0, 1, 2]);

        Assert.Throws<McpException>(() => _tools.ReadFile("a.bin"));
    }

    [Fact]
    public void ReadFile_HugeFile_IsCutByCharacterLimit()
    {
        Write("big.txt", string.Join('\n', Enumerable.Range(0, 2000).Select(_ => new string('x', 100))));

        var result = _tools.ReadFile("big.txt", lineCount: 1000);

        Assert.True(result.Length < 31_000);
        Assert.StartsWith("[lines 1-", result);
        Assert.Contains("of 2000]", result);
    }

    [Fact]
    public void Search_LimitsResultsAndSkipsBinaryFiles()
    {
        Write("a.txt", string.Join('\n', Enumerable.Repeat("needle", 10)));
        File.WriteAllBytes(Path.Combine(_temp.Root, "b.bin"), [110, 101, 101, 100, 108, 101, 0]);

        var result = _tools.Search("needle", maxResults: 3);

        Assert.DoesNotContain("b.bin", result);
        Assert.Equal(3, result.Split('\n').Count(l => l.StartsWith(' ')));
        Assert.EndsWith("narrow the query", result);
    }
}
