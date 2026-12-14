namespace UniWay.Application.Features.Admin.DTOs;

public sealed record CreateAdminProgramCommand(
    string ProgramId,
    string ProgramName,
    string? Description,
    string DoctorUserId);

public enum AdminProgramMutationStatus
{
    Succeeded,
    NotFound,
    DoctorNotFound,
    DuplicateProgramName,
    HasDependencies
}

public sealed record AdminProgramMutationResult(
    AdminProgramMutationStatus Status,
    AdminProgramListItemDto? Program = null);
