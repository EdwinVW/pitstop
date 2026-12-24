namespace Pitstop.Infrastructure.Messaging;

/// <summary>
/// Serializer used for all messages.
/// </summary>
public static class MessageSerializer
{
    private static readonly JsonSerializerOptions _serializerOptions;

    /// <summary>
    /// Constructor.
    /// </summary>
    static MessageSerializer()
    {
        _serializerOptions = new JsonSerializerOptions
        {
            // Messages are classes with public readonly fields that are set through their constructor.
            // Without IncludeFields they would be serialized as {} and couldn't be deserialized.
            IncludeFields = true,
            // Property names are written in PascalCase (the default), but read in any casing, so a
            // message written by another serializer (or by hand, e.g. when replaying) is still read.
            PropertyNameCaseInsensitive = true
        };
        _serializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }

    /// <summary>
    /// Serialize an object to a JSON string.
    /// </summary>
    /// <param name="value">The value to serialize. Serialized by its runtime type (also when it is a <see cref="JsonNode"/>).</param>
    public static string Serialize(object value)
    {
        return JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object), _serializerOptions);
    }

    /// <summary>
    /// Deserialize JSON to a JSON node, e.g. to read a single property or to decide which type to deserialize to.
    /// </summary>
    /// <param name="value">The JSON data to deserialize.</param>
    /// <exception cref="JsonException">The value isn't valid JSON.</exception>
    public static JsonNode Deserialize(string value)
    {
        return JsonNode.Parse(value);
    }

    /// <summary>
    /// Deserialize JSON to a message of type <typeparamref name="T"/>.
    /// </summary>
    /// <param name="value">The JSON data to deserialize.</param>
    /// <exception cref="JsonException">The value isn't valid JSON or doesn't match <typeparamref name="T"/>.</exception>
    public static T Deserialize<T>(string value)
    {
        return JsonSerializer.Deserialize<T>(value, _serializerOptions);
    }

    /// <summary>
    /// Deserialize a JSON node (from <see cref="Deserialize(string)"/>) to a message of type <typeparamref name="T"/>.
    /// </summary>
    /// <param name="node">The JSON node to deserialize.</param>
    /// <exception cref="JsonException">The node doesn't match <typeparamref name="T"/>.</exception>
    public static T Deserialize<T>(JsonNode node)
    {
        return node.Deserialize<T>(_serializerOptions);
    }

    /// <summary>
    /// The MessageId of a message, or null when the JSON isn't an object or has no MessageId.
    /// </summary>
    /// <param name="node">The JSON node of the message.</param>
    public static string GetMessageId(JsonNode node)
    {
        return node is JsonObject obj && obj.TryGetPropertyValue(nameof(Message.MessageId), out JsonNode id)
            ? id?.ToString()
            : null;
    }
}
