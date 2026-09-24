# aspire-mcp-server

Library that exposes a running .NET Aspire app model as an MCP server for AI agents.

## Commands

```bash
dotnet build                                  # build everything (warnings are errors)
dotnet test                                   # run xunit tests
dotnet test --filter "FullyQualifiedName~Options"   # single test class
dotnet pack src/aspire-mcp-server -c Release  # produce the NuGet package
dotnet format --verify-no-changes             # check .editorconfig compliance
```

SDK: net9.0 target. Any SDK >= 9 builds it (10.x installs the 9.0 targeting pack via NuGet on restore).

## Layout

```
src/aspire-mcp-server/            library (assembly AspireMcpServer, package id aspire-mcp-server)
  AspireMcpServerOptions.cs       options + McpTransport enum
  IAspireMcpServer.cs             server lifetime contract
  AspireMcpServer.cs              default implementation (stubs, NotImplementedException)
  IAppModelProvider.cs            reads the Aspire app model -> snapshots
  IMcpToolRegistry.cs             tool descriptors + registry contract
  Model/ResourceSnapshot.cs       transport-neutral records sent to clients
tests/aspire-mcp-server.Tests/    xunit
Directory.Build.props             Nullable, LangVersion latest, TreatWarningsAsErrors, analyzers
```

## Architecture

Three layers, dependency direction top to bottom:

1. **Transport** (`IAspireMcpServer`): stdio or Streamable HTTP, JSON-RPC framing, `initialize` / `tools/list` / `tools/call`.
2. **Tools** (`IMcpToolRegistry`, `McpToolDescriptor`): each tool is name + JSON Schema + handler. Mutating tools are only registered when `AllowMutations` is true.
3. **App model** (`IAppModelProvider`): the only layer that touches Aspire hosting types (`DistributedApplicationModel`, `ResourceNotificationService`, `ResourceLoggerService`). It projects them into `Model/*` records.

`Model/*` records must stay free of Aspire types so clients and tests do not need the Aspire hosting package.

## Conventions

- File-scoped namespaces, braces always, 4 spaces (enforced via .editorconfig, `EnforceCodeStyleInBuild`).
- Root namespace `AspireMcpServer`; folders map to sub-namespaces (`AspireMcpServer.Model`).
- Public API gets XML docs; `GenerateDocumentationFile` is on, so missing docs fail the build.
- Records for data, interfaces for seams, `sealed` by default.
- Secrets: anything matching `SecretKeyPatterns` is redacted before leaving `IAppModelProvider`. Never bypass it in a tool.
- Tests: one class per unit under test, `Method_Scenario_Expectation` naming.
- Commits: conventional commits (`feat:`, `fix:`, `test:`, `chore:`). No `Co-Authored-By` trailers.
