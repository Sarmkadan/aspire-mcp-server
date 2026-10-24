using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace AspireMcpServer;

/// <summary>
/// Validates <see cref="AspireMcpServerOptions"/> and reports every violation, not just the first.
/// </summary>
/// <remarks>
/// <para>
/// Rules:
/// <list type="bullet">
/// <item><description><see cref="AspireMcpServerOptions.ServerName"/> must not be null or whitespace.</description></item>
/// <item><description><see cref="AspireMcpServerOptions.ServerVersion"/> must be a SemVer 2.0 version such as <c>1.2.3</c> or <c>1.2.3-beta.1</c>.</description></item>
/// <item><description><see cref="AspireMcpServerOptions.Transport"/> must be a defined <see cref="McpTransport"/> value.</description></item>
/// <item><description><see cref="AspireMcpServerOptions.HttpPath"/> must start with <c>/</c> and contain no whitespace, checked only when <see cref="McpTransport.Http"/> is used.</description></item>
/// <item><description><see cref="AspireMcpServerOptions.MaxLogLines"/> must be between 1 and 10 000 inclusive.</description></item>
/// <item><description><see cref="AspireMcpServerOptions.SecretKeyPatterns"/> must not be null, must not be empty, and must not contain null or whitespace entries.</description></item>
/// </list>
/// </para>
/// <para>
/// An empty <see cref="AspireMcpServerOptions.SecretKeyPatterns"/> list is reported as a failure rather than a warning.
/// With no patterns nothing is redacted, so a misconfigured host would leak secrets silently.
/// </para>
/// </remarks>
public sealed partial class AspireMcpServerOptionsValidator : IValidateOptions<AspireMcpServerOptions>
{
    /// <summary>
    /// Smallest accepted value of <see cref="AspireMcpServerOptions.MaxLogLines"/>.
    /// </summary>
    public const int MinLogLines = 1;

    /// <summary>
    /// Largest accepted value of <see cref="AspireMcpServerOptions.MaxLogLines"/>.
    /// </summary>
    public const int MaxLogLinesLimit = 10_000;

    /// <summary>
    /// Validates <paramref name="options"/> and returns every violation found.
    /// </summary>
    /// <param name="options">Options to validate.</param>
    /// <returns>An empty list when the options are valid; otherwise one message per violation, each naming the property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    public static IReadOnlyList<string> Validate(AspireMcpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ServerName))
        {
            failures.Add($"{nameof(AspireMcpServerOptions.ServerName)} must not be null or whitespace.");
        }

        if (string.IsNullOrWhiteSpace(options.ServerVersion) || !SemVerPattern().IsMatch(options.ServerVersion))
        {
            failures.Add($"{nameof(AspireMcpServerOptions.ServerVersion)} must be a SemVer version such as 1.2.3 (got '{options.ServerVersion}').");
        }

        if (!Enum.IsDefined(options.Transport))
        {
            failures.Add($"{nameof(AspireMcpServerOptions.Transport)} must be a defined {nameof(McpTransport)} value (got {(int)options.Transport}).");
        }

        if (options.Transport == McpTransport.Http && !IsValidHttpPath(options.HttpPath))
        {
            failures.Add($"{nameof(AspireMcpServerOptions.HttpPath)} must start with '/' and contain no whitespace when {nameof(McpTransport)}.{nameof(McpTransport.Http)} is used (got '{options.HttpPath}').");
        }

        if (options.MaxLogLines is < MinLogLines or > MaxLogLinesLimit)
        {
            failures.Add($"{nameof(AspireMcpServerOptions.MaxLogLines)} must be between {MinLogLines} and {MaxLogLinesLimit} inclusive (got {options.MaxLogLines}).");
        }

        ValidateSecretKeyPatterns(options.SecretKeyPatterns, failures);

        return failures;
    }

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, AspireMcpServerOptions options)
    {
        var failures = Validate(options);

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsValidHttpPath(string? path) =>
        !string.IsNullOrEmpty(path) && path[0] == '/' && !path.Any(char.IsWhiteSpace);

    private static void ValidateSecretKeyPatterns(IList<string>? patterns, List<string> failures)
    {
        const string property = nameof(AspireMcpServerOptions.SecretKeyPatterns);

        if (patterns is null)
        {
            failures.Add($"{property} must not be null.");
            return;
        }

        if (patterns.Count == 0)
        {
            failures.Add($"{property} must contain at least one pattern; an empty list disables redaction.");
        }

        for (var i = 0; i < patterns.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(patterns[i]))
            {
                failures.Add($"{property}[{i}] must not be null or whitespace.");
            }
        }
    }

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SemVerPattern();
}
