using ModelContextProtocol;

namespace DotnetMcp;

public sealed class PathGuard(string root)
{
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public string Resolve(string relativePath)
    {
        var full = Path.GetFullPath(relativePath, Root);
        var relative = Path.GetRelativePath(Root, full);

        if (Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar)[0] == "..")
            throw new McpException($"Path is outside the project root: {relativePath}");

        var current = Root;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            // .git is off limits: writing hooks or config there can execute code
            if (part.TrimEnd('.', ' ').Equals(".git", StringComparison.OrdinalIgnoreCase))
                throw new McpException("Access to .git is not allowed");

            current = Path.Combine(current, part);
            if (part != "." && new FileInfo(current).LinkTarget is not null)
                throw new McpException($"Symbolic links are not allowed: {relativePath}");
        }

        return full;
    }
}
