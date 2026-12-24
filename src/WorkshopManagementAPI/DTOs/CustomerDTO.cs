namespace Pitstop.WorkshopManagementAPI.DTOs;

public class CustomerDTO
{
    public string CustomerId { get; set; }
    public string Name { get; set; }
    public string TelephoneNumber { get; set; }

    public static CustomerDTO CreateFrom(Customer customer)
    {
        return new CustomerDTO
        {
            CustomerId = customer.Id,
            Name = customer.Name,
            TelephoneNumber = customer.TelephoneNumber
        };
    }
}