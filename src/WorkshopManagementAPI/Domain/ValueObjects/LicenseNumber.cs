namespace Pitstop.WorkshopManagementAPI.Domain.ValueObjects;

public class LicenseNumber : ValueObject
{
    private const string NUMBER_PATTERN = @"^((\d{1,3}|[a-z]{1,3})-){2}(\d{1,3}|[a-z]{1,3})$";

    public string Value { get; private set; }

    public static LicenseNumber Create(string value)
    {
        if (!Regex.IsMatch(value, NUMBER_PATTERN, RegexOptions.IgnoreCase))
        {
            throw new InvalidValueException($"The specified license-number '{value}' is not in the correct format.");
        }
        // The format check is case-insensitive, so the value is normalized to upper case.
        // That way 'ab-12-cd' and 'AB-12-CD' are the same license number (value-object equality).
        return new LicenseNumber { Value = value.ToUpperInvariant() };
    }

    protected override IEnumerable<object> GetAtomicValues()
    {
        yield return Value;
    }

    public static implicit operator string(LicenseNumber licenseNumber) => licenseNumber.Value;
}