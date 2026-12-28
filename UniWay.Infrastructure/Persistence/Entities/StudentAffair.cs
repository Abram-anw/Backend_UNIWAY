using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class StudentAffair
{
    public string AffairsUserId { get; set; } = null!;

    public string EmployeeNumber { get; set; } = null!;

    public string? JobTitle { get; set; }

    public virtual User AffairsUser { get; set; } = null!;

    public virtual ICollection<ApplicationReview> ApplicationReviews { get; set; } = new List<ApplicationReview>();

    public virtual ICollection<RequestReview> RequestReviews { get; set; } = new List<RequestReview>();
}
