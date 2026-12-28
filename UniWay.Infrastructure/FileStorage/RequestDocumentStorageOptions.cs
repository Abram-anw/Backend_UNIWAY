namespace UniWay.Infrastructure.FileStorage;

/// <summary>
/// Configuration for private filesystem storage of Student Request documents.
/// Bound from "FileStorage:RequestDocuments" in appsettings.json.
/// </summary>
public sealed class RequestDocumentStorageOptions
{
    public const string SectionName = "FileStorage:RequestDocuments";

    public string RelativeDirectory { get; set; } = "uploads/requests";

    public long MaxFileSizeBytes { get; set; } = 10_485_760;

    public int MaxDocumentsPerRequest { get; set; } = 5;

    public string? RootPath { get; set; }
}
