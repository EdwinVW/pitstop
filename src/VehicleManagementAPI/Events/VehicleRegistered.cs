namespace Pitstop.VehicleManagementAPI.Events;

public class VehicleRegistered : Event
{
    public readonly string LicenseNumber;
    public readonly string Brand;
    public readonly string Type;
    public readonly string OwnerId;

    public VehicleRegistered(Guid messageId, string licenseNumber, string brand, string type, string ownerId) :
        base(messageId)
    {
        LicenseNumber = licenseNumber;
        Brand = brand;
        Type = type;
        OwnerId = ownerId;
    }

    /// <summary>
    /// Create the event from the registered (stored) vehicle, so it carries the normalized license number.
    /// </summary>
    public static VehicleRegistered CreateFrom(Vehicle vehicle)
    {
        return new VehicleRegistered(
            Guid.NewGuid(),
            vehicle.LicenseNumber,
            vehicle.Brand,
            vehicle.Type,
            vehicle.OwnerId
        );
    }
}