using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class EnrollmentGrade
{
    public string EnrollmentGradeId { get; set; } = null!;

    public string FacultyStudentUserId { get; set; } = null!;

    public string OfferingId { get; set; } = null!;

    public decimal? TotalGrade { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? GradeLetter { get; set; }

    public virtual Enrollment Enrollment { get; set; } = null!;
}
