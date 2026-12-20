using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DotnetMcp.Tools;

[McpServerToolType]
public sealed class CodeTools(PathGuard guard)
{
    private const long MaxFileSize = 2_000_000;

    [McpServerTool(Name = "outline", ReadOnly = true)]
    [Description("Lists types and members of a C# file with line numbers. Cheaper than reading the file.")]
    public string Outline(string path)
    {
        var outline = CSharpOutline.Outline(ReadSource(path));
        if (outline.Length == 0) return "No declarations found";

        return outline.Length > OutputFormat.MaxResultChars
            ? outline[..OutputFormat.MaxResultChars] + "\n... truncated"
            : outline;
    }

    [McpServerTool(Name = "read_symbol", ReadOnly = true)]
    [Description("Reads the source of a C# type or member by name, e.g. 'Search' or 'FileTools.Search'. Returns all overloads.")]
    public string ReadSymbol(string path, string symbol)
    {
        var matches = CSharpOutline.Find(ReadSource(path), symbol);
        if (matches.Count == 0)
            throw new McpException($"Symbol not found: {symbol}. Use outline to list the names");

        var result = string.Join("\n\n", matches.Select(m => $"[lines {m.StartLine}-{m.EndLine}]\n{m.Text}"));
        return result.Length > OutputFormat.MaxResultChars
            ? result[..OutputFormat.MaxResultChars] + "\n... truncated, read the rest with read_file"
            : result;
    }

    private string ReadSource(string path)
    {
        var full = guard.Resolve(path);

        if (!full.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            throw new McpException("Only .cs files are supported");
        if (!File.Exists(full))
            throw new McpException($"File not found: {path}");
        if (new FileInfo(full).Length > MaxFileSize)
            throw new McpException("File is too large for outline, use read_file with a line range");

        return File.ReadAllText(full);
    }
}
