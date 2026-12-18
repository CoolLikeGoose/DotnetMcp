using ModelContextProtocol;

namespace DotnetMcp;

public sealed class PathGuard(string root, DenyList? deny = null)
{
    private readonly DenyList _deny = deny ?? DenyList.None;

    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public bool IsDenied(string fullPath) =>
        _deny.IsDenied(Path.GetRelativePath(Root, fullPath));

    public bool IsDeniedRelative(string relativePath) => _deny.IsDenied(relativePath);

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

        if (_deny.IsDenied(relative))
            throw new McpException($"Access denied by the deny list: {relativePath}");

        return full;
    }
}
