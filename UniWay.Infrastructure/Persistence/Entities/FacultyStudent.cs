using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class FacultyStudent
{
    public string FacultyStudentUserId { get; set; } = null!;

    public string? StudentAcademic { get; set; }

    public DateOnly? AdmissionDate { get; set; }

    public string StudentCode { get; set; } = null!;

    public string? AcademicRecordPath { get; set; }

    public virtual ICollection<Discussion> Discussions { get; set; } = new List<Discussion>();

    public virtual ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();

    public virtual Student FacultyStudentUser { get; set; } = null!;

    public virtual ICollection<RequestReview> RequestReviews { get; set; } = new List<RequestReview>();

    public virtual ICollection<StudentAcademicHistory> StudentAcademicHistories { get; set; } = new List<StudentAcademicHistory>();
}
