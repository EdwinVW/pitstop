namespace Pitstop.WebApp.ViewModels;

public class VehicleManagementNewViewModel
{
    public Vehicle Vehicle { get; set; }
    public IEnumerable<SelectListItem> Customers { get; set; }
    [Required(ErrorMessage = "Owner is required")]
    public string SelectedCustomerId { get; set; }

    /// <summary>
    /// The reason the API rejected the registration (shown above the form).
    /// </summary>
    public string Error { get; set; }
}