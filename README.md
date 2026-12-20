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
| `outline` | Lists the types and members of a C# file with line numbers (Roslyn, syntax only). |
| `read_symbol` | Reads one C# type or member by name, e.g. `Search` or `FileTools.Search`, including all overloads. |
| `create_file` | Creates a new file. Fails if it already exists. |
| `replace_in_file` | Applies several edits in one call, each `oldText` must occur exactly once. All or none are applied. Keeps the file's BOM and line endings. |
| `delete_file` | Deletes a single file. Directories cannot be deleted. |
| `dotnet_build` | Builds a solution or project and returns only the errors. |
| `dotnet_test` | Runs tests, optionally filtered. Returns counts and, for failures, the test name, message and line. |
| `git_diff` | Shows `git status`. With `path`, shows the diff of that file or directory (`.` for everything). |
| `git_commit` | Commits only the listed files. Blocks the commit if the added lines contain credentials. Never pushes. |

## Token usage

Everything a tool returns stays in the model's context for the rest of the conversation, so output is kept small on purpose:

- `list_files` and `search` print each directory or file once instead of repeating the path on every line. Long lines are cut and `search` returns at most 50 matches by default.
- `read_file` and `search` refuse binary files. `read_file` adds a `[lines a-b of N]` header only when it returns part of a file, and caps the result at about 30,000 characters.
- `outline` and `read_symbol` let the model read one method instead of a whole file.
- `replace_in_file` takes several edits per call, because every extra call costs a full round trip. Errors name the edit and, for ambiguous matches, the line numbers.
- `git_diff` returns only the status by default. A diff is shown on request, with two lines of context and no `index` lines.
- Build and test errors use paths relative to the project root, without the trailing `[project.csproj]` that MSBuild appends.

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

## Secret scan

Before `git_commit` commits, the lines it is about to add are checked for credentials: AWS, GitHub, Slack, Stripe, Google and AI provider keys, private key blocks, JWTs, passwords in connection strings and quoted values assigned to names like `apiKey`, `secret` or `token`. Only added lines are scanned, so existing code is not reported again.

If something is found, nothing is committed, the files are unstaged and the result lists `file:line kind`. The secret itself is never printed.

For a false positive add `secret-scan:ignore` to the line, for example in a comment. Use `--no-secret-scan` in the arguments to switch the scan off.

This is a pattern check, not a guarantee: unusual secrets will pass, so keep real secrets out of the repository anyway.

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
  SecretScanner.cs  credential patterns for git_commit
  CSharpOutline.cs  outline and member extraction with Roslyn
  ProcessRunner.cs  child process runner with timeout
  TrxReport.cs      test result parser
tests/DotnetMcp.Tests/
```

## License

MIT, see [LICENSE](LICENSE).

## Development notes

stdout is reserved for the MCP protocol. Anything written there by the server or by a child process corrupts the stream, so logs go to stderr.
