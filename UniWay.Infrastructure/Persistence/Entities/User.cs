using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class User
{
    public string UserId { get; set; } = null!;

    public string FullName { get; set; } = null!;

    public DateOnly? DateOfBirth { get; set; }

    public string PasswordHash { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string Role { get; set; } = null!;

    public string? Phone { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? Address { get; set; }

    public string? NationalId { get; set; }

    public string Username { get; set; } = null!;

    public string? Gender { get; set; }

    /// <summary>Disabled accounts cannot authenticate. Defaults to true for existing rows.</summary>
    public bool IsActive { get; set; } = true;

    public virtual Admin? Admin { get; set; }

    public virtual ICollection<Announcement> Announcements { get; set; } = new List<Announcement>();

    public virtual Doctor? Doctor { get; set; }

    public virtual Student? Student { get; set; }

    public virtual StudentAffair? StudentAffair { get; set; }

    public virtual ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}
