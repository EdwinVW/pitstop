namespace Pitstop.WebApp.Commands;

public class RegisterCustomer : Command
{
    public readonly string CustomerId;
    public readonly string Name;
    public readonly string Address;
    public readonly string PostalCode;
    public readonly string City;
    public readonly string TelephoneNumber;
    public readonly string EmailAddress;

    public RegisterCustomer(Guid messageId, string customerId, string name, string address, string postalCode, string city,
        string telephoneNumber, string emailAddress) : base(messageId)
    {
        CustomerId = customerId;
        Name = name;
        Address = address;
        PostalCode = postalCode;
        City = city;
        TelephoneNumber = telephoneNumber;
        EmailAddress = emailAddress;
    }

    /// <summary>
    /// Create the command from the form. The message id and the new customer id are generated here, once per
    /// POST (the WebApp doesn't retry POSTs).
    /// </summary>
    public static RegisterCustomer CreateFrom(CustomerManagementNewViewModel source)
    {
        return new RegisterCustomer(
            Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),
            source.Customer.Name,
            source.Customer.Address,
            source.Customer.PostalCode,
            source.Customer.City,
            source.Customer.TelephoneNumber,
            source.Customer.EmailAddress
        );
    }
}