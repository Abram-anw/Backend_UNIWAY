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
using UniWay.Application.Features.Departments;
using UniWay.Application.Features.Departments.DTOs;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;
using ProgramEntity = UniWay.Infrastructure.Persistence.Entities.Program;

namespace UniWay.Tests;

public sealed class AdminDepartmentsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> ExpectedThreeJsonFields = new(StringComparer.Ordinal)
    {
        "departmentName",
        "usersCount",
        "studentsCount"
    };

    [Fact]
    public async Task GetAllDepartments_Unauthenticated_ReturnsUnauthorized()
    {
        await using var factory = new AdminDepartmentsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        var resp = await client.GetAsync("/api/admin/departments");
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task GetAllDepartments_NonAdminRole_ReturnsForbidden(string role)
    {
        await using var factory = new AdminDepartmentsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", role, true);

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var resp = await client.GetAsync("/api/admin/departments");
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    [Fact]
    public async Task GetAllDepartments_LiveDbAdminValidation_RejectsDisabledDemotedAndDeletedAdmins()
    {
        await using var factory = new AdminDepartmentsTestWebApplicationFactory();
        var disabledId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(disabledId, "admin_dis", UserRoles.Admin, false);
        await factory.SeedUserAsync(demotedId, "admin_dem", UserRoles.Doctor, true);

        using var disabledClient = factory.CreateAuthenticatedClient(disabledId, UserRoles.Admin);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Admin);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Admin);

        var disResp = await disabledClient.GetAsync("/api/admin/departments");
        Assert.Equal(HttpStatusCode.Forbidden, disResp.StatusCode);
        Assert.Equal(AdminDepartmentsErrorCodes.AccountDisabled, (await disResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var demResp = await demotedClient.GetAsync("/api/admin/departments");
        Assert.Equal(HttpStatusCode.Forbidden, demResp.StatusCode);
        Assert.Equal(AdminDepartmentsErrorCodes.Forbidden, (await demResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delResp = await deletedClient.GetAsync("/api/admin/departments");
        Assert.Equal(HttpStatusCode.Unauthorized, delResp.StatusCode);
        Assert.Equal(AdminDepartmentsErrorCodes.UserNotFound, (await delResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task GetAllDepartments_WhenNoProgramsExist_ReturnsEmptyArray()
    {
        await using var factory = new AdminDepartmentsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_empty", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await client.GetAsync("/api/admin/departments");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var items = await resp.Content.ReadFromJsonAsync<List<AdminDepartmentListItemDto>>(JsonOptions);
        Assert.NotNull(items);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetAllDepartments_ReturnsExactThreeFieldsWithDistinctUsersAndStudentsCounts()
    {
        await using var factory = new AdminDepartmentsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();
        var doctor1Id = Guid.NewGuid().ToString();
        var doctor2Id = Guid.NewGuid().ToString();
        var student1Id = Guid.NewGuid().ToString();
        var student2Id = Guid.NewGuid().ToString();
        var applicantId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(adminId, "admin_dep", UserRoles.Admin, true);
        await factory.SeedAsync(db =>
        {
            // Unrelated affairs user (must not inflate any department's usersCount)
            db.Users.Add(CreateUser(affairsId, "aff_dep", "Affairs Officer", UserRoles.Affairs, true));
            db.StudentAffairs.Add(new StudentAffair { AffairsUserId = affairsId, EmployeeNumber = "EMP-DEP-1" });

            // Doctors
            db.Users.Add(CreateUser(doctor1Id, "doc_dep1", "Dr. One", UserRoles.Doctor, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctor1Id, DoctorCode = "DOC-DEP-1", IsAdvisor = true });

            db.Users.Add(CreateUser(doctor2Id, "doc_dep2", "Dr. Two", UserRoles.DoctorAdmin, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctor2Id, DoctorCode = "DOC-DEP-2", IsAdvisor = true });

            // Enrolled students (active + inactive)
            db.Users.Add(CreateUser(student1Id, "stu_dep1", "Student One", UserRoles.Student, true));
            db.Students.Add(new Student { StudentUserId = student1Id });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = student1Id, StudentCode = "STU-DEP-1", StudentAcademic = "3" });

            db.Users.Add(CreateUser(student2Id, "stu_dep2", "Student Two", UserRoles.Student, false));
            db.Students.Add(new Student { StudentUserId = student2Id });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = student2Id, StudentCode = "STU-DEP-2", StudentAcademic = "2" });

            // High-school applicant (excluded)
            db.Users.Add(new User
            {
                UserId = applicantId,
                FullName = "Applicant Only",
                NationalId = "30801011234567",
                Role = UserRoles.ApplicantStudent,
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            });
            db.Students.Add(new Student { StudentUserId = applicantId });
            db.Applicants.Add(new Applicant { ApplicantUserId = applicantId });

            // Department 1: Computer Science — 1 doctor + 2 distinct students (student1 has TWO history rows -> counted once)
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-CS",
                ProgramName = "Computer Science",
                Description = "CS Program",
                DoctorUserId = doctor1Id
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "H-CS-1",
                FacultyStudentUserId = student1Id,
                ProgramId = "PROG-CS",
                AcademicYear = "2024/2025",
                StartDate = new DateOnly(2024, 9, 1),
                EndDate = new DateOnly(2025, 6, 30)
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "H-CS-2",
                FacultyStudentUserId = student1Id,
                ProgramId = "PROG-CS",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "H-CS-3",
                FacultyStudentUserId = student2Id,
                ProgramId = "PROG-CS",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });

            // Department 2: Artificial Intelligence — 0 students, 1 assigned doctor
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-AI",
                ProgramName = "Artificial Intelligence",
                Description = "AI Program",
                DoctorUserId = doctor2Id
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await client.GetAsync("/api/admin/departments");
        var rawJson = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        // Strictly verify ONLY the three requested JSON fields are exposed on every item.
        using (var doc = JsonDocument.Parse(rawJson))
        {
            Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
            Assert.Equal(2, doc.RootElement.GetArrayLength());

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                var actualFields = element.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                Assert.Equal(ExpectedThreeJsonFields, actualFields);
            }
        }

        var departments = JsonSerializer.Deserialize<List<AdminDepartmentListItemDto>>(rawJson, JsonOptions);
        Assert.NotNull(departments);
        Assert.Equal(2, departments.Count);

        var ai = Assert.Single(departments, d => d.DepartmentName == "Artificial Intelligence");
        Assert.Equal(1, ai.UsersCount);    // 1 assigned doctor + 0 students
        Assert.Equal(0, ai.StudentsCount);

        var cs = Assert.Single(departments, d => d.DepartmentName == "Computer Science");
        Assert.Equal(3, cs.UsersCount);    // 1 doctor + 2 distinct students (not 4)
        Assert.Equal(2, cs.StudentsCount); // 2 distinct students (not 3 history rows)
    }

    private static User CreateUser(string userId, string username, string fullName, string role, bool isActive) => new()
    {
        UserId = userId,
        Username = username,
        Email = $"{username}@uniway.test",
        FullName = fullName,
        Role = role,
        PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
        NationalId = $"NID-{userId[..8]}",
        IsActive = isActive,
        CreatedAt = DateTime.UtcNow
    };

    private sealed class AdminDepartmentsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAdminDeptTests_{Guid.NewGuid():N}";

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

        public Task SeedUserAsync(string userId, string username, string role, bool isActive)
            => SeedAsync(db => db.Users.Add(CreateUser(userId, username, $"User {username}", role, isActive)));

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
