namespace Pitstop.AuditlogService;

public class AuditLogWorker : IHostedService, IMessageHandlerCallback
{
    IMessageHandler _messageHandler;
    private string _logPath;

    public AuditLogWorker(IMessageHandler messageHandler, AuditlogWorkerConfig config)
    {
        _messageHandler = messageHandler;
        _logPath = config.LogPath;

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
        var now = DateTime.Now;
        string logMessage = $"{now.ToString("yyyy-MM-dd HH:mm:ss:ffffff")} - {message}{Environment.NewLine}";
        string logFile = Path.Combine(_logPath, $"{now.ToString("yyyy-MM-dd")}-auditlog.txt");
        await File.AppendAllTextAsync(logFile, logMessage);
        Log.Information("{MessageType} - {Body}", messageType, message);
        return true;
    }
}
