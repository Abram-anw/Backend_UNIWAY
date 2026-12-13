using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class ApplicantApplication
{
    public string ApplicationId { get; set; } = null!;

    public string ApplicantUserId { get; set; } = null!;

    public DateTime SubmittedAt { get; set; }

    public string Status { get; set; } = null!;

    public string TrackingCode { get; set; } = null!;

    public virtual Applicant ApplicantUser { get; set; } = null!;

    public virtual ICollection<ApplicationDocument> ApplicationDocuments { get; set; } = new List<ApplicationDocument>();

    public virtual ICollection<ApplicationReview> ApplicationReviews { get; set; } = new List<ApplicationReview>();
}
