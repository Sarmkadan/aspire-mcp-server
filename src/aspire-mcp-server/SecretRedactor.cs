using System.Collections.ObjectModel;
using AspireMcpServer.Model;

namespace AspireMcpServer;

/// <summary>
/// Replaces the values of secret-looking environment variables and connection strings.
/// <para>
/// Redaction must happen inside <see cref="IAppModelProvider"/>, before data leaves it. Tools
/// should call <see cref="Redact(ResourceSnapshot)"/> on any snapshot they return and must not
/// bypass it by reading raw values from the app model.
/// </para>
/// <para>
/// When <see cref="IncludeEnvironment"/> is <c>false</c>, <see cref="Redact(ResourceSnapshot)"/> also
/// drops all environment variables, secret or not, so the default configuration does not expose
/// non-secret values such as hostnames or feature flags.
/// </para>
/// </summary>
public sealed class SecretRedactor
{
    /// <summary>
    /// Placeholder written in place of a redacted value.
    /// </summary>
    public const string RedactedValue = "***";

    private readonly string[] _patterns;
    private readonly bool _includeEnvironment;

    /// <summary>
    /// Creates a redactor that uses the secret key patterns from <paramref name="options"/>.
    /// The patterns and <see cref="AspireMcpServerOptions.IncludeEnvironment"/> are copied at construction time;
    /// later changes to the options are not seen.
    /// Empty or whitespace-only patterns are ignored, since they would match every key.
    /// </summary>
    /// <param name="options">Server options whose <see cref="AspireMcpServerOptions.SecretKeyPatterns"/> and
    /// <see cref="AspireMcpServerOptions.IncludeEnvironment"/> are snapshotted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    public SecretRedactor(AspireMcpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _patterns = [.. options.SecretKeyPatterns.Where(static p => !string.IsNullOrWhiteSpace(p))];
        _includeEnvironment = options.IncludeEnvironment;
    }

    /// <summary>
    /// Whether <see cref="Redact(ResourceSnapshot)"/> keeps environment variables. When <c>false</c>,
    /// snapshots are returned with an empty environment.
    /// </summary>
    public bool IncludeEnvironment => _includeEnvironment;

    /// <summary>
    /// Determines whether a key is considered secret.
    /// </summary>
    /// <param name="key">Environment variable name or connection string key.</param>
    /// <returns>
    /// <c>true</c> when <paramref name="key"/> contains any configured pattern, compared case-insensitively;
    /// otherwise <c>false</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <c>null</c>.</exception>
    public bool IsSecretKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        foreach (var pattern in _patterns)
        {
            if (key.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the value to expose for a single key/value pair.
    /// </summary>
    /// <param name="key">Environment variable name or connection string key.</param>
    /// <param name="value">Raw value.</param>
    /// <returns><see cref="RedactedValue"/> when the key is secret; otherwise <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="value"/> is <c>null</c>.</exception>
    public string Redact(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return IsSecretKey(key) ? RedactedValue : value;
    }

    /// <summary>
    /// Returns a copy of an environment dictionary with secret values replaced by <see cref="RedactedValue"/>.
    /// The returned dictionary uses the same key comparer as <paramref name="environment"/> when it can be determined,
    /// and the ordinal comparer otherwise. The input is not modified.
    /// </summary>
    /// <param name="environment">Environment variables to redact.</param>
    /// <returns>A new dictionary with the same keys, with secret values redacted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <c>null</c>.</exception>
    public IReadOnlyDictionary<string, string> Redact(IReadOnlyDictionary<string, string> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        var comparer = environment is Dictionary<string, string> dictionary
            ? dictionary.Comparer
            : StringComparer.Ordinal;

        var redacted = new Dictionary<string, string>(environment.Count, comparer);
        foreach (var (key, value) in environment)
        {
            redacted[key] = Redact(key, value);
        }

        return redacted;
    }

    /// <summary>
    /// Returns a copy of a resource snapshot whose environment has been redacted, or emptied when
    /// <see cref="IncludeEnvironment"/> is <c>false</c>. All other fields are carried over unchanged.
    /// </summary>
    /// <param name="snapshot">Snapshot to redact.</param>
    /// <returns>
    /// A new snapshot with an empty environment when <see cref="IncludeEnvironment"/> is <c>false</c>;
    /// otherwise one with secret environment values replaced by <see cref="RedactedValue"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <c>null</c>.</exception>
    public ResourceSnapshot Redact(ResourceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!_includeEnvironment)
        {
            return snapshot with { Environment = ReadOnlyDictionary<string, string>.Empty };
        }

        return snapshot with { Environment = Redact(snapshot.Environment) };
    }
}
