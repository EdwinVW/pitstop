namespace Pitstop.WebApp.Configuration;

/// <summary>
/// The locations of the APIs (config-section <c>APIServiceLocations</c>), each as <c>host:port</c>.
/// The property names are the setting names.
/// </summary>
public class ApiServiceLocationsOptions
{
    public const string SECTION_NAME = "APIServiceLocations";

    // host:port without scheme or path: the REST client registration adds 'http://' and '/api'.
    private const string HOST_AND_PORT_PATTERN = @"^[^:/\s]+:\d{1,5}$";
    private const string HOST_AND_PORT_MESSAGE = "The {0} setting must have the format host:port.";

    [Required]
    [RegularExpression(HOST_AND_PORT_PATTERN, ErrorMessage = HOST_AND_PORT_MESSAGE)]
    public string CustomerManagementAPI { get; init; }

    [Required]
    [RegularExpression(HOST_AND_PORT_PATTERN, ErrorMessage = HOST_AND_PORT_MESSAGE)]
    public string VehicleManagementAPI { get; init; }

    [Required]
    [RegularExpression(HOST_AND_PORT_PATTERN, ErrorMessage = HOST_AND_PORT_MESSAGE)]
    public string WorkshopManagementAPI { get; init; }
}
