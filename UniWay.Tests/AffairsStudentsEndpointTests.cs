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
using UniWay.Application.Features.Students;
using UniWay.Application.Features.Students.DTOs;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;
using ProgramEntity = UniWay.Infrastructure.Persistence.Entities.Program;

namespace UniWay.Tests;

public sealed class AffairsStudentsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> ExpectedSevenJsonFields = new(StringComparer.Ordinal)
    {
        "fullName",
        "studentCode",
        "department",
        "email",
        "phoneNumber",
        "studentAcademic",
        "academicYear"
    };

    [Fact]
    public async Task GetAllStudents_AffairsUser_ReturnsActiveAndInactiveEnrolledStudentsWithExactSevenFieldsOnly()
    {
        await using var factory = new AffairsStudentsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var doctorAdminId = Guid.NewGuid().ToString();
        var adminId = Guid.NewGuid().ToString();
        var activeStudentId = Guid.NewGuid().ToString();
        var inactiveStudentId = Guid.NewGuid().ToString();
        var unenrolledStudentId = Guid.NewGuid().ToString();
        var applicantId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            // Authorized Affairs user
            db.Users.Add(CreateUser(affairsId, "affairs01", "Affairs Officer", "affairs01@uniway.test", UserRoles.Affairs, "01000000001", "NID-AFF-01", true));
            db.StudentAffairs.Add(new StudentAffair { AffairsUserId = affairsId, EmployeeNumber = "EMP-AFF-01", JobTitle = "Officer" });

            // Non-student roles (must be excluded)
            db.Users.Add(CreateUser(doctorId, "doctor01", "Dr. Ahmed", "doctor01@uniway.test", UserRoles.Doctor, "01000000002", "NID-DOC-01", true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorId, DoctorCode = "DOC-001", IsAdvisor = true, Specialization = "CS" });

            db.Users.Add(CreateUser(doctorAdminId, "doctoradmin01", "Dr. Admin", "doctoradmin01@uniway.test", UserRoles.DoctorAdmin, "01000000003", "NID-DAD-01", true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorAdminId, DoctorCode = "DOC-002", IsAdvisor = true, Specialization = "IT" });

            db.Users.Add(CreateUser(adminId, "admin01", "System Admin", "admin01@uniway.test", UserRoles.Admin, "01000000004", "NID-ADM-01", true));
            db.Admins.Add(new Admin { AdminUserId = adminId });

            // Programs
            db.Programs.Add(new ProgramEntity { ProgramId = "PROG-CS", ProgramName = "Computer Science", DoctorUserId = doctorId });
            db.Programs.Add(new ProgramEntity { ProgramId = "PROG-IS", ProgramName = "Information Systems", DoctorUserId = doctorAdminId });

            // 1. Active enrolled student with multiple history records (latest EndDate IS NULL should win)
            db.Users.Add(CreateUser(activeStudentId, "student01", "Ahmed Tarek", "ahmed@uniway.test", UserRoles.Student, "01012345678", "30501011234567", true));
            db.Students.Add(new Student { StudentUserId = activeStudentId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = activeStudentId,
                StudentCode = "STU-2026-001",
                StudentAcademic = "3",
                AdmissionDate = new DateOnly(2023, 9, 1),
                AcademicRecordPath = "uploads/academic-records/secret.pdf"
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-01",
                FacultyStudentUserId = activeStudentId,
                ProgramId = "PROG-IS",
                AcademicYear = "2024/2025",
                StartDate = new DateOnly(2024, 9, 1),
                EndDate = new DateOnly(2025, 6, 30)
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-02",
                FacultyStudentUserId = activeStudentId,
                ProgramId = "PROG-CS",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });

            // 2. Inactive enrolled student (must STILL be returned) with two closed histories (latest StartDate should win)
            db.Users.Add(CreateUser(inactiveStudentId, "student02", "Mona Adel", "mona@uniway.test", UserRoles.Student, "01198765432", "30502021234567", false));
            db.Students.Add(new Student { StudentUserId = inactiveStudentId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = inactiveStudentId,
                StudentCode = "STU-2026-002",
                StudentAcademic = "4",
                AdmissionDate = new DateOnly(2022, 9, 1)
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-03",
                FacultyStudentUserId = inactiveStudentId,
                ProgramId = "PROG-CS",
                AcademicYear = "2023/2024",
                StartDate = new DateOnly(2023, 9, 1),
                EndDate = new DateOnly(2024, 6, 30)
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-04",
                FacultyStudentUserId = inactiveStudentId,
                ProgramId = "PROG-IS",
                AcademicYear = "2025/2026",
                StartDate = new DateOnly(2025, 9, 1),
                EndDate = new DateOnly(2026, 6, 30)
            });

            // 3. Student account WITHOUT FacultyStudents row (not enrolled -> must be excluded)
            db.Users.Add(CreateUser(unenrolledStudentId, "student_pending", "Unenrolled Student", "pending@uniway.test", UserRoles.Student, "01200000000", "30503031234567", true));
            db.Students.Add(new Student { StudentUserId = unenrolledStudentId });

            // 4. High-school applicant_student (must be excluded)
            db.Users.Add(new User
            {
                UserId = applicantId,
                FullName = "High School Applicant",
                NationalId = "30604041234567",
                Role = UserRoles.ApplicantStudent,
                IsActive = false,
                Username = null,
                Email = null,
                PasswordHash = null,
                CreatedAt = DateTime.UtcNow
            });
            db.Students.Add(new Student { StudentUserId = applicantId });
            db.Applicants.Add(new Applicant { ApplicantUserId = applicantId });
        });

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var response = await affairsClient.GetAsync("/api/affairs/students");
        var rawJson = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // Verify no sensitive fields or excluded identities leak anywhere in raw JSON.
        Assert.DoesNotContain("HASHED-VALUE", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("30501011234567", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("30502021234567", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain(activeStudentId, rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret.pdf", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("High School Applicant", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Unenrolled Student", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("Dr. Ahmed", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("System Admin", rawJson, StringComparison.Ordinal);

        // Strictly verify every returned JSON object has ONLY the 7 allowed fields.
        using (var doc = JsonDocument.Parse(rawJson))
        {
            Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
            Assert.Equal(2, doc.RootElement.GetArrayLength());

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                var actualFields = element.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                Assert.Equal(ExpectedSevenJsonFields, actualFields);
            }
        }

        var students = JsonSerializer.Deserialize<List<AffairsStudentListItemDto>>(rawJson, JsonOptions);
        Assert.NotNull(students);
        Assert.Equal(2, students.Count);

        var ahmed = Assert.Single(students, s => s.StudentCode == "STU-2026-001");
        Assert.Equal("Ahmed Tarek", ahmed.FullName);
        Assert.Equal("Computer Science", ahmed.Department);
        Assert.Equal("ahmed@uniway.test", ahmed.Email);
        Assert.Equal("01012345678", ahmed.PhoneNumber);
        Assert.Equal(3, ahmed.StudentAcademic);
        Assert.Equal("2026/2027", ahmed.AcademicYear);

        var mona = Assert.Single(students, s => s.StudentCode == "STU-2026-002");
        Assert.Equal("Mona Adel", mona.FullName);
        Assert.Equal("Information Systems", mona.Department);
        Assert.Equal("mona@uniway.test", mona.Email);
        Assert.Equal("01198765432", mona.PhoneNumber);
        Assert.Equal(4, mona.StudentAcademic);
        Assert.Equal("2025/2026", mona.AcademicYear);
    }

    [Fact]
    public async Task GetAllStudents_MissingAcademicHistoryOrProgramOrNullableFields_ReturnsNullSafely()
    {
        await using var factory = new AffairsStudentsTestWebApplicationFactory();
        var affairsId = Guid.NewGuid().ToString();
        var studentNoHistoryId = Guid.NewGuid().ToString();
        var studentMissingProgramId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(affairsId, "affairs_null", "Affairs Null Check", "affairs_null@uniway.test", UserRoles.Affairs, null, "NID-AFF-02", true));
            db.StudentAffairs.Add(new StudentAffair { AffairsUserId = affairsId, EmployeeNumber = "EMP-AFF-02", JobTitle = "Officer" });

            // Enrolled student with NO academic history and nullable email/phone/level
            db.Users.Add(CreateUser(studentNoHistoryId, "student_nohist", "Karim Nabil", null, UserRoles.Student, null, "30505051234567", true));
            db.Students.Add(new Student { StudentUserId = studentNoHistoryId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = studentNoHistoryId,
                StudentCode = "STU-NULL-001",
                StudentAcademic = null
            });

            // Enrolled student with academic history whose Program reference is missing (null navigation in InMemory)
            db.Users.Add(CreateUser(studentMissingProgramId, "student_noprog", "Laila Samir", "laila@uniway.test", UserRoles.Student, "01555555555", "30506061234567", true));
            db.Students.Add(new Student { StudentUserId = studentMissingProgramId });
            db.FacultyStudents.Add(new FacultyStudent
            {
                FacultyStudentUserId = studentMissingProgramId,
                StudentCode = "STU-NULL-002",
                StudentAcademic = "2"
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-ORPHAN-PROG",
                FacultyStudentUserId = studentMissingProgramId,
                ProgramId = "PROG-MISSING",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });
        });

        using var affairsClient = factory.CreateAuthenticatedClient(affairsId, UserRoles.Affairs);
        var response = await affairsClient.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var students = await response.Content.ReadFromJsonAsync<List<AffairsStudentListItemDto>>(JsonOptions);
        Assert.NotNull(students);
        Assert.Equal(2, students.Count);

        var karim = Assert.Single(students, s => s.StudentCode == "STU-NULL-001");
        Assert.Equal("Karim Nabil", karim.FullName);
        Assert.Null(karim.Department);
        Assert.Null(karim.Email);
        Assert.Null(karim.PhoneNumber);
        Assert.Null(karim.StudentAcademic);
        Assert.Null(karim.AcademicYear);

        var laila = Assert.Single(students, s => s.StudentCode == "STU-NULL-002");
        Assert.Equal("Laila Samir", laila.FullName);
        Assert.Null(laila.Department);
        Assert.Equal("laila@uniway.test", laila.Email);
        Assert.Equal("01555555555", laila.PhoneNumber);
        Assert.Equal(2, laila.StudentAcademic);
        Assert.Equal("2026/2027", laila.AcademicYear);
    }

    [Fact]
    public async Task GetAllStudents_Unauthenticated_ReturnsUnauthorized()
    {
        await using var factory = new AffairsStudentsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Control)]
    public async Task GetAllStudents_NonAffairsRole_ReturnsForbidden(string role)
    {
        await using var factory = new AffairsStudentsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, $"user_{role}", $"User {role}", $"{role}@uniway.test", role, null, $"NID-{role}", true));
        });

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var response = await client.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAllStudents_LiveDatabaseAffairsValidation_RejectsInactiveProfilelessDemotedAndDeletedUsers()
    {
        await using var factory = new AffairsStudentsTestWebApplicationFactory();
        var inactiveId = Guid.NewGuid().ToString();
        var noProfileId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(inactiveId, "aff_inactive", "Inactive Affairs", "aff_inactive@uniway.test", UserRoles.Affairs, null, "NID-INA-1", false));
            db.StudentAffairs.Add(new StudentAffair { AffairsUserId = inactiveId, EmployeeNumber = "EMP-INA-1", JobTitle = "Officer" });

            db.Users.Add(CreateUser(noProfileId, "aff_noprof", "No Profile Affairs", "aff_noprof@uniway.test", UserRoles.Affairs, null, "NID-NOP-1", true));

            db.Users.Add(CreateUser(demotedId, "aff_demoted", "Demoted User", "aff_demoted@uniway.test", UserRoles.Doctor, null, "NID-DEM-1", true));
        });

        using var inactiveClient = factory.CreateAuthenticatedClient(inactiveId, UserRoles.Affairs);
        var inactiveResp = await inactiveClient.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.Forbidden, inactiveResp.StatusCode);
        Assert.Equal(AffairsStudentsErrorCodes.AccountDisabled, (await inactiveResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        using var noProfileClient = factory.CreateAuthenticatedClient(noProfileId, UserRoles.Affairs);
        var noProfileResp = await noProfileClient.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.Forbidden, noProfileResp.StatusCode);
        Assert.Equal(AffairsStudentsErrorCodes.AffairsProfileNotFound, (await noProfileResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Affairs);
        var demotedResp = await demotedClient.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.Forbidden, demotedResp.StatusCode);
        Assert.Equal(AffairsStudentsErrorCodes.Forbidden, (await demotedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Affairs);
        var deletedResp = await deletedClient.GetAsync("/api/affairs/students");
        Assert.Equal(HttpStatusCode.Unauthorized, deletedResp.StatusCode);
        Assert.Equal(AffairsStudentsErrorCodes.UserNotFound, (await deletedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    private static User CreateUser(
        string userId,
        string username,
        string fullName,
        string? email,
        string role,
        string? phone,
        string nationalId,
        bool isActive) => new()
    {
        UserId = userId,
        Username = username,
        FullName = fullName,
        Email = email,
        Role = role,
        Phone = phone,
        NationalId = nationalId,
        PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
        IsActive = isActive,
        CreatedAt = DateTime.UtcNow
    };

    private sealed class AffairsStudentsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAffairsStudentsTests_{Guid.NewGuid():N}";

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

        public async Task SeedAsync(Action<UniWayDbContext> action)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            action(db);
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
