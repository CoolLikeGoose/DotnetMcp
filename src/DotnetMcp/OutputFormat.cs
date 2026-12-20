using System.Text;
using System.Text.RegularExpressions;

namespace DotnetMcp;

/// <summary>
/// Compact output formats. Every tool result stays in the model's context for the rest
/// of the conversation, so repeated paths and long lines are worth removing.
/// </summary>
public static class OutputFormat
{
    public const int MaxLineLength = 200;
    public const int MaxResultChars = 30_000;

    private static readonly Regex ProjectSuffix =
        new(@"\s*\[[^\]]+\.(cs|vb|fs)proj\]\s*$", RegexOptions.Compiled);

    /// <summary>"src/A.cs", "src/B.cs", "README.md" becomes "src: A.cs, B.cs" and ".: README.md".</summary>
    public static string FileTree(IEnumerable<string> relativePaths) =>
        string.Join('\n', relativePaths
            .GroupBy(p => Path.GetDirectoryName(p) is { Length: > 0 } dir ? dir : ".")
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(Path.GetFileName))}"));

    /// <summary>Prints each file name once, followed by "line: text" entries.</summary>
    public static string Matches(IEnumerable<(string File, int Line, string Text)> matches)
    {
        var result = new StringBuilder();
        string? current = null;

        foreach (var (file, line, text) in matches)
        {
            if (file != current)
            {
                result.Append(file).Append('\n');
                current = file;
            }

            result.Append(' ').Append(line).Append(": ").Append(Truncate(text.Trim())).Append('\n');
        }

        return result.ToString().TrimEnd();
    }

    public static string Truncate(string line, int max = MaxLineLength) =>
        line.Length <= max ? line : line[..max] + "...";

    public static string RelativePaths(string text, string root) =>
        text.Replace(root + Path.DirectorySeparatorChar, "");

    /// <summary>Shortens an MSBuild error: relative file path, no trailing "[project.csproj]".</summary>
    public static string CompactError(string line, string root) =>
        Truncate(ProjectSuffix.Replace(RelativePaths(line, root), ""), 300);

    public static bool IsBinary(string path)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[4096];
        var read = stream.Read(buffer, 0, buffer.Length);
        return buffer.AsSpan(0, read).Contains((byte)0);
    }
}
