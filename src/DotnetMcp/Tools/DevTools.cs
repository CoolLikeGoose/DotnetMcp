using System.ComponentModel;
using System.Xml.Linq;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DotnetMcp.Tools;

[McpServerToolType]
public sealed class DevTools(PathGuard guard, SecretScanner scanner)
{
    private const int MaxDiffChars = 12_000;

    [McpServerTool(Name = "dotnet_build")]
    [Description("Builds the project and returns errors only.")]
    public async Task<string> Build(
        [Description("Path to .sln, .slnx, .csproj or folder")] string path = ".",
        CancellationToken token = default)
    {
        var (code, stdout, stderr) = await ProcessRunner.RunAsync(
            "dotnet", guard.Root, token, "build", guard.Resolve(path), "--nologo", "-v:q");

        if (code == 0) return "Build succeeded";

        return "Build failed\n" + Errors(stdout + "\n" + stderr);
    }

    [McpServerTool(Name = "dotnet_test")]
    [Description("Runs tests. Returns counts and, for failed tests, name, message and line.")]
    public async Task<string> Test(
        [Description("Path to .sln, .slnx, .csproj or folder")] string path = ".",
        [Description("Test or class name, or a dotnet test --filter expression")] string? filter = null,
        CancellationToken token = default)
    {
        var results = Directory.CreateTempSubdirectory("dotnetmcp-trx-");
        try
        {
            List<string> args =
            [
                "test", guard.Resolve(path), "--nologo", "-v:q",
                "--logger", "trx", "--results-directory", results.FullName
            ];
            if (!string.IsNullOrWhiteSpace(filter)) args.AddRange(["--filter", filter]);

            var (code, stdout, stderr) = await ProcessRunner.RunAsync("dotnet", guard.Root, token, [.. args]);

            var reports = results.GetFiles("*.trx")
                .Select(f => TrxReport.Parse(XDocument.Load(f.FullName)))
                .ToList();

            var total = reports.Sum(r => r.Total);
            var summary = $"total: {total}, passed: {reports.Sum(r => r.Passed)}, failed: {reports.Sum(r => r.Failed)}";
            var failures = reports.SelectMany(r => r.Failures).Take(10).ToList();

            if (failures.Count > 0)
                return $"Tests failed ({summary})\n\n"
                    + OutputFormat.RelativePaths(string.Join("\n\n", failures), guard.Root);
            if (code != 0)
                return "Test run failed\n" + Errors(stdout + "\n" + stderr);

            return total == 0 ? "No tests were run" : $"Tests succeeded ({summary})";
        }
        finally
        {
            results.Delete(recursive: true);
        }
    }

    [McpServerTool(Name = "git_commit")]
    [Description("Commits only the listed files with the given message. Does not push.")]
    public async Task<string> GitCommit(
        [Description("Files relative to the root")] string[] files,
        string message,
        CancellationToken token = default)
    {
        if (files.Length == 0 || string.IsNullOrWhiteSpace(message))
            throw new McpException("files and message are required");

        var paths = files.Select(f =>
        {
            var full = guard.Resolve(f);
            if (Directory.Exists(full))
                throw new McpException($"List files, not directories: {f}");
            return Path.GetRelativePath(guard.Root, full);
        }).ToArray();

        // deleted files cannot be added, commit picks them up by path
        var existing = paths.Where(p => File.Exists(Path.Combine(guard.Root, p))).ToArray();
        if (existing.Length > 0)
        {
            var add = await ProcessRunner.RunAsync(
                "git", guard.Root, token, ["--literal-pathspecs", "add", "--", .. existing]);
            if (add.ExitCode != 0) return "git add failed\n" + add.Error;

            var blocked = await CheckForSecretsAsync(existing, token);
            if (blocked is not null) return blocked;
        }

        var commit = await ProcessRunner.RunAsync(
            "git", guard.Root, token, ["--literal-pathspecs", "commit", "-m", message, "--", .. paths]);

        return commit.ExitCode == 0
            ? commit.Output
            : "git commit failed\n" + commit.Output + commit.Error;
    }

    [McpServerTool(Name = "git_diff", ReadOnly = true)]
    [Description("Shows git status. With path, shows the diff of that file or directory ('.' for everything).")]
    public async Task<string> GitDiff(string? path = null, CancellationToken token = default)
    {
        var status = await ProcessRunner.RunAsync("git", guard.Root, token, "status", "--short");

        // git writes warnings to stderr, show it only when a command failed
        if (status.ExitCode != 0) return "git status failed\n" + status.Error;

        // status alone is cheap, a full diff is not: the diff is shown only on request
        if (string.IsNullOrWhiteSpace(path))
        {
            var files = GitOutputFilter.FilterStatus(status.Output, guard.IsDeniedRelative);
            return files.Length == 0 ? "No changes" : files;
        }

        var relative = Path.GetRelativePath(guard.Root, guard.Resolve(path));
        var diff = await ProcessRunner.RunAsync(
            "git", guard.Root, token,
            "--literal-pathspecs", "diff", "HEAD", "-U2", "--no-color", "--no-ext-diff", "--no-textconv", "--", relative);

        if (diff.ExitCode != 0) return "git diff failed\n" + diff.Error;

        var result = GitOutputFilter.FilterDiff(diff.Output, guard.IsDeniedRelative).Trim();
        if (result.Length == 0) return $"No changes in {path} (untracked files are not part of the diff, use read_file)";

        return result.Length > MaxDiffChars ? result[..MaxDiffChars] + "\n... truncated, request a narrower path" : result;
    }

    private async Task<string?> CheckForSecretsAsync(string[] paths, CancellationToken token)
    {
        if (!scanner.Enabled) return null;

        // the staged diff is exactly what will be committed, only added lines are scanned
        var staged = await ProcessRunner.RunAsync(
            "git", guard.Root, token,
            ["--literal-pathspecs", "diff", "--cached", "-U0", "--no-color", "--no-ext-diff", "--no-textconv", "--", .. paths]);

        var findings = scanner.Scan(staged.Output);
        if (findings.Count == 0) return null;

        // unstage, so that nothing is left half-prepared
        await ProcessRunner.RunAsync("git", guard.Root, token, ["--literal-pathspecs", "reset", "-q", "--", .. paths]);

        var lines = findings.Take(20).Select(f => $"{f.File}:{f.Line} {f.Kind}");
        return "Commit blocked: possible secrets found. Nothing was committed, the files were unstaged.\n"
            + string.Join('\n', lines)
            + (findings.Count > 20 ? $"\n... and {findings.Count - 20} more" : "")
            + $"\nRemove the secret, or add '{SecretScanner.IgnoreMarker}' to the line if it is a false positive.";
    }

    private string Errors(string output)
    {
        var errors = Lines(output).Where(l => l.Contains(": error ")).Select(l => OutputFormat.CompactError(l, guard.Root))
            .Distinct().Take(30).ToList();
        return string.Join('\n', errors.Count > 0
            ? errors
            : Lines(output).TakeLast(30).Select(l => OutputFormat.CompactError(l, guard.Root)));
    }

    private static string[] Lines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
