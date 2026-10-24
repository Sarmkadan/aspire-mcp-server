using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AspireMcpServer;

/// <summary>
/// Registers <see cref="IAspireMcpServer"/> and its dependencies in an <see cref="IServiceCollection"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IAppModelProvider"/> is intentionally not registered here. The AppHost owns the Aspire
/// application model and must register its own implementation (wrapping <c>DistributedApplicationModel</c>
/// and <c>ResourceNotificationService</c>) before the server is resolved. Resolving <see cref="IAspireMcpServer"/>
/// without one throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// <see cref="IResourceCommander"/> is optional. It is only needed when <see cref="AspireMcpServerOptions.AllowMutations"/>
/// is <c>true</c>; register one in the AppHost if mutating tools are enabled.
/// </para>
/// <para>
/// Registration is idempotent: services are added with <c>TryAdd*</c>, so calling these methods more than once
/// does not duplicate service registrations.
/// </para>
/// </remarks>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the MCP server, configured in code.
    /// </summary>
    /// <param name="services">Service collection to add to.</param>
    /// <param name="configure">Optional callback that sets <see cref="AspireMcpServerOptions"/> values.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <c>null</c>.</exception>
    public static IServiceCollection AddAspireMcpServer(
        this IServiceCollection services,
        Action<AspireMcpServerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var optionsBuilder = services.AddOptions<AspireMcpServerOptions>();
        if (configure is not null)
        {
            optionsBuilder.Configure(configure);
        }

        AddOptionsValidation(services, optionsBuilder);

        return AddCore(services);
    }

    /// <summary>
    /// Registers the MCP server and binds <see cref="AspireMcpServerOptions"/> from the
    /// <c>AspireMcp</c> section of <paramref name="configuration"/>.
    /// </summary>
    /// <param name="services">Service collection to add to.</param>
    /// <param name="configuration">Configuration root or section containing the <c>AspireMcp</c> section.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configuration"/> is <c>null</c>.</exception>
    public static IServiceCollection AddAspireMcpServer(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var optionsBuilder = services.AddOptions<AspireMcpServerOptions>()
            .Bind(configuration.GetSection(AspireMcpServerOptions.SectionName));

        AddOptionsValidation(services, optionsBuilder);

        return AddCore(services);
    }

    private static void AddOptionsValidation(IServiceCollection services, OptionsBuilder<AspireMcpServerOptions> optionsBuilder)
    {
        // TryAdd keeps repeated registration idempotent; a second validator would report every failure twice.
        services.TryAddSingleton<IValidateOptions<AspireMcpServerOptions>, AspireMcpServerOptionsValidator>();
        optionsBuilder.ValidateOnStart();
    }

    private static IServiceCollection AddCore(IServiceCollection services)
    {
        services.TryAddSingleton<IMcpToolRegistry, McpToolRegistry>();
        services.TryAddSingleton(static provider => new SecretRedactor(
            provider.GetRequiredService<IOptions<AspireMcpServerOptions>>().Value));
        services.TryAddSingleton<IAspireMcpServer>(static provider => new AspireMcpServer(
            provider.GetRequiredService<IAppModelProvider>(),
            provider.GetRequiredService<IMcpToolRegistry>(),
            provider.GetRequiredService<IOptions<AspireMcpServerOptions>>().Value,
            provider.GetService<IResourceCommander>()));

        return services;
    }
}
