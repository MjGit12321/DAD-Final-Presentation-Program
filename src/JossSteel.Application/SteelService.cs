using JossSteel.Domain;

namespace JossSteel.Application;

public sealed class SteelService(ISteelStore store, EstimateCalculator calculator, ISteelRules rules, TimeProvider clock)
{
    public Estimate PreviewPanelDraft(EstimateInput input, IReadOnlyList<Material> catalog) => calculator.CalculatePanelDraft(input, catalog);
    public Task InitializeAsync() => store.InitializeAsync();
    public Task<List<Customer>> CustomersAsync() => store.CustomersAsync();
    public Task<List<Project>> ProjectsAsync() => store.ProjectsAsync();
    public Task<DashboardSummary> DashboardAsync(bool includeAllQuotations = false) => store.DashboardAsync(includeAllQuotations);
    public Task<List<Material>> MaterialsAsync() => store.MaterialsAsync();
    public Task<List<Estimate>> EstimatesAsync(int projectId) => store.EstimatesAsync(projectId);
    public Task<List<Quotation>> QuotationsAsync(int projectId) => store.QuotationsAsync(projectId);
    public Task SaveQuotationRemarksAsync(int quotationId, int expectedRevision, string expectedRemarks, string remarks)
    {
        remarks = remarks.Trim();
        if (!QuotationStatuses.Options.Contains(remarks))
            throw new BusinessRuleException("Select a quotation status: Awaiting feedback, Approved, For revision, or Revised.");
        return store.SaveQuotationRemarksAsync(quotationId, expectedRevision, expectedRemarks, remarks);
    }
    public IReadOnlyList<MaterialRequirement> MaterialRequirements(decimal height, decimal width) =>
        calculator.MaterialRequirements(height, width);
    public Estimate PreviewEstimateDraft(EstimateInput input, IReadOnlyList<Material> catalog) =>
        calculator.Calculate(input, catalog);

    public Task<int> AddCustomerAsync(string name, string phoneNumber = "", string email = "") =>
        store.AddCustomerAsync(ValidateCustomer(name, phoneNumber, email));

    public Task UpdateCustomerAsync(Customer expected, string name, string phoneNumber, string email) =>
        store.UpdateCustomerAsync(expected, ValidateCustomer(name, phoneNumber, email));

    public Task DeleteCustomerAsync(Customer expected) => store.DeleteCustomerAsync(expected);

    private static Customer ValidateCustomer(string name, string phoneNumber, string email)
    {
        phoneNumber = Required(phoneNumber, "Phone number", 40);
        email = email.Trim();
        if (phoneNumber.Length > 40 || (phoneNumber.Length > 0 &&
            (!phoneNumber.Any(char.IsDigit) || phoneNumber.Any(c => !char.IsDigit(c) && c is not ('+' or '-' or ' ' or '(' or ')')))))
            throw new BusinessRuleException("Enter a valid phone number using digits, spaces, +, -, or parentheses (up to 40 characters).");
        if (email.Length > 254 || (email.Length > 0 &&
            (!System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email ||
             !string.IsNullOrEmpty(address.DisplayName))))
            throw new BusinessRuleException("Enter a valid email address (up to 254 characters).");
        return new Customer
        {
            Name = Required(name, "Customer name", 120), PhoneNumber = phoneNumber, Email = email
        };
    }

    public Task<int> AddProjectAsync(int customerId, string name, string address = "", string company = "")
    {
        address = address.Trim();
        company = company.Trim();
        if (address.Length > 250)
            throw new BusinessRuleException("Project address must contain at most 250 characters.");
        if (company.Length > 120)
            throw new BusinessRuleException("Company must contain at most 120 characters.");
        return store.AddProjectAsync(new Project
        {
            CustomerId = customerId, Name = Required(name, "Project name", 120), Address = address, Company = company
        });
    }

    public Task SetPriceAsync(int id, decimal price, bool? isSixMetreStock = null) =>
        store.SetPriceAsync(id, Money.FromPesos(price, "Unit price"), isSixMetreStock);

    public Task<int> AddMaterialAsync(string code, string name, string unit, decimal price) =>
        store.AddMaterialAsync(new Material
        {
            Code = Required(code, "Material code", 24).ToUpperInvariant(), Name = Required(name, "Material name", 100),
            Unit = Required(unit, "Unit", 20), UnitPriceCents = Money.FromPesos(price, "Unit price")
        });

    public Task<int> AddMaterialInCategoryAsync(string category, string name, string unit, decimal price, bool isSixMetreStock = false)
    {
        if (isSixMetreStock && unit.Trim() != "pc")
            throw new BusinessRuleException("Six-metre stock must be priced per piece (pc).");
        return store.AddMaterialInCategoryAsync(category, new Material
        {
            Name = Required(name, "Material name", 100), Unit = Required(unit, "Unit", 20),
            UnitPriceCents = Money.FromPesos(price, "Unit price"), IsSixMetreStock = isSixMetreStock
        });
    }

    public async Task<Estimate> PreviewEstimateAsync(EstimateInput input)
    {
        if (!await store.ProjectExistsAsync(input.ProjectId))
            throw new BusinessRuleException("Select an existing project.");
        return calculator.Calculate(input, await store.MaterialsAsync());
    }

    public Task<Estimate> SaveEstimateAsync(EstimateInput input, Estimate reviewed) =>
        store.SaveEstimateAsync(input.ProjectId, catalog =>
        {
            var estimate = RecalculateReviewed(input, reviewed, catalog);
            estimate.CreatedUtc = clock.GetUtcNow().UtcDateTime;
            return estimate;
        });

    private Estimate RecalculateReviewed(EstimateInput input, Estimate reviewed, IReadOnlyList<Material> catalog)
    {
            var estimate = calculator.Calculate(input, catalog);
            if (reviewed.ProjectId != input.ProjectId || reviewed.HeightMetres != input.Height ||
                reviewed.WidthMetres != input.Width || reviewed.LaborCents != estimate.LaborCents ||
                reviewed.ExpensesCents != estimate.ExpensesCents || reviewed.MarkupPercent != input.MarkupPercent ||
                reviewed.RuleSet != estimate.RuleSet || reviewed.PanelCount != estimate.PanelCount || reviewed.PanelsJson != estimate.PanelsJson ||
                reviewed.SlatCount != estimate.SlatCount || reviewed.CoverSlatCount != estimate.CoverSlatCount ||
                reviewed.SidePlateInches != estimate.SidePlateInches || reviewed.SideGuideLengthFeet != estimate.SideGuideLengthFeet ||
                reviewed.SpringCount != estimate.SpringCount || reviewed.ExcludedMaterialCodesJson != estimate.ExcludedMaterialCodesJson ||
                reviewed.SlatThicknessMillimetres != estimate.SlatThicknessMillimetres || reviewed.SlatsColored != estimate.SlatsColored ||
                reviewed.SlatColor != estimate.SlatColor ||
                reviewed.TotalCents != estimate.TotalCents ||
                !reviewed.Lines.Select(LineValues).SequenceEqual(estimate.Lines.Select(LineValues)))
                throw new BusinessRuleException("The estimate or catalog changed. Preview the current amounts before saving.");
            return estimate;
    }

    public Task<Estimate> SaveDraftAsync(int projectId, int? draftId, int version, EstimateDraftData data) =>
        store.SaveDraftAsync(projectId, draftId, version, System.Text.Json.JsonSerializer.Serialize(data), clock.GetUtcNow().UtcDateTime);

    public Task<Quotation> SaveReviewedQuotationAsync(EstimateInput input, Estimate reviewed,
        EstimateDraftData data, int? draftId, int draftVersion)
    {
        if (!decimal.TryParse(data.Discount, System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.CurrentCulture, out var discount))
            throw new BusinessRuleException("Enter a valid discount in pesos.");
        var discountCents = Money.FromPesos(discount, "Discount");
        if (discountCents > reviewed.TotalCents)
            throw new BusinessRuleException("Discount cannot exceed the calculated total.");
        var reason = data.QuotationId.HasValue || discountCents > 0 ? Required(data.ChangeReason, "Change / discount reason", 250) : "Quotation created";
        return store.SaveReviewedQuotationAsync(input.ProjectId, data.QuotationId, data.QuotationVersion ?? 0,
            draftId, draftVersion, discountCents, reason, clock.GetUtcNow().UtcDateTime, catalog =>
            {
                var estimate = RecalculateReviewed(input, reviewed, catalog);
                estimate.DraftJson = System.Text.Json.JsonSerializer.Serialize(data);
                estimate.CreatedUtc = clock.GetUtcNow().UtcDateTime;
                return estimate;
            });
    }

    public Task<Quotation> CreateQuotationAsync(int projectId, int estimateId) =>
        store.SaveQuotationAsync(projectId, estimateId, estimate =>
        {
            if (estimate.IsDraft)
                throw new BusinessRuleException("Review the draft before saving a final quotation.");
            return new Quotation
            {
            EstimateId = estimate.Id, OriginalCents = estimate.TotalCents, CurrentCents = estimate.TotalCents,
            CreatedUtc = clock.GetUtcNow().UtcDateTime
            };
        });

    public long PreviewDiscount(Quotation quote, decimal discount, string reason)
    {
        Required(reason, "Revision reason", 250);
        return rules.DiscountedTotal(quote.CurrentCents, discount);
    }

    public Task ReviseQuotationAsync(int quotationId, int reviewedVersion, decimal discount, string reason) =>
        store.ReviseQuotationAsync(quotationId, quote =>
        {
            if (quote.RevisionNumber != reviewedVersion)
                throw new BusinessRuleException("The quotation changed. Reload it and preview the discount again.");
            return new QuotationRevision
            {
                QuotationId = quote.Id, Number = quote.RevisionNumber + 1, PreviousCents = quote.CurrentCents,
                NewCents = PreviewDiscount(quote, discount, reason),
                CreatedUtc = clock.GetUtcNow().UtcDateTime, Reason = reason.Trim()
            };
        });

    private static (int, string, string, bool, decimal, long, long, int, bool) LineValues(EstimateLine line) =>
        (line.MaterialId, line.Name, line.Unit, line.IsExtra, line.Quantity, line.UnitPriceCents, line.TotalCents, line.PanelNumber, line.IsStockPurchase);

    private static string Required(string value, string field, int max)
    {
        value = value.Trim();
        if (value.Length == 0 || value.Length > max)
            throw new BusinessRuleException($"{field} must contain 1–{max} characters.");
        return value;
    }
}
