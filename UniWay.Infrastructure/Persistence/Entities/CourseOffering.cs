using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class CourseOffering
{
    public string OfferingId { get; set; } = null!;

    public string CourseId { get; set; } = null!;

    public string DoctorUserId { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string? Description { get; set; }

    public string OfferingCode { get; set; } = null!;

    public int? Capacity { get; set; }

    public string? Term { get; set; }

    public virtual Course Course { get; set; } = null!;

    public virtual ICollection<Discussion> Discussions { get; set; } = new List<Discussion>();

    public virtual Doctor DoctorUser { get; set; } = null!;

    public virtual ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();

    public virtual ICollection<OfferingLecture> OfferingLectures { get; set; } = new List<OfferingLecture>();
}
