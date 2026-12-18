# DotnetMcp

[![CI](https://github.com/CoolLikeGoose/DotnetMcp/actions/workflows/ci.yml/badge.svg)](https://github.com/CoolLikeGoose/DotnetMcp/actions/workflows/ci.yml)

An [MCP](https://modelcontextprotocol.io) server for .NET development. Point it at a project directory and an MCP client such as Claude Desktop can read and edit files, build, run tests and commit, without copy-pasting code back and forth.

The server talks to the client over stdio and is limited to the single directory it is started with.

## Tools

| Tool | Description |
| --- | --- |
| `list_files` | Lists project files recursively, skipping `bin`, `obj`, `.git`, `.vs`, `.idea` and `node_modules`. |
| `search` | Case-insensitive text search. Returns `file:line: text`. |
| `read_file` | Reads a range of lines from a file. |
| `create_file` | Creates a new file. Fails if it already exists. |
| `replace_in_file` | Replaces a fragment that occurs exactly once. Keeps the file's BOM and line endings. |
| `delete_file` | Deletes a single file. Directories cannot be deleted. |
| `dotnet_build` | Builds a solution or project and returns only the errors. |
| `dotnet_test` | Runs tests, optionally filtered. Returns counts and, for failures, the test name, message and line. |
| `git_diff` | Shows `git status` and uncommitted changes. |
| `git_commit` | Commits only the listed files. Never pushes. |

Output is kept short on purpose: partial file reads, single-match edits and trimmed build and test results keep the amount of text sent to the model small.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- git
- make (optional)

## Build

```
make build
make test
make publish OUT=C:/Tools/DotnetMcp
```

Without make:

```
dotnet build DotnetMcp.slnx
dotnet test DotnetMcp.slnx
dotnet publish src/DotnetMcp -c Release -o C:/Tools/DotnetMcp
```

Publish to a directory outside the repository, otherwise the SDK treats the sources as output files and the build fails.

## Usage with Claude Desktop

Open Settings > Developer > Edit Config and add the server to `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "dotnet": {
      "command": "C:/Tools/DotnetMcp/DotnetMcp.exe",
      "args": ["C:/path/to/your/project"]
    }
  }
}
```

Quit Claude Desktop completely (including the tray icon) and start it again. Rebuild with `make publish` after changing the server, with Claude Desktop closed, otherwise the executable is locked.

To try the server without a client, use the [MCP Inspector](https://github.com/modelcontextprotocol/inspector):

```
npx @modelcontextprotocol/inspector C:/Tools/DotnetMcp/DotnetMcp.exe C:/path/to/your/project
```

## Hiding files

Files that may hold secrets are hidden by default: `.env`, `.env.*`, `*.pfx`, `*.p12`, `*.pem`, `*.key`, `id_rsa*`, `id_ed25519*` and `secrets.json`. Templates such as `.env.example` stay visible.

Hidden files cannot be read, searched, created, edited, deleted or committed, they are left out of `list_files`, and their changes are removed from the `git_diff` output.

Add your own patterns with `--deny` (repeat it as needed). A pattern without `/` is matched against every path segment, a pattern with `/` against the whole path relative to the project root. `*`, `?` and `**` are supported, case is ignored.

```json
"args": [
  "C:/path/to/your/project",
  "--deny", "private",
  "--deny", "config/prod/**",
  "--deny", "**/appsettings.Production.json"
]
```

Use `--no-default-deny` to drop the built-in list and keep only your own patterns.

The list is passed as arguments on purpose: a file inside the project could be edited through the server itself, the client configuration cannot.

## Security

- All paths are resolved against the project root. Paths that leave it, symbolic links and anything inside `.git` are rejected.
- The deny list protects against accidental leaks of secrets. It is not a sandbox: `dotnet_build` and `dotnet_test` run the project's code, which can read any file the user can.
- There is no tool that runs arbitrary commands, and nothing that deletes directories or pushes.
- `dotnet_build` and `dotnet_test` execute the project's code, and `git_commit` runs the repository's git hooks. Only connect projects you trust.
- Every command has a three-minute timeout and gets no access to the server's stdin.

## Project layout

```
src/DotnetMcp/      the server
  Tools/            MCP tools (files, build, test, git)
  PathGuard.cs      path validation
  DenyList.cs       hidden file patterns
  ProcessRunner.cs  child process runner with timeout
  TrxReport.cs      test result parser
tests/DotnetMcp.Tests/
```

## Development notes

stdout is reserved for the MCP protocol. Anything written there by the server or by a child process corrupts the stream, so logs go to stderr.
