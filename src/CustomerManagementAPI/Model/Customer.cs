namespace Pitstop.CustomerManagementAPI.Model;

public class Customer
{
    public string CustomerId { get; set; }
    public string Name { get; set; }
    public string Address { get; set; }
    public string PostalCode { get; set; }
    public string City { get; set; }
    public string TelephoneNumber { get; set; }
    public string EmailAddress { get; set; }

    /// <summary>
    /// The loyalty level (1-3) for this customer. It is only exposed when the <c>Features:LoyaltyLevel</c>
    /// setting is on: that switch is what distinguishes "v2" in the k8s canary demo.
    /// </summary>
    public int CalculateLoyaltyLevel()
    {
        switch (City?.ToLowerInvariant())
        {
            case "amsterdam":
                return 3;
            case "den haag":
                return 2;
            default:
                return 1;
        }
    }

    public static Customer CreateFrom(RegisterCustomer command)
    {
        return new Customer
        {
            CustomerId = command.CustomerId,
            Name = command.Name,
            Address = command.Address,
            PostalCode = command.PostalCode,
            City = command.City,
            TelephoneNumber = command.TelephoneNumber,
            EmailAddress = command.EmailAddress
        };
    }
}