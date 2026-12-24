namespace Pitstop.CustomerManagementAPI.Model;

/// <summary>
/// Feature switches, read from the <c>Features</c> configuration section.
/// </summary>
public class FeatureSettings
{
    public const string SECTION_NAME = "Features";

    /// <summary>
    /// Expose the customer's loyalty level. Off by default; the "v2" deployment in the k8s canary demo
    /// switches it on (environment variable <c>Features__LoyaltyLevel=true</c>).
    /// </summary>
    public bool LoyaltyLevel { get; set; }
}
