namespace UniWay.Application.Features.Users.DTOs;

/// <summary>
/// Role-grouped list of registered users for the Admin users management view.
/// </summary>
public sealed class AdminUsersListDto
{
    public IReadOnlyList<AdminDoctorUserDto> Doctors { get; set; } = Array.Empty<AdminDoctorUserDto>();

    public IReadOnlyList<AdminStudentUserDto> Students { get; set; } = Array.Empty<AdminStudentUserDto>();

    public IReadOnlyList<AdminStaffUserDto> AffairsAndAdmins { get; set; } = Array.Empty<AdminStaffUserDto>();
}
