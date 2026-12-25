namespace Pitstop.WorkshopManagementAPI.Repositories;

using Pitstop.Infrastructure.Messaging.Outbox;
using Pitstop.WorkshopManagementAPI.Repositories.Model;

/// <summary>
/// Outbox on the event store: an event with <c>Published = false</c> is stored but not published yet.
/// <see cref="PostgresWorkshopPlanningEventSourceRepository"/> stores new events that way, in the same transaction
/// as the aggregate.
/// </summary>
public class PostgresWorkshopPlanningOutboxStore : IOutboxStore
{
    private readonly string _connectionString;

    public PostgresWorkshopPlanningOutboxStore(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<PendingOutboxMessage>> GetPendingAsync(int maxCount,
        CancellationToken cancellationToken)
    {
        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);

        // Timestamp gives the order across aggregates; Version keeps the order within an aggregate when two
        // events have the same timestamp. The partial index IX_WorkshopPlanningEvent_Unpublished covers this.
        var events = await conn.QueryAsync<AggregateEvent>(new CommandDefinition(
            @"select Id, Version, Timestamp, MessageType, EventData
              from WorkshopPlanningEvent
              where Published = false
              order by Timestamp, Id, Version
              limit @MaxCount;",
            new { MaxCount = maxCount },
            cancellationToken: cancellationToken));

        return events
            .Select(e => new PendingOutboxMessage(
                CreateKey(e.Id, e.Version),
                e.MessageType,
                EventStoreSerializer.Deserialize(e.MessageType, e.EventData)))
            .ToList();
    }

    public async Task MarkPublishedAsync(PendingOutboxMessage message, CancellationToken cancellationToken)
    {
        (string id, int version) = ParseKey(message.Key);

        using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await conn.ExecuteAsync(new CommandDefinition(
            "update WorkshopPlanningEvent set Published = true where Id = @Id and Version = @Version;",
            new { Id = id, Version = version },
            cancellationToken: cancellationToken));
    }

    // The key is '<aggregate id>/<version>', e.g. '2026-12-22/3': the primary key of the event.
    internal static string CreateKey(string aggregateId, int version)
    {
        return $"{aggregateId}/{version.ToString(CultureInfo.InvariantCulture)}";
    }

    internal static (string AggregateId, int Version) ParseKey(string key)
    {
        int separator = key.LastIndexOf('/');
        return (key[..separator], int.Parse(key[(separator + 1)..], CultureInfo.InvariantCulture));
    }
}
