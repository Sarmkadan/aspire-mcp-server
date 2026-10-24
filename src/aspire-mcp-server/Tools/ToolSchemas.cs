using System.Text.Json;

namespace AspireMcpServer.Tools;

/// <summary>
/// Pre-built JSON Schemas for <see cref="McpToolDescriptor.InputSchema"/> and helpers for reading
/// validated tool arguments.
/// </summary>
public static class ToolSchemas
{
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
    /// <returns>The string value.</returns>
    /// <exception cref="ArgumentException">
    /// The property is missing, <c>null</c>, or not a string. The exception's parameter name is <paramref name="propertyName"/>.
    /// </exception>
    public static string GetRequiredString(JsonElement arguments, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(propertyName);

        if (arguments.ValueKind == JsonValueKind.Object
            && arguments.TryGetProperty(propertyName, out var value)
            && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString()!;
        }

        throw new ArgumentException($"Required string argument '{propertyName}' is missing or not a string.", propertyName);
    }

    /// <summary>
    /// Reads an optional 32-bit integer argument.
    /// </summary>
    /// <param name="arguments">Tool arguments as sent by the client.</param>
    /// <param name="propertyName">Name of the property to read.</param>
    /// <returns>The integer value, or <c>null</c> when the property is absent or <c>null</c>.</returns>
    /// <exception cref="ArgumentException">
    /// The property is present but is not an integer that fits in <see cref="int"/>. The exception's parameter name is <paramref name="propertyName"/>.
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

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        throw new ArgumentException($"Optional argument '{propertyName}' must be a 32-bit integer when provided.", propertyName);
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
