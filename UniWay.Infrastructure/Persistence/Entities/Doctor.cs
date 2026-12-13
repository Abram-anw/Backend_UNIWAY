using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Doctor
{
    public string DoctorUserId { get; set; } = null!;

    public string DoctorCode { get; set; } = null!;

    public bool IsAdvisor { get; set; }

    public string? Specialization { get; set; }

    public virtual ICollection<CourseOffering> CourseOfferings { get; set; } = new List<CourseOffering>();

    public virtual ICollection<Discussion> Discussions { get; set; } = new List<Discussion>();

    public virtual User DoctorUser { get; set; } = null!;

    public virtual ICollection<Program> Programs { get; set; } = new List<Program>();
}
