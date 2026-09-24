namespace AspireMcpServer;

/// <summary>
/// Transport used to expose the MCP server to clients.
/// </summary>
public enum McpTransport
{
    /// <summary>
    /// JSON-RPC over standard input/output. Default for local agents (Claude Desktop, Copilot CLI).
    /// </summary>
    Stdio = 0,

    /// <summary>
    /// Streamable HTTP endpoint hosted alongside the Aspire AppHost.
    /// </summary>
    Http = 1,
}

/// <summary>
/// Configuration for <see cref="IAspireMcpServer"/>.
/// </summary>
public sealed class AspireMcpServerOptions
{
    /// <summary>
    /// Configuration section name used when binding from <c>IConfiguration</c>.
    /// </summary>
    public const string SectionName = "AspireMcp";

    /// <summary>
    /// Server name advertised to MCP clients during the <c>initialize</c> handshake.
    /// </summary>
    public string ServerName { get; set; } = "aspire-mcp-server";

    /// <summary>
    /// Server version advertised to MCP clients.
    /// </summary>
    public string ServerVersion { get; set; } = "0.1.0";

    /// <summary>
    /// Transport the server listens on.
    /// </summary>
    public McpTransport Transport { get; set; } = McpTransport.Stdio;

    /// <summary>
    /// HTTP endpoint path when <see cref="Transport"/> is <see cref="McpTransport.Http"/>.
    /// </summary>
    public string HttpPath { get; set; } = "/mcp";

    /// <summary>
    /// When <c>true</c>, tools that mutate the app model (start/stop/restart resources) are registered.
    /// Read-only tools are always registered.
    /// </summary>
    public bool AllowMutations { get; set; }

    /// <summary>
    /// When <c>true</c>, resource environment variables are included in snapshots.
    /// Values matching <see cref="SecretKeyPatterns"/> are redacted regardless.
    /// </summary>
    public bool IncludeEnvironment { get; set; }

    /// <summary>
    /// Case-insensitive substrings that mark an environment variable or connection string as secret.
    /// </summary>
    public IList<string> SecretKeyPatterns { get; } = ["PASSWORD", "SECRET", "TOKEN", "KEY", "CONNECTIONSTRING"];

    /// <summary>
    /// Maximum number of log lines returned by a single <c>get_logs</c> tool call.
    /// </summary>
    public int MaxLogLines { get; set; } = 500;
}
