using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class RequestReview
{
    public string RequestId { get; set; } = null!;

    public string FacultyStudentUserId { get; set; } = null!;

    public string? AffairsUserId { get; set; }

    public virtual StudentAffair? AffairsUser { get; set; }

    public virtual FacultyStudent FacultyStudentUser { get; set; } = null!;

    public virtual Request Request { get; set; } = null!;
}
