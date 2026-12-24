namespace Pitstop.WorkshopManagementAPI.Repositories;

/// <summary>
/// (De)serializes events to and from the JSON in the event store. Shared by the repository and the outbox store.
/// </summary>
internal static class EventStoreSerializer
{
    private static readonly JsonSerializerSettings _serializerSettings;

    static EventStoreSerializer()
    {
        _serializerSettings = new JsonSerializerSettings();
        _serializerSettings.Formatting = Formatting.Indented;
        _serializerSettings.Converters.Add(new StringEnumConverter
        {
            NamingStrategy = new CamelCaseNamingStrategy()
        });
    }

    public static string Serialize(Event eventData)
    {
        return JsonConvert.SerializeObject(eventData, _serializerSettings);
    }

    /// <exception cref="InvalidOperationException">The message type is not registered in <see cref="EventTypes"/>.</exception>
    public static Event Deserialize(string messageType, string eventData)
    {
        Type eventType = EventTypes.GetType(messageType);
        JObject obj = JsonConvert.DeserializeObject<JObject>(eventData, _serializerSettings);
        return obj.ToObject(eventType) as Event;
    }
}
