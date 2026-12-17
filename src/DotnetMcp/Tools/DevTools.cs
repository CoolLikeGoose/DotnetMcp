using System.ComponentModel;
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

        var output = stdout + "\n" + stderr;
        var errors = Lines(output).Where(l => l.Contains(": error ")).Distinct().Take(30).ToList();
        return "Build failed\n" + string.Join('\n', errors.Count > 0 ? errors : Lines(output).TakeLast(30));
    }

    [McpServerTool(Name = "dotnet_test")]
    [Description("Runs tests and returns the summary and failures.")]
    public async Task<string> Test(string path = ".", CancellationToken token = default)
    {
        var (code, stdout, stderr) = await ProcessRunner.RunAsync(
            "dotnet", guard.Root, token, "test", guard.Resolve(path), "--nologo", "-v:q");

        var lines = Lines(stdout + "\n" + stderr);
        if (code != 0)
            return "Tests failed\n" + string.Join('\n', lines.TakeLast(60));

        // exit code 0 also means "there was nothing to run"
        var ran = lines.Any(l => l.Contains("total:", StringComparison.OrdinalIgnoreCase));
        return ran
            ? "Tests succeeded\n" + string.Join('\n', lines.TakeLast(5))
            : "No tests were run";
    }

    [McpServerTool(Name = "git_diff", ReadOnly = true)]
    [Description("Shows git status and uncommitted changes.")]
    public async Task<string> GitDiff(CancellationToken token = default)
    {
        var status = await ProcessRunner.RunAsync("git", guard.Root, token, "status", "--short");
        var diff = await ProcessRunner.RunAsync(
            "git", guard.Root, token, "diff", "HEAD", "--no-ext-diff", "--no-textconv");

        var result = status.Output + "\n" + diff.Output;
        // git writes warnings to stderr, show it only when a command failed
        if (status.ExitCode != 0) return "git status failed\n" + status.Error;
        if (diff.ExitCode != 0) result += "git diff failed\n" + diff.Error;

        return result.Length > 20_000 ? result[..20_000] + "\n... truncated" : result;
    }

    private static string[] Lines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
