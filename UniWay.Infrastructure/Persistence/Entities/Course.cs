using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Course
{
    public string CourseId { get; set; } = null!;

    public string? BelongTo { get; set; }

    public decimal CreditHours { get; set; }

    public string CourseName { get; set; } = null!;

    public string CourseCode { get; set; } = null!;

    public decimal? Oral { get; set; }

    public decimal? Coursework { get; set; }

    public decimal? Final { get; set; }

    public decimal? Lab { get; set; }

    public virtual ICollection<CourseOffering> CourseOfferings { get; set; } = new List<CourseOffering>();
}
