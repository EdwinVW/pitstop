namespace Pitstop.NotificationService.Configuration;

/// <summary>
/// The SMTP settings (config-section <c>Email</c>). The property names are the setting names.
/// </summary>
public class EmailOptions
{
    public const string SECTION_NAME = "Email";

    [Required]
    public string Host { get; init; }

    [Range(1, 65535)]
    public int Port { get; init; }

    // User and password are optional: an SMTP server without authentication is valid.
    public string User { get; init; }

    public string Pwd { get; init; }
}
