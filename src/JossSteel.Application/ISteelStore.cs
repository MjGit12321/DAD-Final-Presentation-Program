using JossSteel.Domain;

namespace JossSteel.Application;

public sealed record DashboardSummary(int Projects, int Quotations, int PendingEstimates,
    IReadOnlyList<DashboardQuote> Recent);

public sealed record DashboardQuote(int ProjectId, int Id, string Customer, string Project,
    DateTime CreatedUtc, int RevisionNumber, string Remarks);

public interface ISteelStore
{
    Task InitializeAsync();
    Task<List<Customer>> CustomersAsync();
    Task<List<Project>> ProjectsAsync();
    Task<DashboardSummary> DashboardAsync(bool includeAllQuotations = false);
    Task<int> AddCustomerAsync(Customer customer);
    Task UpdateCustomerAsync(Customer expected, Customer replacement);
    Task DeleteCustomerAsync(Customer expected);
    Task<int> AddProjectAsync(Project project);
    Task<List<Material>> MaterialsAsync();
    Task SetPriceAsync(int id, long price, bool? isSixMetreStock = null);
    Task<int> AddMaterialAsync(Material material);
    Task<int> AddMaterialInCategoryAsync(string categoryInput, Material material);
    Task<bool> ProjectExistsAsync(int projectId);
    Task<Estimate> SaveEstimateAsync(int projectId, Func<IReadOnlyList<Material>, Estimate> prepare);
    Task<Estimate> SaveDraftAsync(int projectId, int? draftId, int expectedVersion, string json, DateTime updatedUtc);
    Task<Quotation> SaveReviewedQuotationAsync(int projectId, int? quoteId, int expectedQuoteVersion,
        int? draftId, int expectedDraftVersion, long discountCents, string reason, DateTime createdUtc,
        Func<IReadOnlyList<Material>, Estimate> prepare);
    Task<List<Estimate>> EstimatesAsync(int projectId);
    Task<List<Quotation>> QuotationsAsync(int projectId);
    Task<Quotation> SaveQuotationAsync(int projectId, int estimateId, Func<Estimate, Quotation> prepare);
    Task ReviseQuotationAsync(int quotationId, Func<Quotation, QuotationRevision> prepare);
    Task SaveQuotationRemarksAsync(int quotationId, int expectedRevision, string expectedRemarks, string remarks);
}

public interface ISampleWorkspace
{
    Task PopulateAsync();
}
