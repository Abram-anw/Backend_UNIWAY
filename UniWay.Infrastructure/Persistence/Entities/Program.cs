using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Program
{
    public string ProgramId { get; set; } = null!;

    public string ProgramName { get; set; } = null!;

    public string? Description { get; set; }

    public string DoctorUserId { get; set; } = null!;

    public virtual Doctor DoctorUser { get; set; } = null!;

    public virtual ICollection<StudentAcademicHistory> StudentAcademicHistories { get; set; } = new List<StudentAcademicHistory>();
}
