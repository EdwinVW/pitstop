namespace Pitstop.WebApp.ViewModels;

public class CustomerManagementNewViewModel
{
    public Customer Customer { get; set; }

    /// <summary>
    /// The reason the API rejected the registration (shown above the form).
    /// </summary>
    public string Error { get; set; }
}