using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class RequiredDocument
{
    public string RequiredDocumentId { get; set; } = null!;

    public decimal? Price { get; set; }

    public string? Description { get; set; }

    public string DocumentName { get; set; } = null!;

    public string? Type { get; set; }

    public string ManagedByAdminId { get; set; } = null!;

    public virtual Admin ManagedByAdmin { get; set; } = null!;
}
