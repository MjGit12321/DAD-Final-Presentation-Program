using JossSteel.Domain;

namespace JossSteel.Desktop.ViewModels;

public partial class ProjectsViewModel
{
    public int SelectedCustomerProjectCount => SelectedCustomer is { } customer
        ? allProjects.Count(p => p.CustomerId == customer.Value.Id) : 0;

    internal Task UpdateCustomerAsync(Customer expected) => workspace.RunAsync(async () =>
    {
        var projectId = SelectedProject?.Value.Id;
        await workspace.Service.UpdateCustomerAsync(expected, CustomerName, CustomerPhoneNumber, CustomerEmail);
        await ReloadAsync(customerId: expected.Id, projectId: projectId);
        await workspace.LoadProjectRecordsAsync();
        workspace.Status = "Customer details updated.";
        CustomerSaved?.Invoke(this, EventArgs.Empty);
    });

    internal async Task<bool> DeleteCustomerAsync(Customer expected)
    {
        var deleted = false;
        await workspace.RunAsync(async () =>
        {
            await workspace.Service.DeleteCustomerAsync(expected);
            await ReloadAsync();
            workspace.Status = "Customer deleted.";
            deleted = true;
        });
        return deleted;
    }

    internal static Customer CopyCustomer(Customer customer) => new()
    {
        Id = customer.Id, Name = customer.Name, PhoneNumber = customer.PhoneNumber, Email = customer.Email
    };
}
