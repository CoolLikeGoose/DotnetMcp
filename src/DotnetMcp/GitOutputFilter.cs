namespace DotnetMcp;

/// <summary>Removes files hidden by the deny list from git status and diff output.</summary>
public static class GitOutputFilter
{
    public static string FilterStatus(string status, Func<string, bool> isDenied)
    {
        var kept = new List<string>();
        var hidden = 0;

        foreach (var line in status.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // short format: "XY path" or "XY old -> new"
            var paths = (line.Length > 3 ? line[3..] : line)
                .Split(" -> ")
                .Select(p => p.Trim().Trim('"'));

            if (paths.Any(isDenied)) hidden++;
            else kept.Add(line);
        }

        if (hidden > 0) kept.Add($"[{hidden} file(s) hidden by the deny list]");
        return string.Join('\n', kept);
    }

    public static string FilterDiff(string diff, Func<string, bool> isDenied)
    {
        var result = new List<string>();
        var skipping = false;

        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith("diff --git "))
            {
                var (oldPath, newPath) = ParseHeader(line);
                skipping = isDenied(oldPath) || isDenied(newPath);
                if (skipping)
                {
                    result.Add($"[diff of {newPath} hidden by the deny list]");
                    continue;
                }
            }

            // "index abc..def 100644" lines say nothing useful to a reader
            if (!skipping && !line.StartsWith("index ")) result.Add(line);
        }

        return string.Join('\n', result);
    }

    // "diff --git a/old b/new"
    private static (string Old, string New) ParseHeader(string line)
    {
        var rest = line["diff --git ".Length..];
        var split = rest.LastIndexOf(" b/", StringComparison.Ordinal);
        if (split < 0) return (rest, rest);

        var oldPath = rest[..split].Trim('"');
        var newPath = rest[(split + 1)..].Trim('"');
        return (StripPrefix(oldPath, "a/"), StripPrefix(newPath, "b/"));
    }

    private static string StripPrefix(string path, string prefix) =>
        path.StartsWith(prefix) ? path[prefix.Length..] : path;
}
