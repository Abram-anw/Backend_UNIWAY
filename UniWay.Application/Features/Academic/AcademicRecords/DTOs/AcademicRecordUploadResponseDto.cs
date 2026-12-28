namespace UniWay.Application.Features.Academic.AcademicRecords.DTOs;

/// <summary>
/// Response returned after uploading or replacing a student's academic record PDF.
/// Contains only the safe relative storage path, never an absolute filesystem path.
/// </summary>
public sealed class AcademicRecordUploadResponseDto
{
    public string StudentUserId { get; set; } = string.Empty;

    public string StudentCode { get; set; } = string.Empty;

    public string AcademicRecordPath { get; set; } = string.Empty;

    public long FileSizeBytes { get; set; }

    public bool ReplacedPrevious { get; set; }
}
