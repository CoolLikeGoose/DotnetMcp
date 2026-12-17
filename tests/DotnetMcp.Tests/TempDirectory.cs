namespace DotnetMcp.Tests;

public sealed class TempDirectory : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("dotnetmcp-").FullName;

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
