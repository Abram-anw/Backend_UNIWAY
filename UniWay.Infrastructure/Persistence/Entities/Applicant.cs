using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Applicant
{
    public string ApplicantUserId { get; set; } = null!;

    public virtual ApplicantApplication? ApplicantApplication { get; set; }

    public virtual Student ApplicantUser { get; set; } = null!;

    public virtual ICollection<ApplicationReview> ApplicationReviews { get; set; } = new List<ApplicationReview>();
}
