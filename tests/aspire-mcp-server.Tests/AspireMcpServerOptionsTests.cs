using AspireMcpServer;

namespace AspireMcpServer.Tests;

public sealed class AspireMcpServerOptionsTests
{
    [Fact]
    public void Defaults_AreSafe()
    {
        var options = new AspireMcpServerOptions();

        Assert.Equal(McpTransport.Stdio, options.Transport);
        Assert.False(options.AllowMutations);
        Assert.False(options.IncludeEnvironment);
        Assert.Contains("PASSWORD", options.SecretKeyPatterns);
        Assert.Equal(500, options.MaxLogLines);
    }
}
