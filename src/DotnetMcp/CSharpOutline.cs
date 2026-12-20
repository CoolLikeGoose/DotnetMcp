using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace DotnetMcp;

/// <summary>
/// Syntax-only view of a C# file: a compact outline and extraction of single members.
/// Reading one method instead of a whole file is the cheapest way to save tokens.
/// </summary>
public static class CSharpOutline
{
    public sealed record Symbol(int StartLine, int EndLine, string Text);

    private const int MaxEnumMembers = 12;

    public static string Outline(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetCompilationUnitRoot();
        var result = new StringBuilder();

        var globals = root.Members.OfType<GlobalStatementSyntax>().ToList();
        if (globals.Count > 0)
        {
            var span = tree.GetLineSpan(TextSpan.FromBounds(globals[0].SpanStart, globals[^1].Span.End));
            result.Append($"top-level statements{Range(span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1)}\n");
        }

        Walk(root.Members, 0, tree, result);
        return result.ToString().TrimEnd();
    }

    public static IReadOnlyList<Symbol> Find(string source, string name)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return [];

        var target = parts[^1];
        var owner = parts.Length > 1 ? parts[^2] : null;

        return Members(tree.GetCompilationUnitRoot().Members, null)
            .Where(x => (owner is null || x.Owner == owner) && Names(x.Member).Contains(target))
            .Select(x => ToSymbol(tree, x.Member))
            .ToList();
    }

    private static void Walk(IEnumerable<MemberDeclarationSyntax> members, int depth, SyntaxTree tree, StringBuilder result)
    {
        foreach (var member in members)
        {
            if (member is GlobalStatementSyntax) continue;

            if (member is BaseNamespaceDeclarationSyntax ns)
            {
                result.Append(' ', depth * 2).Append("namespace ").Append(ns.Name).Append('\n');
                Walk(ns.Members, depth + 1, tree, result);
                continue;
            }

            var span = tree.GetLineSpan(member.Span);
            result.Append(' ', depth * 2)
                .Append(Signature(member))
                .Append(Range(span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1))
                .Append('\n');

            if (member is TypeDeclarationSyntax type)
                Walk(type.Members, depth + 1, tree, result);
        }
    }

    private static IEnumerable<(MemberDeclarationSyntax Member, string? Owner)> Members(
        IEnumerable<MemberDeclarationSyntax> members, string? owner)
    {
        foreach (var member in members)
        {
            switch (member)
            {
                case BaseNamespaceDeclarationSyntax ns:
                    foreach (var inner in Members(ns.Members, owner)) yield return inner;
                    break;
                case TypeDeclarationSyntax type:
                    yield return (type, owner);
                    foreach (var inner in Members(type.Members, type.Identifier.Text)) yield return inner;
                    break;
                case GlobalStatementSyntax:
                    break;
                default:
                    yield return (member, owner);
                    break;
            }
        }
    }

    private static IEnumerable<string> Names(MemberDeclarationSyntax member) => member switch
    {
        BaseTypeDeclarationSyntax t => [t.Identifier.Text],
        MethodDeclarationSyntax m => [m.Identifier.Text],
        ConstructorDeclarationSyntax c => [c.Identifier.Text],
        PropertyDeclarationSyntax p => [p.Identifier.Text],
        FieldDeclarationSyntax f => f.Declaration.Variables.Select(v => v.Identifier.Text),
        EventFieldDeclarationSyntax e => e.Declaration.Variables.Select(v => v.Identifier.Text),
        EventDeclarationSyntax e => [e.Identifier.Text],
        DelegateDeclarationSyntax d => [d.Identifier.Text],
        _ => []
    };

    private static Symbol ToSymbol(SyntaxTree tree, MemberDeclarationSyntax member)
    {
        var span = tree.GetLineSpan(member.Span);
        var indent = span.StartLinePosition.Character;

        // the first line has no indentation (trivia is not part of the span), the others do
        var lines = member.ToString().Split('\n').Select((line, i) => i == 0 ? line.TrimEnd('\r') : Dedent(line, indent));
        return new Symbol(span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1,
            string.Join('\n', lines).TrimEnd());
    }

    private static string Dedent(string line, int count)
    {
        var remove = 0;
        while (remove < count && remove < line.Length && (line[remove] == ' ' || line[remove] == '\t')) remove++;
        return line[remove..].TrimEnd('\r');
    }

    private static string Range(int start, int end) => end > start ? $" L{start}-{end}" : $" L{start}";

    private static string Signature(MemberDeclarationSyntax member) => Collapse(member switch
    {
        RecordDeclarationSyntax r =>
            $"{r.Modifiers} {r.Keyword.Text} {r.ClassOrStructKeyword.Text} {r.Identifier}{r.TypeParameterList}{Params(r.ParameterList)}{Base(r.BaseList)}",
        TypeDeclarationSyntax t =>
            $"{t.Modifiers} {t.Keyword.Text} {t.Identifier}{t.TypeParameterList}{Params(t.ParameterList)}{Base(t.BaseList)}",
        EnumDeclarationSyntax e =>
            $"{e.Modifiers} enum {e.Identifier} {{ {EnumMembers(e)} }}",
        MethodDeclarationSyntax m =>
            $"{m.Modifiers} {m.ReturnType} {m.Identifier}{m.TypeParameterList}{Params(m.ParameterList)}",
        ConstructorDeclarationSyntax c =>
            $"{c.Modifiers} {c.Identifier}{Params(c.ParameterList)}",
        PropertyDeclarationSyntax p =>
            $"{p.Modifiers} {p.Type} {p.Identifier} {Accessors(p)}",
        FieldDeclarationSyntax f =>
            $"{f.Modifiers} {f.Declaration.Type} {string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier.Text))}",
        _ => Header(member)
    });

    private static string Base(BaseListSyntax? list) => list is null ? "" : " " + list;

    private static string Params(ParameterListSyntax? list) =>
        list is null ? "" : "(" + string.Join(", ", list.Parameters.Select(p =>
            $"{p.Modifiers} {p.Type} {p.Identifier}{(p.Default is null ? "" : " " + p.Default)}".Trim())) + ")";

    private static string Accessors(PropertyDeclarationSyntax property) =>
        property.AccessorList is { } list
            ? "{ " + string.Join(" ", list.Accessors.Select(a => (a.Modifiers + " " + a.Keyword.Text + ";").Trim())) + " }"
            : "{ get; }";

    private static string EnumMembers(EnumDeclarationSyntax e)
    {
        var names = e.Members.Select(m => m.Identifier.Text).ToList();
        return string.Join(", ", names.Take(MaxEnumMembers)) + (names.Count > MaxEnumMembers ? ", ..." : "");
    }

    // indexers, operators, events and other rare members: the declaration up to its body
    private static string Header(MemberDeclarationSyntax member)
    {
        var text = member.WithAttributeLists(default).ToString();
        var end = new[] { text.IndexOf('{'), text.IndexOf("=>", StringComparison.Ordinal), text.IndexOf('\n') }
            .Where(i => i >= 0)
            .DefaultIfEmpty(text.Length)
            .Min();
        return text[..end];
    }

    private static string Collapse(string text) =>
        OutputFormat.Truncate(Regex.Replace(text, @"\s+", " ").Trim().TrimEnd(';'), 250);
}
