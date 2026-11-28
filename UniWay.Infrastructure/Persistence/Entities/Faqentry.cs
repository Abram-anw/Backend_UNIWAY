using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Faqentry
{
    public string Faqid { get; set; } = null!;

    public bool IsPublished { get; set; }

    public string Question { get; set; } = null!;

    public string Answer { get; set; } = null!;

    public string ManagedByAdminId { get; set; } = null!;

    public virtual Admin ManagedByAdmin { get; set; } = null!;
}
