using UniWay.Application.Common.Interfaces;
using UniWay.Application.Common.Models;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Admin.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Admin.Services;

/// <summary>
/// Admin-only Program management (list, create, delete — no edit) with live-DB Admin
/// verification, schema-aligned validation, duplicate ProgramName protection, and
/// dependency-checked deletion.
/// </summary>
public sealed class AdminProgramService : IAdminProgramService
{
    private const int MaxProgramNameLength = 200;
    private const int MaxDescriptionLength = 1000;
    private const int MaxDoctorUserIdLength = 450;

    private readonly IUserAccountRepository _userAccounts;
    private readonly IAdminProgramRepository _programRepository;

    public AdminProgramService(
        IUserAccountRepository userAccounts,
        IAdminProgramRepository programRepository)
    {
        _userAccounts = userAccounts;
        _programRepository = programRepository;
    }

    public async Task<OperationResult<IReadOnlyList<AdminProgramListItemDto>>> GetAllProgramsAsync(
        string requestingUserId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<IReadOnlyList<AdminProgramListItemDto>>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var programs = await _programRepository.GetAllProgramsAsync(cancellationToken);
        return OperationResult<IReadOnlyList<AdminProgramListItemDto>>.Success(programs);
    }

    public async Task<OperationResult<AdminProgramListItemDto>> CreateProgramAsync(
        string requestingUserId,
        CreateAdminProgramRequest request,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult<AdminProgramListItemDto>.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        if (request is null)
        {
            return OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.InvalidProgramName,
                "Program request body is required.");
        }

        var programName = request.ProgramName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(programName) || programName.Length > MaxProgramNameLength)
        {
            return OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.InvalidProgramName,
                $"Program name is required and must not exceed {MaxProgramNameLength} characters.");
        }

        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description is not null && description.Length > MaxDescriptionLength)
        {
            return OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.InvalidDescription,
                $"Description must not exceed {MaxDescriptionLength} characters.");
        }

        var doctorUserId = request.DoctorUserId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(doctorUserId) || doctorUserId.Length > MaxDoctorUserIdLength)
        {
            return OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.InvalidDoctorUserId,
                $"DoctorUserId is required and must not exceed {MaxDoctorUserIdLength} characters.");
        }

        var command = new CreateAdminProgramCommand(
            Guid.NewGuid().ToString(),
            programName,
            description,
            doctorUserId);

        var outcome = await _programRepository.CreateProgramAsync(command, cancellationToken);
        return outcome.Status switch
        {
            AdminProgramMutationStatus.Succeeded => OperationResult<AdminProgramListItemDto>.Success(outcome.Program!),
            AdminProgramMutationStatus.DoctorNotFound => OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.DoctorNotFound,
                "The specified doctor does not exist."),
            AdminProgramMutationStatus.DuplicateProgramName => OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.DuplicateProgramName,
                "A program with this name already exists."),
            _ => OperationResult<AdminProgramListItemDto>.Failure(
                AdminProgramErrorCodes.ProgramNotFound,
                "Program could not be created.")
        };
    }

    public async Task<OperationResult> DeleteProgramAsync(
        string requestingUserId,
        string programId,
        CancellationToken cancellationToken = default)
    {
        var auth = await VerifyAdminRequesterAsync(requestingUserId, cancellationToken);
        if (!auth.Succeeded)
        {
            return OperationResult.Failure(auth.ErrorCode!, auth.ErrorMessage);
        }

        var normalizedId = programId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(normalizedId))
        {
            return OperationResult.Failure(
                AdminProgramErrorCodes.ProgramNotFound,
                "Program was not found.");
        }

        var outcome = await _programRepository.DeleteProgramAsync(normalizedId, cancellationToken);
        return outcome.Status switch
        {
            AdminProgramMutationStatus.Succeeded => OperationResult.Success(),
            AdminProgramMutationStatus.NotFound => OperationResult.Failure(
                AdminProgramErrorCodes.ProgramNotFound,
                "Program was not found."),
            AdminProgramMutationStatus.HasDependencies => OperationResult.Failure(
                AdminProgramErrorCodes.ProgramHasDependencies,
                "This program cannot be deleted because it is referenced by existing student academic history records."),
            _ => OperationResult.Failure(
                AdminProgramErrorCodes.ProgramNotFound,
                "Program was not found.")
        };
    }

    private async Task<OperationResult> VerifyAdminRequesterAsync(
        string requestingUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestingUserId))
        {
            return OperationResult.Failure(
                AdminProgramErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var requester = await _userAccounts.FindByIdAsync(requestingUserId, cancellationToken);
        if (requester is null)
        {
            return OperationResult.Failure(
                AdminProgramErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!requester.IsActive)
        {
            return OperationResult.Failure(
                AdminProgramErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        if (!string.Equals(requester.Role?.Trim(), UserRoles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult.Failure(
                AdminProgramErrorCodes.Forbidden,
                "Only administrators can access this resource.");
        }

        return OperationResult.Success();
    }
}
