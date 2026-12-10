namespace JossSteel.Application;

public static class QuotationStatuses
{
    public const string AwaitingFeedback = "Awaiting feedback";
    public const string Approved = "Approved";
    public const string ForRevision = "For revision";
    public const string Revised = "Revised";
    public static IReadOnlyList<string> Options { get; } = Array.AsReadOnly(new[]
        { AwaitingFeedback, Approved, ForRevision, Revised });
}
