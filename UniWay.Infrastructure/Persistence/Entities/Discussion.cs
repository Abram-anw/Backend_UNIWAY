using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Discussion
{
    public string FacultyStudentUserId { get; set; } = null!;

    public string DoctorUserId { get; set; } = null!;

    public string ConversationId { get; set; } = null!;

    public string OfferingId { get; set; } = null!;

    public virtual Conversation Conversation { get; set; } = null!;

    public virtual Doctor DoctorUser { get; set; } = null!;

    public virtual FacultyStudent FacultyStudentUser { get; set; } = null!;

    public virtual CourseOffering Offering { get; set; } = null!;
}
