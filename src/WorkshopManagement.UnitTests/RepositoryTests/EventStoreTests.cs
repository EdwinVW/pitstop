namespace Pitstop.WorkshopManagement.UnitTests.RepositoryTests;

/// <summary>
/// The event type registry and the event store serialization. The database part of the event store (SQL, concurrency
/// handling, outbox query) needs a PostgreSQL server and is not covered by unit tests.
/// </summary>
[TestClass]
public class EventStoreTests
{
    [TestMethod]
    public void Every_Event_Type_Should_Be_Registered()
    {
        // arrange
        var eventTypes = typeof(WorkshopPlanningCreated).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Event)) && !t.IsAbstract)
            .ToList();

        // assert
        Assert.IsNotEmpty(eventTypes);
        foreach (Type eventType in eventTypes)
        {
            Assert.AreEqual(eventType, EventTypes.GetType(eventType.Name), $"{eventType.Name} is not registered.");
        }
        Assert.HasCount(eventTypes.Count, EventTypes.MessageTypes);
    }

    [TestMethod]
    public void Unknown_Event_Type_Should_Throw_With_The_Type_Name()
    {
        // act
        var ex = Assert.ThrowsExactly<InvalidOperationException>(() => EventTypes.GetType("MaintenanceJobCancelled"));

        // assert
        StringAssert.Contains(ex.Message, "MaintenanceJobCancelled");
    }

    [TestMethod]
    public void Stored_Events_Should_Deserialize_To_Their_Own_Type()
    {
        // arrange
        Guid jobId = Guid.NewGuid();
        var events = new Event[]
        {
            new WorkshopPlanningCreatedEventBuilder().WithDate(DateTime.Today).Build(),
            new MaintenanceJobPlannedEventBuilder().WithJobId(jobId).Build(),
            new MaintenanceJobFinishedEventBuilder().WithJobId(jobId).Build()
        };

        foreach (Event e in events)
        {
            // act
            Event result = EventStoreSerializer.Deserialize(e.MessageType, EventStoreSerializer.Serialize(e));

            // assert
            Assert.IsInstanceOfType(result, e.GetType());
            Assert.AreEqual(e.MessageId, result.MessageId);
            Assert.AreEqual(e.MessageType, result.MessageType);
        }
    }

    [TestMethod]
    public void Outbox_Key_Should_Round_Trip()
    {
        // act
        string key = PostgresWorkshopPlanningOutboxStore.CreateKey("2026-12-22", 12);
        (string aggregateId, int version) = PostgresWorkshopPlanningOutboxStore.ParseKey(key);

        // assert
        Assert.AreEqual("2026-12-22/12", key);
        Assert.AreEqual("2026-12-22", aggregateId);
        Assert.AreEqual(12, version);
    }
}
