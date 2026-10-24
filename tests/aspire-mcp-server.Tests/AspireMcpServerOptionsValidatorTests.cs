using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AspireMcpServer.Tests;

public sealed class AspireMcpServerOptionsValidatorTests
{
    public static IEnumerable<object[]> ViolatedRules()
    {
        yield return Case(nameof(AspireMcpServerOptions.ServerName), o => o.ServerName = "");
        yield return Case(nameof(AspireMcpServerOptions.ServerName), o => o.ServerName = "   ");
        yield return Case(nameof(AspireMcpServerOptions.ServerName), o => o.ServerName = null!);
        yield return Case(nameof(AspireMcpServerOptions.ServerVersion), o => o.ServerVersion = "");
        yield return Case(nameof(AspireMcpServerOptions.ServerVersion), o => o.ServerVersion = "  ");
        yield return Case(nameof(AspireMcpServerOptions.ServerVersion), o => o.ServerVersion = "1.0");
        yield return Case(nameof(AspireMcpServerOptions.ServerVersion), o => o.ServerVersion = "v1.0.0");
        yield return Case(nameof(AspireMcpServerOptions.ServerVersion), o => o.ServerVersion = "1.0.0.0");
        yield return Case(nameof(AspireMcpServerOptions.ServerVersion), o => o.ServerVersion = "latest");
        yield return Case(nameof(AspireMcpServerOptions.Transport), o => o.Transport = (McpTransport)99);
        yield return Case(nameof(AspireMcpServerOptions.HttpPath), o => { o.Transport = McpTransport.Http; o.HttpPath = "mcp"; });
        yield return Case(nameof(AspireMcpServerOptions.HttpPath), o => { o.Transport = McpTransport.Http; o.HttpPath = ""; });
        yield return Case(nameof(AspireMcpServerOptions.HttpPath), o => { o.Transport = McpTransport.Http; o.HttpPath = null!; });
        yield return Case(nameof(AspireMcpServerOptions.HttpPath), o => { o.Transport = McpTransport.Http; o.HttpPath = "/my path"; });
        yield return Case(nameof(AspireMcpServerOptions.HttpPath), o => { o.Transport = McpTransport.Http; o.HttpPath = "/mcp\t"; });
        yield return Case(nameof(AspireMcpServerOptions.MaxLogLines), o => o.MaxLogLines = 0);
        yield return Case(nameof(AspireMcpServerOptions.MaxLogLines), o => o.MaxLogLines = -1);
        yield return Case(nameof(AspireMcpServerOptions.MaxLogLines), o => o.MaxLogLines = 10_001);
        yield return Case(nameof(AspireMcpServerOptions.SecretKeyPatterns), o => o.SecretKeyPatterns.Clear());
        yield return Case(nameof(AspireMcpServerOptions.SecretKeyPatterns), o => o.SecretKeyPatterns.Add(null!));
        yield return Case(nameof(AspireMcpServerOptions.SecretKeyPatterns), o => o.SecretKeyPatterns.Add(" "));
        yield return Case(nameof(AspireMcpServerOptions.SecretKeyPatterns), o => SetSecretKeyPatternsToNull(o));

        static object[] Case(string property, Action<AspireMcpServerOptions> mutate) => [property, mutate];
    }

    public static IEnumerable<object[]> ValidVersions()
    {
        yield return ["0.1.0"];
        yield return ["10.20.30"];
        yield return ["1.2.3-beta.1"];
        yield return ["1.2.3+build.5"];
    }

    [Fact]
    public void Validate_Defaults_ReturnsNoFailures()
    {
        var failures = AspireMcpServerOptionsValidator.Validate(new AspireMcpServerOptions());

        Assert.Empty(failures);
    }

    [Fact]
    public void Validate_DefaultsViaInterface_Succeeds()
    {
        var validator = new AspireMcpServerOptionsValidator();

        var result = validator.Validate(Options.DefaultName, new AspireMcpServerOptions());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [MemberData(nameof(ViolatedRules))]
    public void Validate_ViolatedRule_FailureMentionsProperty(string property, Action<AspireMcpServerOptions> mutate)
    {
        var options = new AspireMcpServerOptions();
        mutate(options);

        var failures = AspireMcpServerOptionsValidator.Validate(options);

        Assert.NotEmpty(failures);
        Assert.Contains(failures, message => message.Contains(property, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ViolatedRules))]
    public void ValidateViaInterface_ViolatedRule_ReturnsFailed(string property, Action<AspireMcpServerOptions> mutate)
    {
        var options = new AspireMcpServerOptions();
        mutate(options);

        var result = new AspireMcpServerOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, message => message.Contains(property, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ValidVersions))]
    public void Validate_SemVerServerVersion_Succeeds(string version)
    {
        var options = new AspireMcpServerOptions { ServerVersion = version };

        Assert.Empty(AspireMcpServerOptionsValidator.Validate(options));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10_000)]
    public void Validate_MaxLogLinesAtBounds_Succeeds(int maxLogLines)
    {
        var options = new AspireMcpServerOptions { MaxLogLines = maxLogLines };

        Assert.Empty(AspireMcpServerOptionsValidator.Validate(options));
    }

    [Fact]
    public void Validate_InvalidHttpPathWithStdio_Succeeds()
    {
        // HttpPath only matters when the HTTP transport is selected.
        var options = new AspireMcpServerOptions { Transport = McpTransport.Stdio, HttpPath = "no slash" };

        Assert.Empty(AspireMcpServerOptionsValidator.Validate(options));
    }

    [Fact]
    public void Validate_MultipleViolations_ReturnsOneMessagePerViolation()
    {
        var options = new AspireMcpServerOptions
        {
            ServerName = " ",
            ServerVersion = "not-a-version",
            Transport = McpTransport.Http,
            HttpPath = "mcp",
            MaxLogLines = 0,
        };
        options.SecretKeyPatterns.Clear();

        var failures = AspireMcpServerOptionsValidator.Validate(options);

        Assert.Equal(5, failures.Count);
        Assert.Contains(failures, m => m.Contains(nameof(AspireMcpServerOptions.ServerName), StringComparison.Ordinal));
        Assert.Contains(failures, m => m.Contains(nameof(AspireMcpServerOptions.ServerVersion), StringComparison.Ordinal));
        Assert.Contains(failures, m => m.Contains(nameof(AspireMcpServerOptions.HttpPath), StringComparison.Ordinal));
        Assert.Contains(failures, m => m.Contains(nameof(AspireMcpServerOptions.MaxLogLines), StringComparison.Ordinal));
        Assert.Contains(failures, m => m.Contains(nameof(AspireMcpServerOptions.SecretKeyPatterns), StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_BadSecretKeyPatternEntries_ReportsEachBadIndex()
    {
        var options = new AspireMcpServerOptions();
        options.SecretKeyPatterns.Clear();
        options.SecretKeyPatterns.Add("PASSWORD");
        options.SecretKeyPatterns.Add(" ");
        options.SecretKeyPatterns.Add(null!);

        var failures = AspireMcpServerOptionsValidator.Validate(options);

        Assert.Equal(2, failures.Count);
        Assert.Contains(failures, m => m.Contains("SecretKeyPatterns[1]", StringComparison.Ordinal));
        Assert.Contains(failures, m => m.Contains("SecretKeyPatterns[2]", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => AspireMcpServerOptionsValidator.Validate(null!));
    }

    [Fact]
    public async Task AddAspireMcpServer_InvalidConfigure_ResolvingOptionsThrows()
    {
        var services = new ServiceCollection();
        services.AddAspireMcpServer(o => o.MaxLogLines = 0);

        await using var provider = services.BuildServiceProvider();

        Assert.IsType<AspireMcpServerOptionsValidator>(provider.GetRequiredService<IValidateOptions<AspireMcpServerOptions>>());
        var exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AspireMcpServerOptions>>().Value);
        Assert.Contains(exception.Failures, m => m.Contains(nameof(AspireMcpServerOptions.MaxLogLines), StringComparison.Ordinal));
    }

    [Fact]
    public void AddAspireMcpServer_CalledTwice_RegistersValidatorOnce()
    {
        var services = new ServiceCollection();
        services.AddAspireMcpServer();
        services.AddAspireMcpServer();

        Assert.Single(services, d => d.ServiceType == typeof(IValidateOptions<AspireMcpServerOptions>));
    }

    [Fact]
    public async Task AddAspireMcpServer_ConfigurationBinding_RegistersValidator()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AspireMcp:ServerVersion"] = "bogus",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddAspireMcpServer(configuration);

        await using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AspireMcpServerOptions>>().Value);
        Assert.Contains(exception.Failures, m => m.Contains(nameof(AspireMcpServerOptions.ServerVersion), StringComparison.Ordinal));
    }

    private static void SetSecretKeyPatternsToNull(AspireMcpServerOptions options)
    {
        // The property is get-only and never null through the public API, so write the backing field directly.
        var field = typeof(AspireMcpServerOptions).GetField(
            "<SecretKeyPatterns>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Backing field for SecretKeyPatterns not found.");
        field.SetValue(options, null);
    }
}
