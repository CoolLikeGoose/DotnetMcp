using System.Text.RegularExpressions;

namespace DotnetMcp;

/// <summary>
/// Glob patterns for files the server must not expose. A pattern without '/'
/// is matched against every path segment, a pattern with '/' against the whole
/// relative path. Supports '*', '?' and '**'. Matching ignores case.
/// </summary>
public sealed class DenyList
{
    public static readonly string[] Defaults =
    [
        ".env", ".env.*",
        "*.pfx", "*.p12", "*.pem", "*.key",
        "id_rsa*", "id_ed25519*",
        "secrets.json"
    ];

    // templates are meant to be committed and contain no real secrets
    private static readonly string[] SafeSuffixes = [".example", ".sample", ".template"];

    public static DenyList None { get; } = new([]);

    private readonly List<(Regex Regex, bool WholePath)> _patterns;

    public DenyList(IEnumerable<string> patterns) =>
        _patterns = patterns
            .Select(p => p.Replace('\\', '/').Trim())
            .Where(p => p.Length > 0)
            .Select(p => (ToRegex(p), p.Contains('/')))
            .ToList();

    public bool IsDenied(string relativePath)
    {
        var path = relativePath.Replace('\\', '/').Trim('/');
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;

        foreach (var (regex, wholePath) in _patterns)
        {
            if (wholePath)
            {
                if (regex.IsMatch(path)) return true;
                continue;
            }

            for (var i = 0; i < segments.Length; i++)
            {
                var isFile = i == segments.Length - 1;
                if (isFile && SafeSuffixes.Any(s => segments[i].EndsWith(s, StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (regex.IsMatch(segments[i])) return true;
            }
        }

        return false;
    }

    private static Regex ToRegex(string glob)
    {
        var pattern = new System.Text.StringBuilder("^");
        for (var i = 0; i < glob.Length; i++)
        {
            switch (glob[i])
            {
                case '*' when i + 2 < glob.Length && glob[i + 1] == '*' && glob[i + 2] == '/':
                    pattern.Append("(.*/)?"); // "**/" also matches no directory at all
                    i += 2;
                    break;
                case '*' when i + 1 < glob.Length && glob[i + 1] == '*':
                    pattern.Append(".*");
                    i++;
                    break;
                case '*':
                    pattern.Append("[^/]*");
                    break;
                case '?':
                    pattern.Append("[^/]");
                    break;
                default:
                    pattern.Append(Regex.Escape(glob[i].ToString()));
                    break;
            }
        }

        return new Regex(pattern.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
