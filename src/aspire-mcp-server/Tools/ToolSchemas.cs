using System.Text.Json;

namespace AspireMcpServer.Tools;

/// <summary>
/// Pre-built JSON Schemas for <see cref="McpToolDescriptor.InputSchema"/> and helpers for reading
/// validated tool arguments.
/// </summary>
public static class ToolSchemas
{
    /// <summary>
    /// Maximum length, in UTF-16 code units, of a string argument read by <see cref="GetRequiredString"/>.
    /// </summary>
    public const int MaxStringArgumentLength = 256;

    /// <summary>
    /// Schema for tools that take no arguments.
    /// </summary>
    public static readonly JsonElement Empty = Parse("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Schema for tools that address one resource by its AppHost name.
    /// </summary>
    public static readonly JsonElement ResourceName = Parse("""
        {
          "type": "object",
          "properties": {
            "resourceName": {
              "type": "string",
              "minLength": 1,
              "maxLength": 256,
              "description": "Resource name as declared in the AppHost"
            }
          },
          "required": ["resourceName"],
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Schema for tools that read the logs of one resource, with an optional line limit.
    /// </summary>
    public static readonly JsonElement ResourceLogs = Parse("""
        {
          "type": "object",
          "properties": {
            "resourceName": {
              "type": "string",
              "minLength": 1,
              "maxLength": 256,
              "description": "Resource name as declared in the AppHost"
            },
            "maxLines": {
              "type": "integer",
              "minimum": 1,
              "description": "Maximum number of most recent log lines to return"
            }
          },
          "required": ["resourceName"],
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Reads a required string argument.
    /// </summary>
    /// <param name="arguments">Tool arguments as sent by the client.</param>
    /// <param name="propertyName">Name of the property to read.</param>
    /// <returns>The string value exactly as sent; it is not trimmed.</returns>
    /// <exception cref="ArgumentException">
    /// The property is missing, <c>null</c>, or not a string; is empty or whitespace only; is longer than
    /// <see cref="MaxStringArgumentLength"/> characters; or contains a control character. The exception's parameter name
    /// is <paramref name="propertyName"/>. The message never includes the argument value.
    /// </exception>
    public static string GetRequiredString(JsonElement arguments, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);

        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException($"Required string argument '{propertyName}' is missing or not a string.", propertyName);
        }

        var result = value.GetString()!;

        if (string.IsNullOrWhiteSpace(result))
        {
            throw new ArgumentException($"Argument '{propertyName}' must not be empty or whitespace.", propertyName);
        }

        if (result.Length > MaxStringArgumentLength)
        {
            throw new ArgumentException(
                $"Argument '{propertyName}' must be at most {MaxStringArgumentLength} characters (got {result.Length}).",
                propertyName);
        }

        if (result.Any(char.IsControl))
        {
            throw new ArgumentException($"Argument '{propertyName}' must not contain control characters.", propertyName);
        }

        return result;
    }

    /// <summary>
    /// Reads an optional 32-bit integer argument.
    /// </summary>
    /// <param name="arguments">Tool arguments as sent by the client.</param>
    /// <param name="propertyName">Name of the property to read.</param>
    /// <returns>
    /// The integer value, or <c>null</c> when the property is absent or <c>null</c>, or when <paramref name="arguments"/>
    /// is not a JSON object. Numbers written with a zero fractional part or an exponent, such as <c>100.0</c> or <c>1e2</c>,
    /// are accepted.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// The property is present but is not a JSON number (the message names the received JSON kind, never the value); is a
    /// number with a non-zero fractional part (the message says "whole number"); or is a whole number outside the
    /// <see cref="int"/> range or too large to represent (the message says "32-bit integer"). The exception's parameter
    /// name is <paramref name="propertyName"/>.
    /// </exception>
    public static int? GetOptionalInt32(JsonElement arguments, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);

        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty(propertyName, out var value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number)
        {
            throw new ArgumentException(
                $"Optional argument '{propertyName}' must be an integer when provided (got {value.ValueKind}).",
                propertyName);
        }

        if (value.TryGetInt32(out var number))
        {
            return number;
        }

        // Not a plain int32 literal: "100.0" or "1e2" are still whole numbers. TryGetDecimal is culture-invariant
        // and fails for magnitudes it cannot represent, which are reported as out of range.
        if (!value.TryGetDecimal(out var decimalValue))
        {
            throw new ArgumentException($"Optional argument '{propertyName}' must fit in a 32-bit integer.", propertyName);
        }

        if (decimalValue != decimal.Truncate(decimalValue))
        {
            throw new ArgumentException($"Optional argument '{propertyName}' must be a whole number (got a fractional value).", propertyName);
        }

        if (decimalValue < int.MinValue || decimalValue > int.MaxValue)
        {
            throw new ArgumentException($"Optional argument '{propertyName}' must fit in a 32-bit integer.", propertyName);
        }

        return (int)decimalValue;
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
