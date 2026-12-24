namespace Pitstop.VehicleManagementAPI.Model;

public class Vehicle
{
    public string LicenseNumber { get; set; }
    public string Brand { get; set; }
    public string Type { get; set; }
    public string OwnerId { get; set; }

    public static Vehicle CreateFrom(RegisterVehicle command)
    {
        return new Vehicle
        {
            LicenseNumber = command.LicenseNumber,
            Brand = command.Brand,
            Type = command.Type,
            OwnerId = command.OwnerId
        };
    }
}