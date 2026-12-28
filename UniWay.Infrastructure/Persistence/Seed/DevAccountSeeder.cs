using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Identity;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;

namespace UniWay.Infrastructure.Persistence.Seed;

/// <summary>
/// Creates a fixed set of LOCAL DEVELOPMENT accounts. It is a no-op unless the host
/// environment is Development and SeedDevAccounts=true. It never updates or deletes
/// existing rows, never duplicates a username/email, and hashes every password with the
/// same PasswordHashService used by login.
/// </summary>
public sealed class DevAccountSeeder : IDevAccountSeeder
{
    /// <summary>Development-only password, deliberately documented in the phase report.</summary>
    public const string DevPassword = "UniWay@Dev2026!";

    private const string DevEmployeeNumber = "EMP-AFF-DEV-001";

    private static readonly DevAccountSpec[] Accounts =
    {
        new("admin01", "admin01@uniway.test", "UNIWAY Dev Admin", UserRoles.Admin, DevProfile.Admin),
        new("student01", "student01@uniway.test", "UNIWAY Dev Student", UserRoles.Student, DevProfile.Student),
        new("affairs01", "affairs01@uniway.test", "UNIWAY Dev Affairs", UserRoles.Affairs, DevProfile.Affairs),
        new("doctor01", "doctor01@uniway.test", "UNIWAY Dev Doctor", UserRoles.Doctor, DevProfile.Doctor, "DOC-DEV-001"),
        new("doctoradmin01", "doctoradmin01@uniway.test", "UNIWAY Dev Doctor Admin", UserRoles.DoctorAdmin, DevProfile.Doctor, "DOC-DEV-002"),
        new("control01", "control01@uniway.test", "UNIWAY Dev Control", UserRoles.Control, DevProfile.None)
    };

    private readonly UniWayDbContext _db;
    private readonly IPasswordHashService _passwordHashService;
    private readonly IHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DevAccountSeeder> _logger;

    public DevAccountSeeder(
        UniWayDbContext db,
        IPasswordHashService passwordHashService,
        IHostEnvironment environment,
        IConfiguration configuration,
        ILogger<DevAccountSeeder> logger)
    {
        _db = db;
        _passwordHashService = passwordHashService;
        _environment = environment;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<DevSeedSummary> SeedAsync(CancellationToken cancellationToken = default)
    {
        var summary = new DevSeedSummary();

        // Defense in depth: even a direct call from a wrong environment is a no-op.
        if (!_environment.IsDevelopment() || !_configuration.GetValue<bool>("SeedDevAccounts"))
        {
            _logger.LogInformation("Dev account seeding skipped: requires Development and SeedDevAccounts=true.");
            return summary;
        }

        // StudentAffairs.EmployeeNumber is required and unique. If a non-dev row already
        // uses our dev number, create the user but skip that profile rather than invent data.
        var employeeNumberTaken = await _db.StudentAffairs
            .AnyAsync(a => a.EmployeeNumber == DevEmployeeNumber, cancellationToken);

        for (var i = 0; i < Accounts.Length; i++)
        {
            var spec = Accounts[i];

            var alreadyExists = await _db.Users
                .AnyAsync(u => u.Username == spec.Username || u.Email == spec.Email, cancellationToken);

            if (alreadyExists)
            {
                summary.SkippedUsernames.Add(spec.Username);
                _logger.LogInformation("Dev account {Username} already exists; skipped without changes.", spec.Username);
                continue;
            }

            var user = new User
            {
                UserId = Guid.NewGuid().ToString(),
                Username = spec.Username,
                Email = spec.Email,
                FullName = spec.FullName,
                Role = spec.Role,
                // UQ_Users_NationalID is unfiltered in this database, so NULLs cannot repeat.
                NationalId = $"DEV-NID-{i + 1:D4}",
                PasswordHash = _passwordHashService.HashPassword(DevPassword),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(user);

            switch (spec.Profile)
            {
                case DevProfile.Admin:
                    _db.Admins.Add(new Admin { AdminUserId = user.UserId });
                    break;
                case DevProfile.Student:
                    _db.Students.Add(new Student { StudentUserId = user.UserId });
                    break;
                case DevProfile.Affairs when !employeeNumberTaken:
                    _db.StudentAffairs.Add(new StudentAffair
                    {
                        AffairsUserId = user.UserId,
                        EmployeeNumber = DevEmployeeNumber,
                        JobTitle = "Student Affairs Officer"
                    });
                    break;
                case DevProfile.Affairs:
                    _logger.LogWarning(
                        "Dev employee number is already in use; affairs user {Username} created without a profile.",
                        spec.Username);
                    break;
                case DevProfile.Doctor:
                    var doctorCode = spec.DoctorCode ?? $"DOC-DEV-{i + 1:D3}";
                    var doctorCodeTaken = await _db.Doctors
                        .AnyAsync(d => d.DoctorCode == doctorCode, cancellationToken);
                    if (!doctorCodeTaken)
                    {
                        _db.Doctors.Add(new Doctor
                        {
                            DoctorUserId = user.UserId,
                            DoctorCode = doctorCode,
                            IsAdvisor = false,
                            Specialization = "General Medicine"
                        });
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Dev doctor code {DoctorCode} is already in use; doctor user {Username} created without a profile.",
                            doctorCode,
                            spec.Username);
                    }
                    break;
            }

            summary.CreatedUsernames.Add(spec.Username);
        }

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Dev account seeding finished: {CreatedCount} created, {SkippedCount} skipped.",
            summary.CreatedUsernames.Count,
            summary.SkippedUsernames.Count);

        return summary;
    }

    private enum DevProfile
    {
        None,
        Admin,
        Student,
        Affairs,
        Doctor
    }

    private sealed record DevAccountSpec(
        string Username,
        string Email,
        string FullName,
        string Role,
        DevProfile Profile,
        string? DoctorCode = null);
}
