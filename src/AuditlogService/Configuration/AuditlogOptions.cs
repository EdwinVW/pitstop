namespace Pitstop.AuditlogService.Configuration;

/// <summary>
/// The audit log settings (config-section <c>Auditlog</c>).
/// </summary>
public class AuditlogOptions
{
    public const string SECTION_NAME = "Auditlog";

    /// <summary>
    /// The folder of the audit log files (setting <c>Auditlog:path</c>). <see cref="AuditlogWorkerConfig.CreateFrom"/>
    /// resolves a relative path.
    /// </summary>
    [Required]
    public string Path { get; init; }
}
