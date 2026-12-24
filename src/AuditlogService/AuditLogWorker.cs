namespace Pitstop.AuditlogService;

public class AuditLogWorker : IHostedService, IMessageHandlerCallback
{
    private readonly IMessageHandler _messageHandler;
    private readonly string _logPath;
    private readonly TimeProvider _timeProvider;

    public AuditLogWorker(IMessageHandler messageHandler, AuditlogWorkerConfig config, TimeProvider timeProvider)
    {
        _messageHandler = messageHandler;
        _logPath = config.LogPath;
        _timeProvider = timeProvider;

        if (!Directory.Exists(_logPath))
        {
            Directory.CreateDirectory(_logPath);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return _messageHandler.StartAsync(this, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return _messageHandler.StopAsync(cancellationToken);
    }

    public async Task<bool> HandleMessageAsync(string messageType, string message)
    {
        // Local time: the file per day follows the calendar day of the environment the service runs in.
        DateTime now = _timeProvider.GetLocalNow().DateTime;
        // The type comes from the MessageType header: it is what the consumers act on, and it is there
        // even when the content isn't valid JSON.
        string logMessage = $"{now.ToString("yyyy-MM-dd HH:mm:ss:ffffff", CultureInfo.InvariantCulture)} - " +
            $"MessageType: {messageType}, Content: {message}{Environment.NewLine}";
        string logFile = Path.Combine(_logPath, $"{now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-auditlog.txt");
        await File.AppendAllTextAsync(logFile, logMessage);

        // The full message (with personal data) only goes to the audit log file. Seq gets type and id only.
        Log.Information("Audit logged {MessageType} message with id {MessageId}.", messageType, GetMessageId(message));

        // When writing the file fails, the exception makes the message-handler move the message to the
        // dead-letter queue, so no audit entry is lost.
        return true;
    }

    private static string GetMessageId(string message)
    {
        try
        {
            return MessageSerializer.GetMessageId(MessageSerializer.Deserialize(message)) ?? "[unknown]";
        }
        catch (Exception)
        {
            // Logging must not fail on a message that isn't valid JSON; the audit file has the raw message.
            return "[unknown]";
        }
    }
}
