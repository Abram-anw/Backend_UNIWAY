using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Notification
{
    public string NotificationId { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public string Title { get; set; } = null!;

    public string Message { get; set; } = null!;

    public string NotificationType { get; set; } = null!;

    public virtual ICollection<User> Users { get; set; } = new List<User>();
}
