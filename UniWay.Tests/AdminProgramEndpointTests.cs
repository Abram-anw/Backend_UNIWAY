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
using UniWay.Application.Features.Admin;
using UniWay.Application.Features.Admin.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;
using ProgramEntity = UniWay.Infrastructure.Persistence.Entities.Program;

namespace UniWay.Tests;

public sealed class AdminProgramEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task ProgramEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/programs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/admin/programs", ValidRequest("doc-1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/admin/programs/prog-1")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task ProgramEndpoints_NonAdminRoles_ReturnForbidden(string role)
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", role, true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/programs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/programs", ValidRequest("doc-1"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/admin/programs/prog-1")).StatusCode);
    }

    [Fact]
    public async Task ProgramEndpoints_LiveDbAdminValidation_RejectsDisabledDemotedAndDeletedAdmins()
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        var disabledId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(disabledId, "admin_dis", UserRoles.Admin, false);
        await factory.SeedUserAsync(demotedId, "admin_dem", UserRoles.Doctor, true);

        using var disabledClient = factory.CreateAuthenticatedClient(disabledId, UserRoles.Admin);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Admin);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Admin);

        var disGet = await disabledClient.GetAsync("/api/admin/programs");
        Assert.Equal(HttpStatusCode.Forbidden, disGet.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.AccountDisabled, (await disGet.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var demPost = await demotedClient.PostAsJsonAsync("/api/admin/programs", ValidRequest("doc-1"));
        Assert.Equal(HttpStatusCode.Forbidden, demPost.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.Forbidden, (await demPost.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delDelete = await deletedClient.DeleteAsync("/api/admin/programs/prog-1");
        Assert.Equal(HttpStatusCode.Unauthorized, delDelete.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.UserNotFound, (await delDelete.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task GetAndCreatePrograms_ValidRequests_ReturnAllProgramsAndPersistNewProgram()
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var doctorAdminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(adminId, "admin_prog", UserRoles.Admin, true);
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorId, "doc01", "Dr. Ahmed", UserRoles.Doctor, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorId, DoctorCode = "DOC-001", IsAdvisor = true, Specialization = "CS" });

            db.Users.Add(CreateUser(doctorAdminId, "docadmin01", "Dr. Mona", UserRoles.DoctorAdmin, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorAdminId, DoctorCode = "DOC-002", IsAdvisor = true, Specialization = "AI" });

            db.Users.Add(CreateUser(studentId, "stu01", "Student One", UserRoles.Student, true));
            db.Students.Add(new Student { StudentUserId = studentId });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = studentId, StudentCode = "STU-001", StudentAcademic = "3" });

            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-EXISTING",
                ProgramName = "Computer Science",
                Description = "Bachelor of Computer Science",
                DoctorUserId = doctorId
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-P1",
                FacultyStudentUserId = studentId,
                ProgramId = "PROG-EXISTING",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1)
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // Create a new program with whitespace trimming and blank description -> null
        var createResp = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = "  Artificial Intelligence  ",
            Description = "   ",
            DoctorUserId = doctorAdminId
        });

        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<AdminProgramListItemDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.False(string.IsNullOrWhiteSpace(created.ProgramId));
        Assert.Equal("Artificial Intelligence", created.ProgramName);
        Assert.Null(created.Description);
        Assert.Equal(doctorAdminId, created.DoctorUserId);
        Assert.Equal("Dr. Mona", created.DoctorName);
        Assert.Equal("DOC-002", created.DoctorCode);
        Assert.Equal(1, created.DoctorsCount);
        Assert.Equal(0, created.StudentsCount);
        Assert.Equal(0, created.StudentHistoryCount);

        // GET all programs returns both existing and newly created programs
        var getResp = await client.GetAsync("/api/admin/programs");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);

        var list = await getResp.Content.ReadFromJsonAsync<List<AdminProgramListItemDto>>(JsonOptions);
        Assert.NotNull(list);
        Assert.Equal(2, list.Count);

        var cs = Assert.Single(list, p => p.ProgramId == "PROG-EXISTING");
        Assert.Equal("Computer Science", cs.ProgramName);
        Assert.Equal("Dr. Ahmed", cs.DoctorName);
        Assert.Equal("DOC-001", cs.DoctorCode);
        Assert.Equal(1, cs.DoctorsCount);
        Assert.Equal(1, cs.StudentsCount);
        Assert.Equal(1, cs.StudentHistoryCount);

        var ai = Assert.Single(list, p => p.ProgramId == created.ProgramId);
        Assert.Equal("Artificial Intelligence", ai.ProgramName);
        Assert.Equal(1, ai.DoctorsCount);
        Assert.Equal(0, ai.StudentsCount);
        Assert.Equal(0, ai.StudentHistoryCount);
    }

    [Fact]
    public async Task GetAllPrograms_CountsDistinctEnrolledStudentsAndDoctorsAccuratelyAcrossZeroOneAndMultipleStudents()
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var doctor1Id = Guid.NewGuid().ToString();
        var doctor2Id = Guid.NewGuid().ToString();
        var student1Id = Guid.NewGuid().ToString();
        var student2Id = Guid.NewGuid().ToString();
        var student3Id = Guid.NewGuid().ToString();
        var applicantId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(adminId, "admin_cnt", UserRoles.Admin, true);
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctor1Id, "doc_cnt1", "Dr. First", UserRoles.Doctor, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctor1Id, DoctorCode = "DOC-CNT-1", IsAdvisor = true });

            db.Users.Add(CreateUser(doctor2Id, "doc_cnt2", "Dr. Second", UserRoles.DoctorAdmin, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctor2Id, DoctorCode = "DOC-CNT-2", IsAdvisor = true });

            // Enrolled university students (including an inactive student — still an enrolled student)
            db.Users.Add(CreateUser(student1Id, "stu_cnt1", "Student One", UserRoles.Student, true));
            db.Students.Add(new Student { StudentUserId = student1Id });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = student1Id, StudentCode = "STU-CNT-1", StudentAcademic = "3" });

            db.Users.Add(CreateUser(student2Id, "stu_cnt2", "Student Two", UserRoles.Student, false));
            db.Students.Add(new Student { StudentUserId = student2Id });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = student2Id, StudentCode = "STU-CNT-2", StudentAcademic = "2" });

            db.Users.Add(CreateUser(student3Id, "stu_cnt3", "Student Three", UserRoles.Student, true));
            db.Students.Add(new Student { StudentUserId = student3Id });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = student3Id, StudentCode = "STU-CNT-3", StudentAcademic = "1" });

            // High-school applicant (not enrolled in FacultyStudents -> never counted)
            db.Users.Add(new User
            {
                UserId = applicantId,
                FullName = "Applicant Only",
                NationalId = "30709091234567",
                Role = UserRoles.ApplicantStudent,
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            });
            db.Students.Add(new Student { StudentUserId = applicantId });
            db.Applicants.Add(new Applicant { ApplicantUserId = applicantId });

            // Program 1: Zero students
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-ZERO",
                ProgramName = "Data Science",
                Description = "Zero students enrolled",
                DoctorUserId = doctor1Id
            });

            // Program 2: One distinct student
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-ONE",
                ProgramName = "Information Systems",
                Description = "One student enrolled",
                DoctorUserId = doctor2Id
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-ONE-1",
                FacultyStudentUserId = student3Id,
                ProgramId = "PROG-ONE",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1)
            });

            // Program 3: Two distinct students, where student1 has TWO history records in the same Program
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-MULTI",
                ProgramName = "Computer Science",
                Description = "Multiple students with repeated history",
                DoctorUserId = doctor1Id
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-MULTI-1",
                FacultyStudentUserId = student1Id,
                ProgramId = "PROG-MULTI",
                AcademicYear = "2024/2025",
                StartDate = new DateOnly(2024, 9, 1),
                EndDate = new DateOnly(2025, 6, 30)
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-MULTI-2",
                FacultyStudentUserId = student1Id,
                ProgramId = "PROG-MULTI",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-MULTI-3",
                FacultyStudentUserId = student2Id,
                ProgramId = "PROG-MULTI",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = null
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);
        var resp = await client.GetAsync("/api/admin/programs");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var programs = await resp.Content.ReadFromJsonAsync<List<AdminProgramListItemDto>>(JsonOptions);
        Assert.NotNull(programs);
        Assert.Equal(3, programs.Count);

        var zero = Assert.Single(programs, p => p.ProgramId == "PROG-ZERO");
        Assert.Equal("Data Science", zero.ProgramName);
        Assert.Equal("Zero students enrolled", zero.Description);
        Assert.Equal(doctor1Id, zero.DoctorUserId);
        Assert.Equal("Dr. First", zero.DoctorName);
        Assert.Equal("DOC-CNT-1", zero.DoctorCode);
        Assert.Equal(1, zero.DoctorsCount);
        Assert.Equal(0, zero.StudentsCount);
        Assert.Equal(0, zero.StudentHistoryCount);

        var one = Assert.Single(programs, p => p.ProgramId == "PROG-ONE");
        Assert.Equal("Dr. Second", one.DoctorName);
        Assert.Equal("DOC-CNT-2", one.DoctorCode);
        Assert.Equal(1, one.DoctorsCount);
        Assert.Equal(1, one.StudentsCount);
        Assert.Equal(1, one.StudentHistoryCount);

        var multi = Assert.Single(programs, p => p.ProgramId == "PROG-MULTI");
        Assert.Equal("Dr. First", multi.DoctorName);
        Assert.Equal(1, multi.DoctorsCount);
        Assert.Equal(2, multi.StudentsCount);        // 2 distinct students, NOT 3 history rows!
        Assert.Equal(3, multi.StudentHistoryCount);  // Total history rows preserved
    }

    [Fact]
    public async Task CreateProgram_ValidationFailuresMissingDoctorAndDuplicateName_ReturnExpectedErrors()
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(adminId, "admin_pval", UserRoles.Admin, true);
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorId, "doc_val", "Dr. Valid", UserRoles.Doctor, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorId, DoctorCode = "DOC-VAL-1", IsAdvisor = true });
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-DUP",
                ProgramName = "Information Systems",
                DoctorUserId = doctorId
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // Empty ProgramName -> 400
        var r1 = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = "   ",
            DoctorUserId = doctorId
        });
        Assert.Equal(HttpStatusCode.BadRequest, r1.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.InvalidProgramName, (await r1.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Overlong ProgramName (> 200) -> 400
        var r2 = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = new string('P', 201),
            DoctorUserId = doctorId
        });
        Assert.Equal(HttpStatusCode.BadRequest, r2.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.InvalidProgramName, (await r2.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Overlong Description (> 1000) -> 400
        var r3 = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = "Data Science",
            Description = new string('D', 1001),
            DoctorUserId = doctorId
        });
        Assert.Equal(HttpStatusCode.BadRequest, r3.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.InvalidDescription, (await r3.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Empty DoctorUserId -> 400
        var r4 = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = "Data Science",
            DoctorUserId = ""
        });
        Assert.Equal(HttpStatusCode.BadRequest, r4.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.InvalidDoctorUserId, (await r4.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Nonexistent DoctorUserId -> 404 DOCTOR_NOT_FOUND
        var r5 = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = "Data Science",
            DoctorUserId = "DOES-NOT-EXIST-DOC"
        });
        Assert.Equal(HttpStatusCode.NotFound, r5.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.DoctorNotFound, (await r5.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Duplicate ProgramName (case-insensitive) -> 409 DUPLICATE_PROGRAM_NAME
        var r6 = await client.PostAsJsonAsync("/api/admin/programs", new CreateAdminProgramRequest
        {
            ProgramName = "information systems",
            DoctorUserId = doctorId
        });
        Assert.Equal(HttpStatusCode.Conflict, r6.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.DuplicateProgramName, (await r6.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task DeleteProgram_WithoutDependenciesSucceeds_AndWithStudentAcademicHistoryBlockedSafely()
    {
        await using var factory = new AdminProgramTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(adminId, "admin_pdel", UserRoles.Admin, true);
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorId, "doc_pdel", "Dr. Del", UserRoles.Doctor, true));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorId, DoctorCode = "DOC-DEL-1", IsAdvisor = true });

            db.Users.Add(CreateUser(studentId, "stu_pdel", "Student Del", UserRoles.Student, true));
            db.Students.Add(new Student { StudentUserId = studentId });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = studentId, StudentCode = "STU-PDEL-1", StudentAcademic = "2" });

            // Program A: No references -> deletable
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-FREE",
                ProgramName = "Cybersecurity",
                DoctorUserId = doctorId
            });

            // Program B: Referenced by StudentAcademicHistory -> MUST NOT be deleted
            db.Programs.Add(new ProgramEntity
            {
                ProgramId = "PROG-USED",
                ProgramName = "Computer Science",
                DoctorUserId = doctorId
            });
            db.StudentAcademicHistories.Add(new StudentAcademicHistory
            {
                HistoryId = "HIST-USED-1",
                FacultyStudentUserId = studentId,
                ProgramId = "PROG-USED",
                AcademicYear = "2026/2027",
                StartDate = new DateOnly(2026, 9, 1)
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // 1. Delete nonexistent Program -> 404 PROGRAM_NOT_FOUND
        var notFoundResp = await client.DeleteAsync("/api/admin/programs/PROG-MISSING");
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.ProgramNotFound, (await notFoundResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 2. Delete unreferenced Program -> 204 No Content
        var okDelResp = await client.DeleteAsync("/api/admin/programs/PROG-FREE");
        Assert.Equal(HttpStatusCode.NoContent, okDelResp.StatusCode);

        // 3. Delete referenced Program -> 409 Conflict (PROGRAM_HAS_DEPENDENCIES)
        var blockedResp = await client.DeleteAsync("/api/admin/programs/PROG-USED");
        Assert.Equal(HttpStatusCode.Conflict, blockedResp.StatusCode);
        Assert.Equal(AdminProgramErrorCodes.ProgramHasDependencies, (await blockedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Verify PROG-FREE is deleted, while PROG-USED and HIST-USED-1 remain untouched!
        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.Programs.AnyAsync(p => p.ProgramId == "PROG-FREE"));
            Assert.True(await db.Programs.AnyAsync(p => p.ProgramId == "PROG-USED"));
            Assert.True(await db.StudentAcademicHistories.AnyAsync(h => h.HistoryId == "HIST-USED-1" && h.ProgramId == "PROG-USED"));
        });
    }

    private static CreateAdminProgramRequest ValidRequest(string doctorUserId) => new()
    {
        ProgramName = "Software Engineering",
        Description = "Bachelor of Software Engineering",
        DoctorUserId = doctorUserId
    };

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

    private sealed class AdminProgramTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAdminProgramTests_{Guid.NewGuid():N}";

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

        public async Task VerifyDatabaseAsync(Func<UniWayDbContext, Task> verifyAction)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UniWayDbContext>();
            await verifyAction(db);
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
