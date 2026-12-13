namespace UniWay.Domain.Enums;

/// <summary>
/// Canonical role values stored in Users.Role.
/// Roles are plain strings in the existing database; there is no Roles table or role ID.
/// </summary>
public static class UserRoles
{
    public const string Student = "student";
    public const string Affairs = "affairs";
    public const string Doctor = "doctor";
    public const string DoctorAdmin = "doctor_admin";
    public const string Control = "control";
    public const string Admin = "admin";

    /// <summary>
    /// Non-login role for high-school admission applicants. Intentionally excluded from
    /// KnownRoles so authentication endpoints never issue tokens to applicant_student records.
    /// </summary>
    public const string ApplicantStudent = "applicant_student";

    private static readonly HashSet<string> KnownRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        Student,
        Affairs,
        Doctor,
        DoctorAdmin,
        Control,
        Admin
    };

    public static IReadOnlyCollection<string> All { get; } = KnownRoles.ToList().AsReadOnly();

    public static bool IsKnown(string? role)
        => !string.IsNullOrWhiteSpace(role) && KnownRoles.Contains(role.Trim());
}
