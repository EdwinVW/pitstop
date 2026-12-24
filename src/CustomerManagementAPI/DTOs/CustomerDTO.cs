using System.Text.Json.Serialization;

namespace Pitstop.CustomerManagementAPI.DTOs;

public class CustomerDTO
{
    public string CustomerId { get; set; }
    public string Name { get; set; }
    public string Address { get; set; }
    public string PostalCode { get; set; }
    public string City { get; set; }
    public string TelephoneNumber { get; set; }
    public string EmailAddress { get; set; }

    // Left out of the JSON when the feature is off, so the response is the same as before the feature existed.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LoyaltyLevel { get; set; }

    public static CustomerDTO CreateFrom(Customer customer, bool includeLoyaltyLevel)
    {
        return new CustomerDTO
        {
            CustomerId = customer.CustomerId,
            Name = customer.Name,
            Address = customer.Address,
            PostalCode = customer.PostalCode,
            City = customer.City,
            TelephoneNumber = customer.TelephoneNumber,
            EmailAddress = customer.EmailAddress,
            LoyaltyLevel = includeLoyaltyLevel ? customer.CalculateLoyaltyLevel() : null
        };
    }
}
