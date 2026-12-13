namespace UniWay.WebApi.Extensions;

/// <summary>
/// Named authorization policies registered in Program.cs and applied to controllers/endpoints.
/// </summary>
public static class AuthorizationPolicies
{
    public const string StaffProfileAccess = "StaffProfileAccess";
    public const string AdminOnly = "AdminOnly";
    public const string DoctorAdminOnly = "DoctorAdminOnly";
    public const string StudentOnly = "StudentOnly";
    public const string AffairsOnly = "AffairsOnly";
    public const string AcademicRecordStaffDownload = "AcademicRecordStaffDownload";
}
