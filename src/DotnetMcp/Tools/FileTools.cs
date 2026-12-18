using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DotnetMcp.Tools;

[McpServerToolType]
public sealed class FileTools(PathGuard guard)
{
    private const int MaxResults = 200;
    private static readonly string[] Ignored = ["bin", "obj", ".git", ".vs", ".idea", "node_modules"];

    [McpServerTool(Name = "list_files", ReadOnly = true)]
    [Description("Lists project files recursively, skipping build output.")]
    public string ListFiles([Description("Directory relative to the root")] string path = ".")
    {
        var files = Enumerate(guard.Resolve(path))
            .Select(f => Path.GetRelativePath(guard.Root, f))
            .Take(MaxResults + 1)
            .ToList();

        return Format(files);
    }

    [McpServerTool(Name = "search", ReadOnly = true)]
    [Description("Finds a text fragment in project files. Returns file:line: text.")]
    public string Search(string query, string path = ".")
    {
        var matches = Enumerate(guard.Resolve(path))
            .Where(f => new FileInfo(f).Length < 1_000_000)
            .SelectMany(f => File.ReadLines(f)
                .Select((text, i) => (text, line: i + 1))
                .Where(x => x.text.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(x => $"{Path.GetRelativePath(guard.Root, f)}:{x.line}: {x.text.Trim()}"))
            .Take(MaxResults + 1)
            .ToList();

        return Format(matches);
    }

    [McpServerTool(Name = "read_file", ReadOnly = true)]
    [Description("Reads a range of lines from a file.")]
    public string ReadFile(string path, int startLine = 1, int lineCount = 300)
    {
        var lines = File.ReadLines(guard.Resolve(path))
            .Skip(Math.Max(startLine - 1, 0))
            .Take(Math.Clamp(lineCount, 1, 1000));

        return string.Join('\n', lines);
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
    [Description("Replaces a text fragment that occurs exactly once in the file.")]
    public string ReplaceInFile(string path, string oldText, string newText)
    {
        if (oldText.Length == 0)
            throw new McpException("oldText must not be empty");

        var full = guard.Resolve(path);

        // keep the file's encoding (BOM) and line endings
        using var reader = new StreamReader(full, new UTF8Encoding(false), true);
        var text = reader.ReadToEnd();
        var encoding = reader.CurrentEncoding;
        reader.Close();

        if (text.Contains("\r\n"))
        {
            oldText = oldText.ReplaceLineEndings("\r\n");
            newText = newText.ReplaceLineEndings("\r\n");
        }

        var first = text.IndexOf(oldText, StringComparison.Ordinal);
        if (first < 0)
            throw new McpException("oldText was not found");
        if (text.IndexOf(oldText, first + 1, StringComparison.Ordinal) >= 0)
            throw new McpException("oldText occurs more than once, add more context");

        File.WriteAllText(full, text.Remove(first, oldText.Length).Insert(first, newText), encoding);
        return $"Updated {path}";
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

    private static string Format(List<string> items) =>
        items.Count == 0 ? "Nothing found"
        : items.Count > MaxResults ? string.Join('\n', items.Take(MaxResults)) + "\n... truncated, narrow the path or query"
        : string.Join('\n', items);
}
