# aspire-mcp-server

Expose the .NET Aspire app model as an MCP (Model Context Protocol) server for AI agents like Claude and GitHub Copilot.

An agent connected to this server can ask "what resources are running, on which URLs, what does the API log say" and act on the answer, instead of you copy-pasting from the Aspire dashboard.

> Status: the built-in and custom tools, the JSON-RPC dispatcher, the stdio transport and the in-memory app model provider are implemented; the Aspire-backed provider, the `AddMcpServer` hosting extension and the HTTP transport are not yet.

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

## Tool reference

Each tool is called with a JSON-RPC `tools/call` request. The result is a `CallToolResult` with one text block that holds the payload as a JSON string:

```json
{"jsonrpc":"2.0","id":5,"result":{"content":[{"type":"text","text":"{\"resourceName\":\"api\",\"maxLines\":2,\"lines\":[\"info: Npgsql.Connection[0] Opened connection to db:5432\",\"warn: Api.Controllers.OrdersController[1001] Slow query: 412 ms\"],\"truncated\":false}"}],"isError":false}}
```

The payloads below are pretty-printed. The examples use a sample AppHost named `shop-aspire` with `IncludeEnvironment` set to `true`. Values whose keys match `SecretKeyPatterns` appear as `"***"`.

A resource that does not exist is not a protocol error. `get_resource` and `get_endpoints` return `{"error":"resource_not_found","resourceName":"<name>"}` with `isError: false`. `isError` is `true` only when the handler throws, for example when `resourceName` is missing.

### list_resources

```json
{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_resources","arguments":{}}}
```

Payload (`AppModelSnapshot`):

```json
{
  "applicationName": "shop-aspire",
  "capturedAt": "2026-10-24T22:37:22.3807865+00:00",
  "resources": [
    {
      "name": "api",
      "resourceType": "Project",
      "state": "Running",
      "endpoints": [
        { "name": "http", "scheme": "http", "url": "http://localhost:5123" },
        { "name": "https", "scheme": "https", "url": "https://localhost:7123" }
      ],
      "environment": {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "DB_PASSWORD": "***"
      },
      "dependsOn": ["db"]
    },
    {
      "name": "db",
      "resourceType": "Container",
      "state": "Running",
      "endpoints": [
        { "name": "tcp", "scheme": "tcp", "url": "tcp://localhost:5432" }
      ],
      "environment": {
        "POSTGRES_USER": "app",
        "POSTGRES_PASSWORD": "***"
      },
      "dependsOn": []
    },
    {
      "name": "web",
      "resourceType": "Project",
      "state": "Starting",
      "endpoints": [
        { "name": "http", "scheme": "http" }
      ],
      "environment": {},
      "dependsOn": ["api"]
    }
  ]
}
```

The in-memory provider sorts `resources` by name. An endpoint without a `url` has not been allocated yet.

### get_resource

```json
{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"get_resource","arguments":{"resourceName":"api"}}}
```

Payload (`ResourceSnapshot`):

```json
{
  "name": "api",
  "resourceType": "Project",
  "state": "Running",
  "endpoints": [
    { "name": "http", "scheme": "http", "url": "http://localhost:5123" },
    { "name": "https", "scheme": "https", "url": "https://localhost:7123" }
  ],
  "environment": {
    "ASPNETCORE_ENVIRONMENT": "Development",
    "DB_PASSWORD": "***"
  },
  "dependsOn": ["db"]
}
```

### get_endpoints

```json
{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"get_endpoints","arguments":{"resourceName":"web"}}}
```

Payload (`resourceName` and `endpoints` only):

```json
{
  "resourceName": "web",
  "endpoints": [
    { "name": "http", "scheme": "http" }
  ]
}
```

### get_logs

```json
{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"get_logs","arguments":{"resourceName":"api","maxLines":2}}}
```

Payload:

```json
{
  "resourceName": "api",
  "maxLines": 2,
  "lines": [
    "info: Npgsql.Connection[0] Opened connection to db:5432",
    "warn: Api.Controllers.OrdersController[1001] Slow query: 412 ms"
  ],
  "truncated": false
}
```

`lines` holds the most recent lines, oldest first. `maxLines` is the effective limit, clamped to the range 1 to `MaxLogLines` (default 500). With `maxLines` set to 1000 the response reports `"maxLines": 500` and `"truncated": true`.

### start_resource

```json
{"jsonrpc":"2.0","id":8,"method":"tools/call","params":{"name":"start_resource","arguments":{"resourceName":"db"}}}
```

Payload:

```json
{
  "resourceName": "db",
  "action": "start",
  "accepted": true
}
```

### stop_resource

```json
{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"stop_resource","arguments":{"resourceName":"db"}}}
```

Payload:

```json
{
  "resourceName": "db",
  "action": "stop",
  "accepted": true
}
```

### restart_resource

```json
{"jsonrpc":"2.0","id":9,"method":"tools/call","params":{"name":"restart_resource","arguments":{"resourceName":"api"}}}
```

Payload:

```json
{
  "resourceName": "api",
  "action": "restart",
  "accepted": true
}
```

`accepted` means Aspire accepted the command. It does not mean the resource has reached the new state; watch `state` with `get_resource`. The three mutating tools are registered only when `AllowMutations` is `true`. Otherwise `tools/call` returns the JSON-RPC error `-32602` (`Unknown tool`).

## Custom tools

Extra tools go into the registry returned by `IAspireMcpServer.Tools`. You can register them before or after `StartAsync`, because `tools/list` reads the registry on every request. `Register` throws `InvalidOperationException` when the name is already taken, so avoid the built-in names.

```csharp
using System.Text.Json;
using AspireMcpServer;

public static class CustomTools
{
    public static void Register(IAspireMcpServer server, IAppModelProvider appModel)
    {
        using var document = JsonDocument.Parse("""
            {
              "type": "object",
              "properties": {
                "state": {
                  "type": "string",
                  "description": "Only count resources in this state, e.g. Running"
                }
              },
              "additionalProperties": false
            }
            """);

        McpToolHandler handler = async (arguments, cancellationToken) =>
        {
            var snapshot = await appModel.GetSnapshotAsync(cancellationToken);
            var state = arguments.TryGetProperty("state", out var value) ? value.GetString() : null;
            var count = snapshot.Resources.Count(r => state is null || r.State == state);
            return JsonSerializer.SerializeToElement(new { state, count });
        };

        server.Tools.Register(new McpToolDescriptor(
            "count_resources",
            "Counts the resources of the running app model, optionally only those in the given state.",
            document.RootElement.Clone(),
            IsMutating: false,
            handler));
    }
}
```

Call it with:

```json
{"jsonrpc":"2.0","id":10,"method":"tools/call","params":{"name":"count_resources","arguments":{"state":"Running"}}}
```

Payload:

```json
{
  "state": "Running",
  "count": 2
}
```

Notes:

- `RootElement.Clone()` is required. The `JsonDocument` is disposed at the end of the `using`, and its `RootElement` is not valid after that.
- `IsMutating` is descriptor metadata only. It is not sent in `tools/list`, and the server does not check it against `AllowMutations`. A mutating custom tool has to enforce its own guard.
- Return secret values only after they have passed through `SecretRedactor`.

## Configuration

All settings live on `AspireMcpServerOptions`. Defaults are taken from the source.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `ServerName` | `string` | `"aspire-mcp-server"` | Name advertised to clients in the `initialize` handshake. Must not be empty or whitespace. |
| `ServerVersion` | `string` | `"0.1.0"` | Version advertised to clients in the `initialize` handshake. |
| `Transport` | `McpTransport` | `McpTransport.Stdio` | `McpTransport.Stdio` (JSON-RPC over stdin/stdout) or `McpTransport.Http` (Streamable HTTP). |
| `HttpPath` | `string` | `"/mcp"` | Endpoint path used when `Transport` is `Http`. Must start with `/`. |
| `AllowMutations` | `bool` | `false` | Registers `start_resource`, `stop_resource` and `restart_resource`. See [Security model](#security-model). |
| `IncludeEnvironment` | `bool` | `false` | Requests that resource environment variables be included in snapshots. See [Security model](#security-model). |
| `SecretKeyPatterns` | `IList<string>` | `"PASSWORD"`, `"SECRET"`, `"TOKEN"`, `"KEY"`, `"CONNECTIONSTRING"` | Case-insensitive substrings that mark a key as secret. Extend it with `Add`; the list is read-only, so it cannot be replaced. |
| `MaxLogLines` | `int` | `500` | Upper bound on lines returned by one `get_logs` call. Must be greater than zero. |

`SectionName` is `"AspireMcp"`. Configuration binding and the `AddMcpServer` hosting extension are not implemented yet (see Status above), so the examples below show the intended shape.

### appsettings.json

```json
{
  "AspireMcp": {
    "ServerName": "shop-aspire",
    "Transport": "Stdio",
    "AllowMutations": false,
    "IncludeEnvironment": false,
    "MaxLogLines": 200
  }
}
```

### Code

```csharp
builder.AddMcpServer(options =>
{
    options.ServerName = "shop-aspire";
    options.Transport = McpTransport.Stdio;
    options.AllowMutations = false;
    options.IncludeEnvironment = false;
    options.SecretKeyPatterns.Add("CREDENTIAL");
    options.MaxLogLines = 200;
});
```

### Streamable HTTP client

Once `Transport` is `McpTransport.Http` (not implemented yet), the server listens on `HttpPath` on the AppHost. Point the client at it, for example in a project-level `.mcp.json` for Claude Code or an MCP config file for GitHub Copilot:

```json
{
  "mcpServers": {
    "aspire": {
      "type": "http",
      "url": "http://localhost:5000/mcp"
    }
  }
}
```

## Security model

**Read-only by default.** `AllowMutations` is `false` unless you set it. When it is `false`, the three mutating tools (`start_resource`, `stop_resource`, `restart_resource`) are not registered at all. They do not appear in `tools/list`, and a `tools/call` for them returns `-32602` (`Unknown tool`). They are not listed and then denied. Setting `AllowMutations` to `true` requires an `IResourceCommander`; the server fails to start without one.

**Environment is off.** `IncludeEnvironment` is `false` by default because environment variables often hold connection strings, API keys and passwords, and anything a tool returns is sent to the AI agent and may be kept in its context or logs. Turn it on only when the agent needs configuration values. `list_resources` and `get_resource` return an empty `environment` object unless `IncludeEnvironment` is `true`, whatever the app model provider populates.

**Secret redaction.** A key is secret when it contains any entry of `SecretKeyPatterns` as a substring, compared case-insensitively (`DB_PASSWORD`, `ConnectionStrings__Db` and `apiKey` all match the defaults). The value of a secret key is replaced with `***`; the key itself is kept, so the agent can see that a value exists. Values under non-secret keys are also scanned for credentials, so the password in a URL such as `postgres://app:S3cr3t@db` and the value of a secret segment in a `key=value;` list such as `Password=...` are masked, and the rest of the value is kept. Redaction is done by `SecretRedactor`, which the `list_resources` and `get_resource` tools call on each snapshot before they return it. The patterns are copied when the server starts, so changes made after `StartAsync` have no effect. Empty or whitespace-only patterns are ignored.

**Custom patterns.** Add patterns in the code configuration, before the server starts:

```csharp
options.SecretKeyPatterns.Add("CREDENTIAL");
options.SecretKeyPatterns.Add("CERT");
```

Matching is by substring, so a short pattern can redact more than you intend. `KEY` matches `MONKEY_MODE`, for example. Prefer specific patterns, and remember that the defaults apply unless you have removed them, which you cannot do through this list.

**Log cap as a cost guard.** `get_logs` clamps the requested `maxLines` to the range 1 to `MaxLogLines`, and reports `truncated` when the request was clamped. Because every returned line becomes part of the agent's context, this bounds the tokens a single call can add. The cap applies per call, not per session, so an agent can still make several calls. Lower `MaxLogLines` if your logs are large or the agent is billed per token.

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
