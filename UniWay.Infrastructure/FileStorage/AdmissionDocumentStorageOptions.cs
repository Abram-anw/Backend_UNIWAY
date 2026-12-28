namespace UniWay.Infrastructure.FileStorage;

/// <summary>
/// Configuration for server-side Admission Nomination Card document storage.
/// Bound from "FileStorage:AdmissionDocuments" in appsettings.json.
/// </summary>
public sealed class AdmissionDocumentStorageOptions
{
    public const string SectionName = "FileStorage:AdmissionDocuments";

    public string RelativeDirectory { get; set; } = "uploads/admissions/nomination-cards";

    public long MaxFileSizeBytes { get; set; } = 10_485_760;

    public string? RootPath { get; set; }
}
