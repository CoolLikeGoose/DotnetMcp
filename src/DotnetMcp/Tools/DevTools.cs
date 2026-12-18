using System.ComponentModel;
using System.Xml.Linq;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace DotnetMcp.Tools;

[McpServerToolType]
public sealed class DevTools(PathGuard guard)
{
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
                return $"Tests failed ({summary})\n\n" + string.Join("\n\n", failures);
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
        }

        var commit = await ProcessRunner.RunAsync(
            "git", guard.Root, token, ["--literal-pathspecs", "commit", "-m", message, "--", .. paths]);

        return commit.ExitCode == 0
            ? commit.Output
            : "git commit failed\n" + commit.Output + commit.Error;
    }

    [McpServerTool(Name = "git_diff", ReadOnly = true)]
    [Description("Shows git status and uncommitted changes.")]
    public async Task<string> GitDiff(CancellationToken token = default)
    {
        var status = await ProcessRunner.RunAsync("git", guard.Root, token, "status", "--short");
        var diff = await ProcessRunner.RunAsync(
            "git", guard.Root, token, "diff", "HEAD", "--no-ext-diff", "--no-textconv");

        // git writes warnings to stderr, show it only when a command failed
        if (status.ExitCode != 0) return "git status failed\n" + status.Error;

        var result = GitOutputFilter.FilterStatus(status.Output, guard.IsDeniedRelative)
            + "\n\n" + GitOutputFilter.FilterDiff(diff.Output, guard.IsDeniedRelative);
        if (diff.ExitCode != 0) result += "git diff failed\n" + diff.Error;

        return result.Length > 20_000 ? result[..20_000] + "\n... truncated" : result;
    }

    private static string Errors(string output)
    {
        var errors = Lines(output).Where(l => l.Contains(": error ")).Distinct().Take(30).ToList();
        return string.Join('\n', errors.Count > 0 ? errors : Lines(output).TakeLast(30));
    }

    private static string[] Lines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
