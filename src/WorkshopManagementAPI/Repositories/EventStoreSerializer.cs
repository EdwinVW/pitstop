namespace Pitstop.WorkshopManagementAPI.Repositories;

/// <summary>
/// (De)serializes events to and from the JSON in the event store. Shared by the repository and the outbox store.
/// </summary>
internal static class EventStoreSerializer
{
    private static readonly JsonSerializerOptions _serializerOptions;

    static EventStoreSerializer()
    {
        _serializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            // Events are classes with public readonly fields that are set through their constructor.
            IncludeFields = true,
            PropertyNameCaseInsensitive = true
        };
        _serializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }

    public static string Serialize(Event eventData)
    {
        // System.Text.Json serializes by the declared type; pass the runtime type so the fields of the
        // concrete event are written too (and not only those of Event).
        return JsonSerializer.Serialize(eventData, eventData.GetType(), _serializerOptions);
    }

    /// <exception cref="InvalidOperationException">The message type is not registered in <see cref="EventTypes"/>.</exception>
    public static Event Deserialize(string messageType, string eventData)
    {
        Type eventType = EventTypes.GetType(messageType);
        return JsonSerializer.Deserialize(eventData, eventType, _serializerOptions) as Event;
    }
}
