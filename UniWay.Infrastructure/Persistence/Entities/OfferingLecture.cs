using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class OfferingLecture
{
    public string LectureId { get; set; } = null!;

    public string OfferingId { get; set; } = null!;

    public string FileUrl { get; set; } = null!;

    public DateTime UploadedAt { get; set; }

    public virtual CourseOffering Offering { get; set; } = null!;
}
