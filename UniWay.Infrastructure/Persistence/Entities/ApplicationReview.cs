using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class ApplicationReview
{
    public string ApplicationId { get; set; } = null!;

    public string ApplicantUserId { get; set; } = null!;

    public string ReviewerUserId { get; set; } = null!;

    public virtual Applicant ApplicantUser { get; set; } = null!;

    public virtual ApplicantApplication Application { get; set; } = null!;

    public virtual StudentAffair ReviewerUser { get; set; } = null!;
}
