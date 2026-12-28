namespace UniWay.Application.Features.Departments.DTOs;

/// <summary>
/// Admin dashboard response item for GET /api/admin/departments.
/// Deliberately contains ONLY the three required fields.
/// </summary>
public sealed class AdminDepartmentListItemDto
{
    public string DepartmentName { get; set; } = string.Empty;

    public int UsersCount { get; set; }

    public int StudentsCount { get; set; }
}
