using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Enrollment
{
    public string FacultyStudentUserId { get; set; } = null!;

    public string OfferingId { get; set; } = null!;

    public virtual ICollection<EnrollmentGrade> EnrollmentGrades { get; set; } = new List<EnrollmentGrade>();

    public virtual FacultyStudent FacultyStudentUser { get; set; } = null!;

    public virtual CourseOffering Offering { get; set; } = null!;
}
