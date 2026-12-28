using Microsoft.EntityFrameworkCore;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Application.Features.Users.Interfaces;
using UniWay.Infrastructure.Persistence.Context;

namespace UniWay.Infrastructure.Persistence.Repositories;

/// <summary>
/// Projects only safe user and role-profile columns using the existing UniWayDbContext.
/// Sensitive fields (PasswordHash, NationalId) are never selected from the database.
/// </summary>
public sealed class UserProfileRepository : IUserProfileRepository
{
    private readonly UniWayDbContext _db;

    public UserProfileRepository(UniWayDbContext db)
    {
        _db = db;
    }

    public Task<UserProfileRecord?> FindByUserIdAsync(string userId, CancellationToken cancellationToken = default)
        => _db.Users
            .AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => new UserProfileRecord
            {
                UserId = u.UserId,
                Username = u.Username ?? string.Empty,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                Role = u.Role,
                IsActive = u.IsActive,
                Phone = u.Phone,
                Address = u.Address,
                Gender = u.Gender,
                DateOfBirth = u.DateOfBirth,
                CreatedAt = u.CreatedAt,
                HasAdminProfile = u.Admin != null,
                DoctorProfile = u.Doctor != null
                    ? new DoctorProfileDto
                    {
                        DoctorCode = u.Doctor.DoctorCode,
                        IsAdvisor = u.Doctor.IsAdvisor,
                        Specialization = u.Doctor.Specialization
                    }
                    : null,
                AffairsProfile = u.StudentAffair != null
                    ? new AffairsProfileDto
                    {
                        EmployeeNumber = u.StudentAffair.EmployeeNumber,
                        JobTitle = u.StudentAffair.JobTitle
                    }
                    : null
            })
            .SingleOrDefaultAsync(cancellationToken);
}
