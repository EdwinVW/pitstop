namespace Pitstop.WorkshopManagementAPI.DTOs;

public class VehicleDTO
{
    public string LicenseNumber { get; set; }
    public string Brand { get; set; }
    public string Type { get; set; }
    public string OwnerId { get; set; }

    public static VehicleDTO CreateFrom(Vehicle vehicle)
    {
        return new VehicleDTO
        {
            LicenseNumber = vehicle.Id.Value,
            Brand = vehicle.Brand,
            Type = vehicle.Type,
            OwnerId = vehicle.OwnerId
        };
    }
}