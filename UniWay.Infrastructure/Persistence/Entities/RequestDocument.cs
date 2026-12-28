using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class RequestDocument
{
    public string RequestDocumentId { get; set; } = null!;

    public string RequestId { get; set; } = null!;

    public string FileUrl { get; set; } = null!;

    public string? ReviewStatus { get; set; }

    public DateTime UploadedAt { get; set; }

    public virtual Request Request { get; set; } = null!;
}
