using System.Globalization;

namespace Pitstop.CustomerManagementAPI.DataAccess;

/// <summary>
/// Outbox store on the <see cref="OutboxMessage"/> table. A published message is deleted, so the table only holds
/// messages that still have to be published.
/// </summary>
public class EfOutboxStore : IOutboxStore
{
    private readonly CustomerManagementDBContext _dbContext;

    public EfOutboxStore(CustomerManagementDBContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<PendingOutboxMessage>> GetPendingAsync(int maxCount,
        CancellationToken cancellationToken)
    {
        List<OutboxMessage> messages = await _dbContext.OutboxMessages
            .AsNoTracking()
            .OrderBy(m => m.Sequence)
            .Take(maxCount)
            .ToListAsync(cancellationToken);

        // The stored JSON is published as a JsonNode: the publisher serializes it again with the same
        // serializer, and the node keeps the values as stored, so the published message equals the stored one.
        return messages
            .Select(m => new PendingOutboxMessage(
                m.Sequence.ToString(CultureInfo.InvariantCulture),
                m.MessageType,
                MessageSerializer.Deserialize(m.Data)))
            .ToList();
    }

    public async Task MarkPublishedAsync(PendingOutboxMessage message, CancellationToken cancellationToken)
    {
        long sequence = long.Parse(message.Key, CultureInfo.InvariantCulture);
        await _dbContext.OutboxMessages
            .Where(m => m.Sequence == sequence)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
