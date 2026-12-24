namespace Pitstop.InvoiceService.Repositories;

public interface IInvoiceRepository
{
    Task RegisterCustomerAsync(Customer customer);
    Task<Customer> GetCustomerAsync(string customerId);
    Task RegisterMaintenanceJobAsync(MaintenanceJob job);
    Task MarkMaintenanceJobAsFinished(string jobId, DateTime startTime, DateTime endTime);
    Task<IEnumerable<MaintenanceJob>> GetMaintenanceJobsToBeInvoicedAsync();

    /// <summary>
    /// Store the invoice (not yet sent) and mark the jobs it covers as invoiced, in one transaction.
    /// </summary>
    Task RegisterInvoiceAsync(Invoice invoice);

    /// <summary>
    /// Invoices that were registered but whose mail hasn't been sent (successfully) yet.
    /// </summary>
    Task<IEnumerable<Invoice>> GetUnsentInvoicesAsync();

    Task MarkInvoiceAsSentAsync(string invoiceId);
}