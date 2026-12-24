namespace Pitstop.WorkshopManagementAPI.Events;

/// <summary>
/// The event types that are stored in the event store, by message type.
/// </summary>
/// <remarks>
/// An explicit list instead of resolving the type by name (<c>Type.GetType</c>): renaming or moving an event class
/// doesn't break reading the stored events, and a stored message type that maps to a new class (upcasting) is
/// one line here.
/// </remarks>
public static class EventTypes
{
    private static readonly Dictionary<string, Type> _types = new()
    {
        ["WorkshopPlanningCreated"] = typeof(WorkshopPlanningCreated),
        ["MaintenanceJobPlanned"] = typeof(MaintenanceJobPlanned),
        ["MaintenanceJobFinished"] = typeof(MaintenanceJobFinished)
    };

    public static IReadOnlyCollection<string> MessageTypes => _types.Keys;

    /// <summary>
    /// Get the event type for a stored message type.
    /// </summary>
    /// <exception cref="InvalidOperationException">The message type is not registered.</exception>
    public static Type GetType(string messageType)
    {
        if (!_types.TryGetValue(messageType, out Type type))
        {
            throw new InvalidOperationException(
                $"Unknown event type '{messageType}' in the event store. Register it in {nameof(EventTypes)}.");
        }
        return type;
    }
}
