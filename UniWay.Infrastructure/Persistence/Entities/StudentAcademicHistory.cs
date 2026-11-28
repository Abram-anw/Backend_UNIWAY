using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class StudentAcademicHistory
{
    public string HistoryId { get; set; } = null!;

    public string FacultyStudentUserId { get; set; } = null!;

    public string ProgramId { get; set; } = null!;

    public string AcademicYear { get; set; } = null!;

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public virtual FacultyStudent FacultyStudentUser { get; set; } = null!;

    public virtual Program Program { get; set; } = null!;
}
