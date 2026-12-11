using System.Collections.ObjectModel;
using System.Text;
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
    /// <para>
    /// A secret key yields <see cref="RedactedValue"/>. Any other value is scanned for credentials: the password in a URL
    /// user-info (<c>scheme://user:password@host</c>) and the value of each secret-named segment in a <c>key=value;</c> list
    /// are replaced with <see cref="RedactedValue"/>, and the rest of the value is kept byte for byte. Scanning is linear in
    /// the length of the value, so there is no size limit.
    /// </para>
    /// </summary>
    /// <param name="key">Environment variable name or connection string key.</param>
    /// <param name="value">Raw value.</param>
    /// <returns>
    /// <see cref="RedactedValue"/> when the key is secret; otherwise <paramref name="value"/> with any credentials masked.
    /// When nothing needs masking, <paramref name="value"/> itself is returned.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="value"/> is <c>null</c>.</exception>
    public string Redact(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return IsSecretKey(key) ? RedactedValue : MaskCredentials(value);
    }

    private string MaskCredentials(string value)
    {
        if (value.IndexOf("://", StringComparison.Ordinal) < 0 && value.IndexOf('=') < 0)
        {
            return value;
        }

        return MaskSecretSegments(MaskUrlPasswords(value));
    }

    private static string MaskUrlPasswords(string value)
    {
        List<(int Start, int End)>? masks = null;
        int marker = value.IndexOf("://", StringComparison.Ordinal);
        while (marker >= 0)
        {
            int authorityStart = marker + 3;
            int authorityLength = value.AsSpan(authorityStart).IndexOfAny('/', '?', '#');
            if (authorityLength < 0)
            {
                authorityLength = value.Length - authorityStart;
            }

            var authority = value.AsSpan(authorityStart, authorityLength);
            int at = authority.LastIndexOf('@');
            if (at >= 0)
            {
                int colon = authority[..at].IndexOf(':');
                if (colon >= 0 && HasUrlScheme(value, marker))
                {
                    (masks ??= []).Add((authorityStart + colon + 1, authorityStart + at));
                }
            }

            marker = value.IndexOf("://", authorityStart, StringComparison.Ordinal);
        }

        return masks is null ? value : ApplyMasks(value, masks);
    }

    private string MaskSecretSegments(string value)
    {
        if (value.IndexOf('=') < 0 || (value.IndexOf(';') < 0 && !IsPlainNameValuePair(value)))
        {
            return value;
        }

        List<(int Start, int End)>? masks = null;
        int position = 0;
        while (position < value.Length)
        {
            int semicolon = value.IndexOf(';', position);
            int segmentEnd = semicolon < 0 ? value.Length : semicolon;
            int equals = value.AsSpan(position, segmentEnd - position).IndexOf('=');
            if (equals < 0)
            {
                position = segmentEnd + 1;
                continue;
            }

            equals += position;
            int valueStart = equals + 1;
            int valueEnd = segmentEnd;
            int quoteIndex = valueStart;
            while (quoteIndex < segmentEnd && char.IsWhiteSpace(value[quoteIndex]))
            {
                quoteIndex++;
            }

            // A quoted value may contain ';'; it ends at the closing quote, then at the next ';'.
            if (quoteIndex < segmentEnd && (value[quoteIndex] is '\'' or '"'))
            {
                int closingQuote = value.IndexOf(value[quoteIndex], quoteIndex + 1);
                if (closingQuote < 0)
                {
                    valueEnd = value.Length;
                }
                else
                {
                    int nextSemicolon = value.IndexOf(';', closingQuote + 1);
                    valueEnd = nextSemicolon < 0 ? value.Length : nextSemicolon;
                }
            }

            string name = value.AsSpan(position, equals - position).Trim().ToString();
            if (IsSecretKey(name))
            {
                (masks ??= []).Add((valueStart, valueEnd));
            }

            position = valueEnd + 1;
        }

        return masks is null ? value : ApplyMasks(value, masks);
    }

    private static bool IsPlainNameValuePair(string value)
    {
        int equals = value.IndexOf('=');
        if (equals <= 0)
        {
            return false;
        }

        var name = value.AsSpan(0, equals).Trim();
        return name.Length > 0 && name.IndexOfAny("/:?&@#") < 0;
    }

    private static bool HasUrlScheme(string value, int markerIndex)
    {
        int start = markerIndex;
        while (start > 0 && IsSchemeCharacter(value[start - 1]))
        {
            start--;
        }

        while (start < markerIndex && !char.IsAsciiLetter(value[start]))
        {
            start++;
        }

        return start < markerIndex;
    }

    private static bool IsSchemeCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.';

    private static string ApplyMasks(string value, List<(int Start, int End)> masks)
    {
        var builder = new StringBuilder(value.Length);
        int copied = 0;
        foreach (var (start, end) in masks)
        {
            builder.Append(value, copied, start - copied).Append(RedactedValue);
            copied = end;
        }

        return builder.Append(value, copied, value.Length - copied).ToString();
    }

    /// <summary>
    /// Returns a copy of an environment dictionary with each pair passed through <see cref="Redact(string, string)"/>.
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
