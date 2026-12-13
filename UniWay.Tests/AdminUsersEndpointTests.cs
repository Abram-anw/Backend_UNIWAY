using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Application.Features.Users;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;
using ProgramEntity = UniWay.Infrastructure.Persistence.Entities.Program;

namespace UniWay.Tests;

public sealed class AdminUsersEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task GetAllUsers_Unauthenticated_ReturnsUnauthorized()
    {
        await using var factory = new AdminUsersTestWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Student)]
    public async Task GetAllUsers_NonAdminRoles_ReturnsForbidden(string role)
    {
        await using var factory = new AdminUsersTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, $"user_{role}", $"User {role}", role));
        });

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var response = await client.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAllUsers_DisabledAdmin_ReturnsForbiddenAccountDisabled()
    {
        await using var factory = new AdminUsersTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "disabled_admin", "Disabled Admin", UserRoles.Admin, isActive: false));
            db.Admins.Add(new Admin { AdminUserId = adminId });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var response = await client.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(AdminUsersErrorCodes.AccountDisabled, problem.Title);
    }

    [Fact]
    public async Task GetAllUsers_StaleAdminJwtDemotedInDb_ReturnsForbidden()
    {
        await using var factory = new AdminUsersTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "demoted_admin", "Demoted Admin", UserRoles.Affairs));
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Admin);
        var response = await client.GetAsync("/api/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(AdminUsersErrorCodes.Forbidden, problem.Title);
    }

    [Fact]
    public async Task GetAllUsers_Admin_ReturnsRoleGroupedUsersWithExactColumnsAndNoSensitiveFields()
    {
        await using var factory = new AdminUsersTestWebApplicationFactory();

        var adminId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var doctorAdminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();
        var legacyRoleUserId = Guid.NewGuid().ToString();
        var programId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin01", "System Admin", UserRoles.Admin, isActive: true, nationalId: "SECRET-NID-ADMIN"));
            db.Admins.Add(new Admin { AdminUserId = adminId });

            db.Users.Add(CreateUser(affairsId, "affairs01", "Affairs Officer", UserRoles.Affairs, isActive: false, nationalId: "SECRET-NID-AFFAIRS"));
            db.StudentAffairs.Add(new StudentAffair
            {
                AffairsUserId = affairsId,
                EmployeeNumber = "EMP-AFF-101",
                JobTitle = "Registrar"
            });

            db.Users.Add(CreateUser(doctorId, "dr_ahmed", "Dr. Ahmed", UserRoles.Doctor, isActive: true, nationalId: "SECRET-NID-DOC"));
            db.Doctors.Add(new Doctor
            {
                DoctorUserId = doctorId,
                DoctorCode = "DOC-2001",
                IsAdvisor = true,
                Specialization = "Computer Science"
            });

            db.Users.Add(CreateUser(doctorAdminId, "dr_mona", "Dr. Mona", UserRoles.DoctorAdmin, isActive: false, nationalId: "SECRET-NID-DOCADMIN"));
            db.Doctors.Add(new Doctor
            {
                DoctorUserId = doctorAdminId,
                DoctorCode = "DOC-2002",
                IsAdvisor = false,
                Specialization = "Information Systems"
            });

            db.Programs.Add(new ProgramEntity
            {
                ProgramId = programId,
                ProgramName = "Software Engineering",
                DoctorUserId = doctorId
            });

            db.Users.Add(CreateUser(studentId, "stu_omar", "Omar Ali", UserRoles.Student, isActive: true, nationalId: "SECRET-NID-STUDENT"));
            db.Students.Add(new Student { StudentUserId = studentId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = studentId,
                StudentCode = "STU-2026-001",
                StudentAcademic = "3"
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = Guid.NewGuid().ToString(),
                FacultyStudentUserId = studentId,
                ProgramId = programId,
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });

            // Non-listed legacy role user must not be returned in any group.
            db.Users.Add(CreateUser(legacyRoleUserId, "legacy_other", "Legacy User", "legacy_role", isActive: true));
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var response = await client.GetAsync("/api/admin/users");
        var rawJson = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify no sensitive data appears anywhere in the JSON payload.
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("HASHED-VALUE-NEVER-EXPOSED", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("nationalId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SECRET-NID-", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("refreshToken", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("legacy_other", rawJson, StringComparison.Ordinal);

        // Verify exact JSON property constraints per group.
        using (var doc = JsonDocument.Parse(rawJson))
        {
            var root = doc.RootElement;

            foreach (var doctorItem in root.GetProperty("doctors").EnumerateArray())
            {
                Assert.False(doctorItem.TryGetProperty("academicYear", out _));
                Assert.False(doctorItem.TryGetProperty("studentAcademic", out _));
                Assert.False(doctorItem.TryGetProperty("specialization", out _));
                Assert.False(doctorItem.TryGetProperty("isActive", out _));
            }

            foreach (var staffItem in root.GetProperty("affairsAndAdmins").EnumerateArray())
            {
                Assert.False(staffItem.TryGetProperty("department", out _));
                Assert.False(staffItem.TryGetProperty("academicYear", out _));
                Assert.False(staffItem.TryGetProperty("studentAcademic", out _));
                Assert.False(staffItem.TryGetProperty("isActive", out _));
            }

            foreach (var studentItem in root.GetProperty("students").EnumerateArray())
            {
                Assert.False(studentItem.TryGetProperty("isActive", out _));
            }
        }

        // Verify deserialized values for all 5 roles.
        var payload = JsonSerializer.Deserialize<AdminUsersListDto>(rawJson, JsonOptions);
        Assert.NotNull(payload);

        Assert.Equal(2, payload.Doctors.Count);
        var doctor = Assert.Single(payload.Doctors, d => d.UserId == doctorId);
        Assert.Equal(UserRoles.Doctor, doctor.Role);
        Assert.Equal("Dr. Ahmed", doctor.Name);
        Assert.Equal("DOC-2001", doctor.Code);
        Assert.Equal("dr_ahmed@uniway.test", doctor.Email);
        Assert.Equal("Computer Science", doctor.Department);
        Assert.Equal("Active", doctor.Status);

        var doctorAdmin = Assert.Single(payload.Doctors, d => d.UserId == doctorAdminId);
        Assert.Equal(UserRoles.DoctorAdmin, doctorAdmin.Role);
        Assert.Equal("Dr. Mona", doctorAdmin.Name);
        Assert.Equal("DOC-2002", doctorAdmin.Code);
        Assert.Equal("dr_mona@uniway.test", doctorAdmin.Email);
        Assert.Equal("Information Systems", doctorAdmin.Department);
        Assert.Equal("Inactive", doctorAdmin.Status);

        var student = Assert.Single(payload.Students);
        Assert.Equal(studentId, student.UserId);
        Assert.Equal(UserRoles.Student, student.Role);
        Assert.Equal("Omar Ali", student.Name);
        Assert.Equal("STU-2026-001", student.Code);
        Assert.Equal("stu_omar@uniway.test", student.Email);
        Assert.Equal("Software Engineering", student.Department);
        Assert.Equal(3, student.StudentAcademic);
        Assert.Equal("2026/2027", student.AcademicYear);
        Assert.Equal("Active", student.Status);

        Assert.Equal(2, payload.AffairsAndAdmins.Count);
        var affairs = Assert.Single(payload.AffairsAndAdmins, a => a.UserId == affairsId);
        Assert.Equal(UserRoles.Affairs, affairs.Role);
        Assert.Equal("Affairs Officer", affairs.Name);
        Assert.Equal("EMP-AFF-101", affairs.Code);
        Assert.Equal("affairs01@uniway.test", affairs.Email);
        Assert.Equal("Inactive", affairs.Status);

        var admin = Assert.Single(payload.AffairsAndAdmins, a => a.UserId == adminId);
        Assert.Equal(UserRoles.Admin, admin.Role);
        Assert.Equal("System Admin", admin.Name);
        Assert.Equal("admin01", admin.Code);
        Assert.Equal("admin01@uniway.test", admin.Email);
        Assert.Equal("Active", admin.Status);
    }

    [Fact]
    public async Task GetAllUsers_StudentLatestAcademicHistory_AppliesTieBreakingAndFallbackRules()
    {
        await using var factory = new AdminUsersTestWebApplicationFactory();

        var adminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var progCsId = Guid.NewGuid().ToString();
        var progAiId = Guid.NewGuid().ToString();
        var progDsId = Guid.NewGuid().ToString();

        var studentOpenEndDateId = Guid.NewGuid().ToString();
        var studentLatestStartId = Guid.NewGuid().ToString();
        var studentYearTieBreakId = Guid.NewGuid().ToString();
        var studentFallbackId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_hist", "Admin", UserRoles.Admin));
            db.Admins.Add(new Admin { AdminUserId = adminId });

            db.Users.Add(CreateUser(doctorId, "doc_prog", "Doctor", UserRoles.Doctor));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorId, DoctorCode = "DOC-HIST-1", IsAdvisor = true });

            db.Programs.AddRange(
                new ProgramEntity { ProgramId = progCsId, ProgramName = "Computer Science", DoctorUserId = doctorId },
                new ProgramEntity { ProgramId = progAiId, ProgramName = "Artificial Intelligence", DoctorUserId = doctorId },
                new ProgramEntity { ProgramId = progDsId, ProgramName = "Data Science", DoctorUserId = doctorId });

            // 1. EndDate IS NULL beats non-null EndDate while preserving historical records.
            SeedStudent(db, studentOpenEndDateId, "stu_open", "STU-OPEN", "3");
            db.StudentAcademicHistories.AddRange(
                new StudentAcademicHistory
                {
                    HistoryId = "H1",
                    FacultyStudentUserId = studentOpenEndDateId,
                    ProgramId = progCsId,
                    AcademicYear = "2026/2027",
                    StartDate = new DateOnly(2026, 9, 1),
                    EndDate = null
                },
                new StudentAcademicHistory
                {
                    HistoryId = "H2",
                    FacultyStudentUserId = studentOpenEndDateId,
                    ProgramId = progAiId,
                    AcademicYear = "2024/2025",
                    StartDate = new DateOnly(2024, 9, 1),
                    EndDate = new DateOnly(2025, 6, 1)
                });

            // 2. When all EndDates are non-null, latest StartDate wins.
            SeedStudent(db, studentLatestStartId, "stu_start", "STU-START", "2");
            db.StudentAcademicHistories.AddRange(
                new StudentAcademicHistory
                {
                    HistoryId = "H3",
                    FacultyStudentUserId = studentLatestStartId,
                    ProgramId = progCsId,
                    AcademicYear = "2023/2024",
                    StartDate = new DateOnly(2023, 9, 1),
                    EndDate = new DateOnly(2024, 6, 1)
                },
                new StudentAcademicHistory
                {
                    HistoryId = "H4",
                    FacultyStudentUserId = studentLatestStartId,
                    ProgramId = progDsId,
                    AcademicYear = "2024/2025",
                    StartDate = new DateOnly(2024, 9, 1),
                    EndDate = new DateOnly(2025, 6, 1)
                });

            // 3. When EndDate nullability and StartDate match, AcademicYear breaks the tie.
            SeedStudent(db, studentYearTieBreakId, "stu_year", "STU-YEAR", "4");
            db.StudentAcademicHistories.AddRange(
                new StudentAcademicHistory
                {
                    HistoryId = "H5",
                    FacultyStudentUserId = studentYearTieBreakId,
                    ProgramId = progCsId,
                    AcademicYear = "2025/2026",
                    StartDate = new DateOnly(2025, 9, 1),
                    EndDate = null
                },
                new StudentAcademicHistory
                {
                    HistoryId = "H6",
                    FacultyStudentUserId = studentYearTieBreakId,
                    ProgramId = progAiId,
                    AcademicYear = "2026/2027",
                    StartDate = new DateOnly(2025, 9, 1),
                    EndDate = null
                });

            // 4. Student without academic history does NOT confuse StudentAcademic with AcademicYear;
            //    invalid text label like "Level 3" is rejected as null for StudentAcademic.
            SeedStudent(db, studentFallbackId, "stu_fallback", "STU-FALLBACK", "Level 3");
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var response = await client.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<AdminUsersListDto>(JsonOptions);
        Assert.NotNull(payload);

        var s1 = Assert.Single(payload.Students, s => s.UserId == studentOpenEndDateId);
        Assert.Equal("Computer Science", s1.Department);
        Assert.Equal(3, s1.StudentAcademic);
        Assert.Equal("2026/2027", s1.AcademicYear);

        var s2 = Assert.Single(payload.Students, s => s.UserId == studentLatestStartId);
        Assert.Equal("Data Science", s2.Department);
        Assert.Equal(2, s2.StudentAcademic);
        Assert.Equal("2024/2025", s2.AcademicYear);

        var s3 = Assert.Single(payload.Students, s => s.UserId == studentYearTieBreakId);
        Assert.Equal("Artificial Intelligence", s3.Department);
        Assert.Equal(4, s3.StudentAcademic);
        Assert.Equal("2026/2027", s3.AcademicYear);

        var s4 = Assert.Single(payload.Students, s => s.UserId == studentFallbackId);
        Assert.Null(s4.Department);
        Assert.Null(s4.StudentAcademic);
        Assert.Null(s4.AcademicYear);
    }

    private static void SeedStudent(
        UniWayDbContext db,
        string userId,
        string username,
        string studentCode,
        string? studentAcademic)
    {
        db.Users.Add(CreateUser(userId, username, $"Student {username}", UserRoles.Student));
        db.Students.Add(new Student { StudentUserId = userId });
        db.FacultyStudents.Add(new FacultyStudent
        {
            FacultyStudentUserId = userId,
            StudentCode = studentCode,
            StudentAcademic = studentAcademic
        });
    }

    private static User CreateUser(
        string userId,
        string username,
        string fullName,
        string role,
        bool isActive = true,
        string? nationalId = null) => new()
        {
            UserId = userId,
            Username = username,
            Email = $"{username}@uniway.test",
            FullName = fullName,
            Role = role,
            PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
            NationalId = nationalId ?? $"NID-{userId[..8]}",
            IsActive = isActive,
            CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        };

    private sealed class AdminUsersTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAdminUsersTests_{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Jwt:Secret", TestJwtSecret);
            builder.UseSetting("Jwt:Issuer", "UniWay");
            builder.UseSetting("Jwt:Audience", "UniWayClients");
            builder.UseSetting("Jwt:AccessTokenMinutes", "15");
            builder.UseSetting("RefreshToken:LifetimeDays", "30");
            builder.UseSetting("SeedDevAccounts", "false");

            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = TestJwtSecret,
                    ["Jwt:Issuer"] = "UniWay",
                    ["Jwt:Audience"] = "UniWayClients",
                    ["Jwt:AccessTokenMinutes"] = "15",
                    ["RefreshToken:LifetimeDays"] = "30",
                    ["SeedDevAccounts"] = "false"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<UniWayDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<UniWayDbContext>>();
                services.RemoveAll<UniWayDbContext>();

                services.AddDbContext<UniWayDbContext>(options =>
                    options.UseInMemoryDatabase(_databaseName));

                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    options.TokenValidationParameters.IssuerSigningKey =
                        new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtSecret));
                });
            });
        }

        public async Task SeedAsync(Action<UniWayDbContext> seedAction)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            seedAction(db);
            await db.SaveChangesAsync();
        }

        public HttpClient CreateAuthenticatedClient(string userId, string role)
        {
            using var scope = Services.CreateScope();
            var jwtService = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
            var token = jwtService.GenerateAccessToken(userId, role).Token;

            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }
}
