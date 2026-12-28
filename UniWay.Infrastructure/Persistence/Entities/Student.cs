using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Student
{
    public string StudentUserId { get; set; } = null!;

    public virtual Applicant? Applicant { get; set; }

    public virtual FacultyStudent? FacultyStudent { get; set; }

    public virtual User StudentUser { get; set; } = null!;
}
