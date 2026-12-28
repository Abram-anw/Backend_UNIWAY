using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Request
{
    public string RequestId { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? Details { get; set; }

    public string? RejectionReason { get; set; }

    public string Status { get; set; } = null!;

    public string TypeName { get; set; } = null!;

    public string TrackingCode { get; set; } = null!;

    public decimal? Price { get; set; }

    public virtual ICollection<RequestDocument> RequestDocuments { get; set; } = new List<RequestDocument>();

    public virtual ICollection<RequestReview> RequestReviews { get; set; } = new List<RequestReview>();
}
