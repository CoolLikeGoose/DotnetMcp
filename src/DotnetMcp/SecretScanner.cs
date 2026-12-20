using System.Text.RegularExpressions;

namespace DotnetMcp;

public sealed record SecretFinding(string File, int Line, string Kind);

/// <summary>
/// Looks for credentials in the added lines of a staged diff. Findings never contain the secret itself.
/// A line containing "secret-scan:ignore" is skipped.
/// </summary>
public sealed class SecretScanner(bool enabled = true)
{
    public const string IgnoreMarker = "secret-scan:ignore";

    private static readonly string[] PlaceholderWords =
        ["example", "changeme", "placeholder", "your", "dummy", "sample", "xxxx", "test"];

    private static readonly (string Kind, Regex Regex, Func<Match, bool>? Accept)[] Rules =
    [
        ("AWS access key", Make(@"\b(AKIA|ASIA)[0-9A-Z]{16}\b"), null),
        ("GitHub token", Make(@"\bgh[pousr]_[A-Za-z0-9]{36,}\b|\bgithub_pat_[A-Za-z0-9_]{22,}"), null),
        ("private key", Make(@"-----BEGIN (RSA |EC |DSA |OPENSSH |PGP )?PRIVATE KEY( BLOCK)?-----"), null),
        ("Slack token", Make(@"\bxox[baprs]-[A-Za-z0-9-]{10,}"), null),
        ("Stripe key", Make(@"\b[sr]k_live_[0-9a-zA-Z]{20,}"), null),
        ("Google API key", Make(@"\bAIza[0-9A-Za-z_\-]{35}\b"), null),
        ("AI provider API key", Make(@"\bsk-ant-[A-Za-z0-9_\-]{20,}|\bsk-(proj-)?[A-Za-z0-9_\-]{40,}"), null),
        ("JWT", Make(@"\beyJ[A-Za-z0-9_\-]{10,}\.eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}"), null),
        ("password in connection string", Make(@"\b(Password|Pwd)=[^;""'\s{$]{4,}", RegexOptions.IgnoreCase), null),
        ("hard-coded secret", Make(
            @"(api[_-]?key|secret|token|passwd|password)[""']?\s*[:=]\s*[""'](?<value>[A-Za-z0-9/+_\-]{16,})[""']",
            RegexOptions.IgnoreCase), IsLikelySecret)
    ];

    public bool Enabled => enabled;

    public IReadOnlyList<SecretFinding> Scan(string stagedDiff)
    {
        var findings = new List<SecretFinding>();
        string? file = null;
        var line = 0;

        foreach (var row in stagedDiff.Split('\n'))
        {
            var text = row.TrimEnd('\r');

            if (text.StartsWith("+++ "))
            {
                file = text.StartsWith("+++ b/") ? text[6..] : null; // "+++ /dev/null" is a deletion
                continue;
            }

            if (text.StartsWith("@@"))
            {
                line = HunkStart(text) - 1;
                continue;
            }

            if (!text.StartsWith('+') || file is null) continue;

            line++;
            var content = text[1..];
            if (content.Contains(IgnoreMarker, StringComparison.OrdinalIgnoreCase)) continue;

            var kind = Rules.FirstOrDefault(r => r.Regex.Matches(content).Any(m => r.Accept?.Invoke(m) ?? true)).Kind;
            if (kind is not null) findings.Add(new SecretFinding(file, line, kind));
        }

        return findings;
    }

    // "@@ -10,0 +12,3 @@" gives 12
    private static int HunkStart(string header)
    {
        var plus = header.IndexOf('+');
        if (plus < 0) return 1;

        var digits = new string(header[(plus + 1)..].TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var start) ? start : 1;
    }

    // a quoted value counts only if it mixes letters and digits and is not an obvious placeholder
    private static bool IsLikelySecret(Match match)
    {
        var value = match.Groups["value"].Value;
        return value.Any(char.IsLetter)
            && value.Any(char.IsDigit)
            && !PlaceholderWords.Any(w => value.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    private static Regex Make(string pattern, RegexOptions options = RegexOptions.None) =>
        new(pattern, options | RegexOptions.Compiled | RegexOptions.CultureInvariant);
}
