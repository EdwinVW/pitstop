namespace Pitstop.AuditlogService;

public class AuditlogWorkerConfig
{
    public string LogPath { get; init; }

    /// <summary>
    /// Create the config from the configured audit log path (setting <c>Auditlog:path</c>).
    /// </summary>
    /// <remarks>
    /// A relative path is resolved against the temp folder of the OS (<see cref="Path.GetTempPath"/>), so one
    /// setting (e.g. <c>pitstop/auditlog</c>) works on Windows, macOS and Linux. An absolute path is used as-is.
    /// A relative path is deliberately not resolved against the working directory: with <c>dotnet run</c> that
    /// is the project folder, and audit files would end up in the source tree.
    /// </remarks>
    public static AuditlogWorkerConfig CreateFrom(string configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new InvalidOperationException("Setting 'Auditlog:path' is missing or empty.");
        }

        string logPath = Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(Path.GetTempPath(), configuredPath);

        return new AuditlogWorkerConfig { LogPath = Path.GetFullPath(logPath) };
    }
}
