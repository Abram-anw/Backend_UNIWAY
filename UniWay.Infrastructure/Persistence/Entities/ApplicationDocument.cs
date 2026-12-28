using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class ApplicationDocument
{
    public string ApplicationDocumentId { get; set; } = null!;

    public string ApplicationId { get; set; } = null!;

    public DateTime UploadedAt { get; set; }

    public string FileUrl { get; set; } = null!;

    public string? ReviewStatus { get; set; }

    public string? RejectionReason { get; set; }

    public string DocumentType { get; set; } = null!;

    public virtual ApplicantApplication Application { get; set; } = null!;
}
