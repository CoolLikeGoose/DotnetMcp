namespace DotnetMcp;

public sealed record Options(string Root, DenyList DenyList, bool SecretScan = true)
{
    /// <summary>Parses "root [--deny glob]... [--no-default-deny] [--no-secret-scan]". Returns null on invalid input.</summary>
    public static Options? Parse(string[] args)
    {
        string? root = null;
        var deny = new List<string>();
        var useDefaults = true;
        var secretScan = true;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--deny":
                    if (++i >= args.Length) return null;
                    deny.Add(args[i]);
                    break;
                case "--no-default-deny":
                    useDefaults = false;
                    break;
                case "--no-secret-scan":
                    secretScan = false;
                    break;
                case var arg when arg.StartsWith("--") || root is not null:
                    return null;
                case var arg:
                    root = arg;
                    break;
            }
        }

        if (root is null) return null;

        List<string> patterns = useDefaults ? [.. DenyList.Defaults, .. deny] : deny;
        return new Options(root, new DenyList(patterns), secretScan);
    }
}
