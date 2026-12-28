namespace UniWay.Infrastructure.FileStorage;

/// <summary>
/// Configuration for server-side Academic Record PDF storage.
/// Bound from "FileStorage:AcademicRecords" in appsettings.json.
/// </summary>
public sealed class AcademicRecordStorageOptions
{
    public const string SectionName = "FileStorage:AcademicRecords";

    /// <summary>Relative directory under the host content root. Default: uploads/academic-records.</summary>
    public string RelativeDirectory { get; set; } = "uploads/academic-records";

    /// <summary>Maximum allowed PDF upload size in bytes. Default: 10 MB (10,485,760 bytes).</summary>
    public long MaxFileSizeBytes { get; set; } = 10_485_760;

    /// <summary>Optional root directory override (used by automated tests; defaults to ContentRootPath).</summary>
    public string? RootPath { get; set; }
}
