namespace UniWay.Domain.Common;

/// <summary>
/// Canonical status values and transition rules for university student requests stored in dbo.Requests.Status.
/// </summary>
public static class RequestConstants
{
    public const string StatusPending = "Pending";
    public const string StatusApproved = "Approved";
    public const string StatusRejected = "Rejected";

    public const string DocumentStatusPending = "Pending";
    public const string DocumentStatusApproved = "Approved";
    public const string DocumentStatusRejected = "Rejected";

    public const string AssignmentAvailable = "Available";
    public const string AssignmentClaimedByMe = "ClaimedByMe";

    public const int MaxTypeNameLength = 100;
    public const int MaxRejectionReasonLength = 1000;
    public const decimal MaxPrice = 99999999.99m; // decimal(10, 2)

    private static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        StatusPending,
        StatusApproved,
        StatusRejected
    };

    public static bool IsValidStatus(string? status)
        => !string.IsNullOrWhiteSpace(status) && ValidStatuses.Contains(status.Trim());

    public static string NormalizeStatus(string status) => status.Trim().ToLowerInvariant() switch
    {
        "pending" => StatusPending,
        "approved" => StatusApproved,
        "rejected" => StatusRejected,
        _ => status.Trim()
    };

    public static bool CanReviewOrDecide(string? status)
        => string.Equals(status?.Trim(), StatusPending, StringComparison.OrdinalIgnoreCase);

    public static bool IsFinalStatus(string? status)
        => string.Equals(status?.Trim(), StatusApproved, StringComparison.OrdinalIgnoreCase)
           || string.Equals(status?.Trim(), StatusRejected, StringComparison.OrdinalIgnoreCase);

    public static bool CanReviewDocument(string? reviewStatus)
        => string.IsNullOrWhiteSpace(reviewStatus)
           || string.Equals(reviewStatus.Trim(), DocumentStatusPending, StringComparison.OrdinalIgnoreCase);

    public static bool CanReplaceDocument(string? reviewStatus)
        => !string.Equals(reviewStatus?.Trim(), DocumentStatusApproved, StringComparison.OrdinalIgnoreCase);

    public static bool IsDocumentFinalStatus(string? reviewStatus)
        => string.Equals(reviewStatus?.Trim(), DocumentStatusApproved, StringComparison.OrdinalIgnoreCase)
           || string.Equals(reviewStatus?.Trim(), DocumentStatusRejected, StringComparison.OrdinalIgnoreCase);
}
