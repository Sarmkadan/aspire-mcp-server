using AspireMcpServer.Model;

namespace AspireMcpServer.Tests;

public sealed class SecretRedactorTests
{
    [Theory]
    [InlineData("ConnectionStrings__Db")]
    [InlineData("API_KEY")]
    [InlineData("postgres_password")]
    [InlineData("MyToken")]
    public void IsSecretKey_DefaultPatterns_MatchesCaseInsensitively(string key)
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions());

        Assert.True(redactor.IsSecretKey(key));
    }

    [Theory]
    [InlineData("ASPNETCORE_URLS")]
    [InlineData("PORT")]
    public void IsSecretKey_DefaultPatterns_IgnoresNonSecretKeys(string key)
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions());

        Assert.False(redactor.IsSecretKey(key));
    }

    [Fact]
    public void Redact_Dictionary_ReplacesOnlySecretValues()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions());
        var environment = new Dictionary<string, string>
        {
            ["API_KEY"] = "test-api-key",
            ["PORT"] = "8080",
            ["postgres_password"] = "test-password",
            ["ASPNETCORE_URLS"] = "http://localhost:5000",
        };

        var redacted = redactor.Redact(environment);

        Assert.Equal("***", redacted["API_KEY"]);
        Assert.Equal("***", redacted["postgres_password"]);
        Assert.Equal("8080", redacted["PORT"]);
        Assert.Equal("http://localhost:5000", redacted["ASPNETCORE_URLS"]);
    }

    [Fact]
    public void Redact_Dictionary_DoesNotMutateInput()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions());
        var environment = new Dictionary<string, string>
        {
            ["API_KEY"] = "test-api-key",
            ["PORT"] = "8080",
        };

        _ = redactor.Redact(environment);

        Assert.Equal("test-api-key", environment["API_KEY"]);
        Assert.Equal("8080", environment["PORT"]);
    }

    [Fact]
    public void Redact_CustomPatterns_UsesOptionsList()
    {
        var options = new AspireMcpServerOptions();
        options.SecretKeyPatterns.Clear();
        options.SecretKeyPatterns.Add("PIN");
        var redactor = new SecretRedactor(options);
        var environment = new Dictionary<string, string>
        {
            ["USER_PIN"] = "test-pin",
            ["API_KEY"] = "test-api-key",
        };

        var redacted = redactor.Redact(environment);

        Assert.Equal("***", redacted["USER_PIN"]);
        Assert.Equal("test-api-key", redacted["API_KEY"]);
        Assert.False(redactor.IsSecretKey("PASSWORD"));
    }

    [Fact]
    public void Redact_ResourceSnapshot_ReturnsCopyWithRedactedEnvironment()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions { IncludeEnvironment = true });
        var endpoints = new List<ResourceEndpoint>
        {
            new("http", "http", "http://localhost:5000"),
        };
        var dependsOn = new List<string> { "postgres" };
        var snapshot = new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            endpoints,
            new Dictionary<string, string>
            {
                ["API_KEY"] = "test-api-key",
                ["PORT"] = "8080",
            },
            dependsOn);

        var redacted = redactor.Redact(snapshot);

        Assert.NotSame(snapshot, redacted);
        Assert.Equal("api", redacted.Name);
        Assert.Equal("Project", redacted.ResourceType);
        Assert.Equal("Running", redacted.State);
        Assert.Equal(endpoints, redacted.Endpoints);
        Assert.Equal(dependsOn, redacted.DependsOn);
        Assert.Equal("***", redacted.Environment["API_KEY"]);
        Assert.Equal("8080", redacted.Environment["PORT"]);
        Assert.Equal("test-api-key", snapshot.Environment["API_KEY"]);
    }

    [Fact]
    public void Redact_EmptyEnvironment_ReturnsEmpty()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions());

        var redacted = redactor.Redact(new Dictionary<string, string>());

        Assert.Empty(redacted);
    }

    [Fact]
    public void Redact_ResourceSnapshot_IncludeEnvironmentFalse_ReturnsEmptyEnvironment()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions { IncludeEnvironment = false });
        var endpoints = new List<ResourceEndpoint>
        {
            new("http", "http", "http://localhost:5000"),
        };
        var dependsOn = new List<string> { "postgres" };
        var snapshot = new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            endpoints,
            new Dictionary<string, string>
            {
                ["API_KEY"] = "test-api-key",
                ["PORT"] = "8080",
            },
            dependsOn);

        var redacted = redactor.Redact(snapshot);

        Assert.Empty(redacted.Environment);
        Assert.Equal("api", redacted.Name);
        Assert.Equal(endpoints, redacted.Endpoints);
        Assert.Equal(dependsOn, redacted.DependsOn);
        Assert.Equal(2, snapshot.Environment.Count);
    }

    [Fact]
    public void Redact_ResourceSnapshot_IncludeEnvironmentTrue_KeepsKeysAndRedactsSecrets()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions { IncludeEnvironment = true });
        var snapshot = new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            [],
            new Dictionary<string, string>
            {
                ["API_KEY"] = "test-api-key",
                ["PORT"] = "8080",
            },
            []);

        var redacted = redactor.Redact(snapshot);

        Assert.Equal(["API_KEY", "PORT"], redacted.Environment.Keys.Order());
        Assert.Equal("***", redacted.Environment["API_KEY"]);
        Assert.Equal("8080", redacted.Environment["PORT"]);
    }

    [Fact]
    public void IncludeEnvironment_IsSnapshottedAtConstruction()
    {
        var options = new AspireMcpServerOptions { IncludeEnvironment = false };
        var redactor = new SecretRedactor(options);
        options.IncludeEnvironment = true;
        var snapshot = new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            [],
            new Dictionary<string, string> { ["PORT"] = "8080" },
            []);

        Assert.False(redactor.IncludeEnvironment);
        Assert.Empty(redactor.Redact(snapshot).Environment);
    }
}
