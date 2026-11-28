using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Admin
{
    public string AdminUserId { get; set; } = null!;

    public virtual User AdminUser { get; set; } = null!;

    public virtual ICollection<Faqentry> Faqentries { get; set; } = new List<Faqentry>();

    public virtual ICollection<RequiredDocument> RequiredDocuments { get; set; } = new List<RequiredDocument>();
}
