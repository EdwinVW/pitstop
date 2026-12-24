namespace Pitstop.WebApp.Commands;

public class RegisterVehicle : Command
{
    public readonly string LicenseNumber;
    public readonly string Brand;
    public readonly string Type;
    public readonly string OwnerId;

    public RegisterVehicle(Guid messageId, string licenseNumber, string brand, string type, string ownerId) :
        base(messageId)
    {
        LicenseNumber = licenseNumber;
        Brand = brand;
        Type = type;
        OwnerId = ownerId;
    }

    public static RegisterVehicle CreateFrom(VehicleManagementNewViewModel source)
    {
        return new RegisterVehicle(
            Guid.NewGuid(),
            source.Vehicle.LicenseNumber,
            source.Vehicle.Brand,
            source.Vehicle.Type,
            source.SelectedCustomerId
        );
    }
}