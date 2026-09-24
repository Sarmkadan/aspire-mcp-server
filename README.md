# aspire-mcp-server

Expose the .NET Aspire app model as an MCP (Model Context Protocol) server for AI agents like Claude and GitHub Copilot.

An agent connected to this server can ask "what resources are running, on which URLs, what does the API log say" and act on the answer, instead of you copy-pasting from the Aspire dashboard.

> Status: early scaffold. Public API shape is defined; implementation is in progress.

## Features

- Read-only view of the distributed application: resources, types, states, endpoints, dependencies
- Resource logs on demand (bounded by `MaxLogLines`)
- Live watch of resource state transitions
- Optional mutating tools (`start_resource`, `stop_resource`, `restart_resource`), off by default
- Secret redaction for environment variables and connection strings
- Transports: stdio (local agents) and Streamable HTTP (hosted alongside the AppHost)
- Zero dependency on Aspire hosting types in the transport model; snapshots are plain records

## Quick start

```csharp
using AspireMcpServer;

var builder = DistributedApplication.CreateBuilder(args);

var db  = builder.AddPostgres("db");
var api = builder.AddProject<Projects.Api>("api").WithReference(db);

// Expose the app model to AI agents over stdio.
builder.AddMcpServer(options =>
{
    options.Transport = McpTransport.Stdio;
    options.AllowMutations = false;      // read-only by default
    options.IncludeEnvironment = false;  // no env vars unless you opt in
});

builder.Build().Run();
```

Claude Desktop config (`claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "aspire": {
      "command": "dotnet",
      "args": ["run", "--project", "./MyApp.AppHost"]
    }
  }
}
```

Built-in tools:

| Tool | Mutating | Description |
|------|----------|-------------|
| `list_resources` | no | All resources with type, state and endpoints |
| `get_resource` | no | One resource by name |
| `get_endpoints` | no | Resolved URLs for a resource |
| `get_logs` | no | Last N log lines of a resource |
| `start_resource` | yes | Start a stopped resource |
| `stop_resource` | yes | Stop a running resource |
| `restart_resource` | yes | Restart a resource |

## Installation

```bash
dotnet add package aspire-mcp-server
```

Requires .NET 9.0 or later.

## Building from source

```bash
git clone <repo-url>
cd aspire-mcp-server
dotnet build
dotnet test
```

## License

MIT. See [LICENSE](LICENSE).
