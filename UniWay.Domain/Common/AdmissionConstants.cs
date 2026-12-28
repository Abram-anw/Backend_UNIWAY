namespace UniWay.Domain.Common;

/// <summary>
/// Canonical status values, document type, and Arabic tracking messages for High School Admissions.
/// </summary>
public static class AdmissionConstants
{
    public const string StatusPending = "Pending";
    public const string StatusApproved = "Approved";
    public const string StatusRejected = "Rejected";

    public const string NominationCardDocumentType = "NominationCard";

    public const string DocumentStatusPending = "Pending";
    public const string DocumentStatusApproved = "Approved";
    public const string DocumentStatusRejected = "Rejected";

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

    public static bool IsFinalStatus(string? status)
        => string.Equals(status?.Trim(), StatusApproved, StringComparison.OrdinalIgnoreCase)
           || string.Equals(status?.Trim(), StatusRejected, StringComparison.OrdinalIgnoreCase);

    public static string GetArabicStatusMessage(string status) => status.Trim().ToLowerInvariant() switch
    {
        "pending" => "طلبك قيد المراجعة حالياً من قبل شؤون الطلاب.",
        "approved" => "تمت الموافقة على طلب الالتحاق الخاص بك.",
        "rejected" => "نأسف، تم رفض طلب الالتحاق الخاص بك.",
        _ => "حالة الطلب غير معروفة."
    };
}
