using UniWay.Application.Common.Models;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Application.Features.Users.Interfaces;
using UniWay.Domain.Enums;

namespace UniWay.Application.Features.Users.Services;

/// <summary>
/// Loads the profile for the currently authenticated user based on their authoritative
/// database role. Client-supplied roles or user IDs are never accepted.
/// </summary>
public sealed class UserProfileService : IUserProfileService
{
    private readonly IUserProfileRepository _profiles;

    public UserProfileService(IUserProfileRepository profiles)
    {
        _profiles = profiles;
    }

    public async Task<OperationResult<UserProfileDto>> GetCurrentProfileAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.UserNotFound,
                "The authenticated user could not be identified.");
        }

        var record = await _profiles.FindByUserIdAsync(userId, cancellationToken);
        if (record is null)
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.UserNotFound,
                "The authenticated user no longer exists.");
        }

        if (!record.IsActive)
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.AccountDisabled,
                "This account is disabled.");
        }

        var normalizedRole = record.Role?.Trim().ToLowerInvariant();
        if (!UserRoles.IsKnown(normalizedRole))
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.UnsupportedRole,
                "The account has an unsupported role.");
        }

        return normalizedRole switch
        {
            UserRoles.Doctor or UserRoles.DoctorAdmin => BuildDoctorResponse(record),
            UserRoles.Affairs => BuildAffairsResponse(record),
            UserRoles.Admin => BuildAdminResponse(record),
            UserRoles.Student or UserRoles.Control => OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.RoleNotSupported,
                "Profile retrieval is not enabled for this role."),
            _ => OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.UnsupportedRole,
                "The account has an unsupported role.")
        };
    }

    private static OperationResult<UserProfileDto> BuildDoctorResponse(UserProfileRecord record)
    {
        if (record.DoctorProfile is null)
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.ProfileNotFound,
                "Doctor profile was not found for this account.");
        }

        var dto = ToBaseDto(record);
        dto.DoctorProfile = record.DoctorProfile;
        return OperationResult<UserProfileDto>.Success(dto);
    }

    private static OperationResult<UserProfileDto> BuildAffairsResponse(UserProfileRecord record)
    {
        if (record.AffairsProfile is null)
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.ProfileNotFound,
                "Student Affairs profile was not found for this account.");
        }

        var dto = ToBaseDto(record);
        dto.AffairsProfile = record.AffairsProfile;
        return OperationResult<UserProfileDto>.Success(dto);
    }

    private static OperationResult<UserProfileDto> BuildAdminResponse(UserProfileRecord record)
    {
        if (!record.HasAdminProfile)
        {
            return OperationResult<UserProfileDto>.Failure(
                UserProfileErrorCodes.ProfileNotFound,
                "Admin profile was not found for this account.");
        }

        return OperationResult<UserProfileDto>.Success(ToBaseDto(record));
    }

    private static UserProfileDto ToBaseDto(UserProfileRecord record) => new()
    {
        UserId = record.UserId,
        Username = record.Username,
        FullName = record.FullName,
        Email = record.Email,
        Role = record.Role,
        IsActive = record.IsActive,
        Phone = record.Phone,
        Address = record.Address,
        Gender = record.Gender,
        DateOfBirth = record.DateOfBirth,
        CreatedAt = record.CreatedAt
    };
}
