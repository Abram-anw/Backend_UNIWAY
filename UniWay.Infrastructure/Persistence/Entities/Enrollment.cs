using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Enrollment
{
    public string FacultyStudentUserId { get; set; } = null!;

    public string OfferingId { get; set; } = null!;

    public decimal? Oral { get; set; }

    public decimal? Coursework { get; set; }

    public decimal? Final { get; set; }

    public decimal? Lab { get; set; }

    /// <summary>Database-generated computed column; EF must never insert or update it.</summary>
    public decimal? TotalGrade { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public string? GradeLetter { get; set; }

    public virtual FacultyStudent FacultyStudentUser { get; set; } = null!;

    public virtual CourseOffering Offering { get; set; } = null!;
}
