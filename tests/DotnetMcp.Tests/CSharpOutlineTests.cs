using DotnetMcp.Tools;
using ModelContextProtocol;

namespace DotnetMcp.Tests;

public sealed class CSharpOutlineTests
{
    private const string Sample = """
namespace Demo;

public sealed class Greeter(string name) : IGreeter
{
    private const int Max = 3;
    public string Name { get; set; } = "x";
    public Greeter() : this("default") { }

    [Obsolete]
    public string Greet(string who, int times = 1)
    {
        return name + who;
    }

    public string Greet() => name;

    public enum Mode { A, B }
}
""";

    [Fact]
    public void Outline_ListsMembersWithLineRanges()
    {
        var expected = string.Join('\n',
            "namespace Demo",
            "  public sealed class Greeter(string name) : IGreeter L3-18",
            "    private const int Max L5",
            "    public string Name { get; set; } L6",
            "    public Greeter() L7",
            "    public string Greet(string who, int times = 1) L9-13",
            "    public string Greet() L15",
            "    public enum Mode { A, B } L17");

        Assert.Equal(expected, CSharpOutline.Outline(Sample));
    }

    [Fact]
    public void Outline_HandlesTopLevelStatementsRecordsGenericsAndBlockNamespaces()
    {
        Assert.Equal("top-level statements L2-3",
            CSharpOutline.Outline("using System;\nConsole.WriteLine(1);\nConsole.WriteLine(2);\n"));

        Assert.Equal("public record Point(int X, int Y) L1",
            CSharpOutline.Outline("public record Point(int X, int Y);"));

        Assert.Equal("class Box<T> L1\n  public T Value L1",
            CSharpOutline.Outline("class Box<T> where T : class { public T Value; }"));

        Assert.Equal("namespace A.B\n  class C L1\n    void M() L1",
            CSharpOutline.Outline("namespace A.B { class C { void M() {} } }"));
    }

    [Fact]
    public void Find_ReturnsAllOverloadsWithAttributesAndDedentedText()
    {
        var matches = CSharpOutline.Find(Sample, "Greet");

        Assert.Equal(2, matches.Count);
        Assert.Equal((9, 13), (matches[0].StartLine, matches[0].EndLine));
        Assert.Equal(
            "[Obsolete]\npublic string Greet(string who, int times = 1)\n{\n    return name + who;\n}",
            matches[0].Text);
        Assert.Equal("public string Greet() => name;", matches[1].Text);
    }

    [Theory]
    [InlineData("Greeter.Greet", 2)]
    [InlineData("Other.Greet", 0)]
    [InlineData("Max", 1)]
    [InlineData("Name", 1)]
    [InlineData("Mode", 1)]
    [InlineData("Greeter", 2)] // the class and its constructor
    [InlineData("Missing", 0)]
    [InlineData("", 0)]
    public void Find_MatchesByNameAndOptionalOwner(string name, int count) =>
        Assert.Equal(count, CSharpOutline.Find(Sample, name).Count);

    [Fact]
    public void Find_Field_ReturnsDeclaration() =>
        Assert.Equal("private const int Max = 3;", CSharpOutline.Find(Sample, "Max").Single().Text);
}

public sealed class CodeToolsTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly CodeTools _tools;

    public CodeToolsTests()
    {
        _tools = new CodeTools(new PathGuard(_temp.Root, new DenyList(DenyList.Defaults)));
        File.WriteAllText(Path.Combine(_temp.Root, "A.cs"), "class A { void M() { } }");
        File.WriteAllText(Path.Combine(_temp.Root, "notes.txt"), "text");
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Outline_ReturnsMembers() =>
        Assert.Equal("class A L1\n  void M() L1", _tools.Outline("A.cs"));

    [Fact]
    public void ReadSymbol_ReturnsSourceWithLineHeader() =>
        Assert.Equal("[lines 1-1]\nvoid M() { }", _tools.ReadSymbol("A.cs", "A.M"));

    [Fact]
    public void ReadSymbol_UnknownSymbol_Throws() =>
        Assert.Throws<McpException>(() => _tools.ReadSymbol("A.cs", "Nope"));

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("missing.cs")]
    [InlineData("../A.cs")]
    [InlineData(".env.cs")]
    public void InvalidPath_Throws(string path) =>
        Assert.Throws<McpException>(() => _tools.Outline(path));
}
