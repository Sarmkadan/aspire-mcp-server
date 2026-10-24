using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AspireMcpServer.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public async Task AddAspireMcpServer_ResolvesServerAndDependencies_Succeeds()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer();

        await using var provider = services.BuildServiceProvider();

        var server = provider.GetRequiredService<IAspireMcpServer>();
        Assert.IsType<AspireMcpServer>(server);
        Assert.Same(server.Tools, provider.GetRequiredService<IMcpToolRegistry>());
        Assert.IsType<McpToolRegistry>(provider.GetRequiredService<IMcpToolRegistry>());
        Assert.NotNull(provider.GetRequiredService<SecretRedactor>());
    }

    [Fact]
    public async Task AddAspireMcpServer_RegistersSingletons_SameInstanceEachResolve()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer();

        await using var provider = services.BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<IAspireMcpServer>(), provider.GetRequiredService<IAspireMcpServer>());
        Assert.Same(provider.GetRequiredService<IMcpToolRegistry>(), provider.GetRequiredService<IMcpToolRegistry>());
        Assert.Same(provider.GetRequiredService<SecretRedactor>(), provider.GetRequiredService<SecretRedactor>());
    }

    [Fact]
    public void AddAspireMcpServer_DoesNotRegisterAppModelProvider_Unresolvable()
    {
        var services = new ServiceCollection();
        services.AddAspireMcpServer();

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IAppModelProvider));
    }

    [Fact]
    public async Task AddAspireMcpServer_OptionalCommanderAbsent_ResolvesWithoutCommander()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer();

        await using var provider = services.BuildServiceProvider();

        Assert.IsType<AspireMcpServer>(provider.GetRequiredService<IAspireMcpServer>());
    }

    [Fact]
    public async Task AddAspireMcpServer_OptionalCommanderPresent_ResolvesWithCommander()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddSingleton<IResourceCommander, NoOpResourceCommander>();
        services.AddAspireMcpServer(o => o.AllowMutations = true);

        await using var provider = services.BuildServiceProvider();

        Assert.IsType<AspireMcpServer>(provider.GetRequiredService<IAspireMcpServer>());
    }

    [Fact]
    public async Task AddAspireMcpServer_WithConfigure_AppliesCallback()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer(o =>
        {
            o.MaxLogLines = 42;
            o.ServerName = "configured";
        });

        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IAspireMcpServer>().Options;
        Assert.Equal(42, options.MaxLogLines);
        Assert.Equal("configured", options.ServerName);
    }

    [Fact]
    public async Task AddAspireMcpServer_WithoutConfigure_UsesDefaults()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer();

        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IAspireMcpServer>().Options;
        Assert.Equal(500, options.MaxLogLines);
        Assert.False(options.AllowMutations);
    }

    [Fact]
    public async Task AddAspireMcpServer_WithConfiguration_BindsAspireMcpSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AspireMcp:MaxLogLines"] = "42",
                ["AspireMcp:AllowMutations"] = "true",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer(configuration);

        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IAspireMcpServer>().Options;
        Assert.Equal(42, options.MaxLogLines);
        Assert.True(options.AllowMutations);
    }

    [Fact]
    public async Task AddAspireMcpServer_WithJsonConfiguration_BindsAspireMcpSection()
    {
        const string json = """
            {
              "AspireMcp": {
                "MaxLogLines": 77,
                "AllowMutations": true
              }
            }
            """;

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(stream)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer(configuration);

        await using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IAspireMcpServer>().Options;
        Assert.Equal(77, options.MaxLogLines);
        Assert.True(options.AllowMutations);
    }

    [Fact]
    public void AddAspireMcpServer_CalledTwice_DoesNotDuplicateRegistrations()
    {
        var services = new ServiceCollection();
        services.AddAspireMcpServer();
        services.AddAspireMcpServer();

        Assert.Single(services, d => d.ServiceType == typeof(IMcpToolRegistry));
        Assert.Single(services, d => d.ServiceType == typeof(IAspireMcpServer));
        Assert.Single(services, d => d.ServiceType == typeof(SecretRedactor));
    }

    [Fact]
    public async Task AddAspireMcpServer_CalledTwice_ResolvesSingleInstances()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppModelProvider>(new InMemoryAppModelProvider("test-app"));
        services.AddAspireMcpServer();
        services.AddAspireMcpServer();

        await using var provider = services.BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<IAspireMcpServer>(), provider.GetRequiredService<IAspireMcpServer>());
        Assert.Same(provider.GetRequiredService<IMcpToolRegistry>(), provider.GetRequiredService<IMcpToolRegistry>());
    }

    [Fact]
    public void AddAspireMcpServer_NullServices_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!;

        Assert.Throws<ArgumentNullException>(() => services.AddAspireMcpServer());
        Assert.Throws<ArgumentNullException>(() => services.AddAspireMcpServer(new ConfigurationBuilder().Build()));
    }

    [Fact]
    public void AddAspireMcpServer_NullConfiguration_ThrowsArgumentNullException()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => services.AddAspireMcpServer((IConfiguration)null!));
    }
}
