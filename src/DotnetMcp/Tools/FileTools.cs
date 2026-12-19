using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DotnetMcp.Tools;

public sealed record ReplaceEdit(string OldText, string NewText);

[McpServerToolType]
public sealed class FileTools(PathGuard guard)
{
    private const int MaxResults = 200;
    private const int MaxReadChars = 30_000;
    private static readonly string[] Ignored = ["bin", "obj", ".git", ".vs", ".idea", "node_modules"];

    [McpServerTool(Name = "list_files", ReadOnly = true)]
    [Description("Lists project files grouped by directory, skipping build output.")]
    public string ListFiles([Description("Directory relative to the root")] string path = ".")
    {
        var files = Enumerate(guard.Resolve(path))
            .Select(f => Path.GetRelativePath(guard.Root, f))
            .Take(MaxResults + 1)
            .ToList();

        if (files.Count == 0) return "Nothing found";

        var tree = OutputFormat.FileTree(files.Take(MaxResults));
        return files.Count > MaxResults ? tree + "\n... truncated, narrow the path" : tree;
    }

    [McpServerTool(Name = "search", ReadOnly = true)]
    [Description("Finds a text fragment in text files. Returns matches grouped by file.")]
    public string Search(string query, string path = ".", int maxResults = 50)
    {
        var limit = Math.Clamp(maxResults, 1, MaxResults);

        var matches = Enumerate(guard.Resolve(path))
            .Where(f => new FileInfo(f).Length < 1_000_000 && !OutputFormat.IsBinary(f))
            .SelectMany(f => File.ReadLines(f)
                .Select((text, i) => (File: Path.GetRelativePath(guard.Root, f), Line: i + 1, Text: text))
                .Where(x => x.Text.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .Take(limit + 1)
            .ToList();

        if (matches.Count == 0) return "Nothing found";

        var result = OutputFormat.Matches(matches.Take(limit));
        return matches.Count > limit ? result + "\n... more matches, narrow the query" : result;
    }

    [McpServerTool(Name = "read_file", ReadOnly = true)]
    [Description("Reads a range of lines from a text file.")]
    public string ReadFile(string path, int startLine = 1, int lineCount = 300)
    {
        var full = guard.Resolve(path);
        if (OutputFormat.IsBinary(full))
            throw new McpException("Binary file, cannot be read as text");

        var start = Math.Max(startLine, 1);
        var count = Math.Clamp(lineCount, 1, 1000);

        var total = 0;
        var chars = 0;
        var selected = new List<string>();

        foreach (var line in File.ReadLines(full))
        {
            total++;
            if (total < start || selected.Count >= count) continue;

            // character cap: a few huge lines must not flood the context
            if (selected.Count > 0 && chars + line.Length + 1 > MaxReadChars) { count = selected.Count; continue; }

            selected.Add(line.Length > MaxReadChars ? line[..MaxReadChars] : line);
            chars += line.Length + 1;
        }

        if (selected.Count == 0) return $"[file has {total} lines]";

        var text = string.Join('\n', selected);
        return start == 1 && selected.Count == total
            ? text
            : $"[lines {start}-{start + selected.Count - 1} of {total}]\n{text}";
    }

    [McpServerTool(Name = "create_file")]
    [Description("Creates a new file. Fails if it already exists.")]
    public string CreateFile(string path, string content)
    {
        var full = guard.Resolve(path);
        if (File.Exists(full))
            throw new McpException("File already exists, use replace_in_file");

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return $"Created {path}";
    }

    [McpServerTool(Name = "replace_in_file")]
    [Description("Applies edits in order. Each oldText must occur exactly once. All or none are applied.")]
    public string ReplaceInFile(string path, ReplaceEdit[] edits)
    {
        if (edits.Length == 0)
            throw new McpException("edits must not be empty");

        var full = guard.Resolve(path);

        // keep the file's encoding (BOM) and line endings
        using var reader = new StreamReader(full, new UTF8Encoding(false), true);
        var text = reader.ReadToEnd();
        var encoding = reader.CurrentEncoding;
        reader.Close();

        var crlf = text.Contains("\r\n");

        for (var i = 0; i < edits.Length; i++)
        {
            var (oldText, newText) = edits[i];
            if (crlf)
            {
                oldText = oldText.ReplaceLineEndings("\r\n");
                newText = newText.ReplaceLineEndings("\r\n");
            }

            var label = edits.Length == 1 ? "" : $"edit {i + 1}: ";
            if (oldText.Length == 0)
                throw new McpException(label + "oldText must not be empty");

            var first = text.IndexOf(oldText, StringComparison.Ordinal);
            if (first < 0)
                throw new McpException(label + "oldText was not found");

            var second = text.IndexOf(oldText, first + 1, StringComparison.Ordinal);
            if (second >= 0)
                throw new McpException(
                    $"{label}oldText occurs more than once (e.g. lines {LineOf(text, first)} and {LineOf(text, second)}), add more context");

            text = text.Remove(first, oldText.Length).Insert(first, newText);
        }

        File.WriteAllText(full, text, encoding);
        return edits.Length == 1 ? $"Updated {path}" : $"Updated {path} ({edits.Length} edits)";
    }

    [McpServerTool(Name = "delete_file", Destructive = true)]
    [Description("Deletes a single file. Directories cannot be deleted.")]
    public string DeleteFile(string path)
    {
        var full = guard.Resolve(path);
        if (!File.Exists(full))
            throw new McpException($"File not found: {path}");

        File.Delete(full);
        return $"Deleted {path}";
    }

    private static int LineOf(string text, int index)
    {
        var line = 1;
        for (var i = 0; i < index; i++)
            if (text[i] == '\n') line++;
        return line;
    }

    private IEnumerable<string> Enumerate(string directory)
    {
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };

        foreach (var file in Directory.EnumerateFiles(directory, "*", options))
            if (!guard.IsDenied(file))
                yield return file;

        foreach (var child in Directory.EnumerateDirectories(directory, "*", options))
        {
            if (Ignored.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
                continue;

            foreach (var file in Enumerate(child))
                yield return file;
        }
    }
}
