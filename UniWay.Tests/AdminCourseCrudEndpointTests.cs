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

namespace UniWay.Tests;

public sealed class AdminCourseCrudEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task CourseCrud_Unauthenticated_ReturnsUnauthorized()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/admin/courses", ValidCourseRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/admin/courses/crs-1", ValidCourseRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/admin/courses/crs-1")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task CourseCrud_NonAdminRole_ReturnsForbidden(string role)
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", role, true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/courses", ValidCourseRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/admin/courses/crs-1", ValidCourseRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/admin/courses/crs-1")).StatusCode);
    }

    [Fact]
    public async Task CourseCrud_LiveDbAdminValidation_RejectsDisabledDemotedAndDeletedAdmins()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var disabledId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(disabledId, "admin_dis", UserRoles.Admin, false);
        await factory.SeedUserAsync(demotedId, "admin_dem", UserRoles.Doctor, true);

        using var disabledClient = factory.CreateAuthenticatedClient(disabledId, UserRoles.Admin);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Admin);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Admin);

        var disPost = await disabledClient.PostAsJsonAsync("/api/admin/courses", ValidCourseRequest());
        Assert.Equal(HttpStatusCode.Forbidden, disPost.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.AccountDisabled, (await disPost.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var demPut = await demotedClient.PutAsJsonAsync("/api/admin/courses/crs-1", ValidCourseRequest());
        Assert.Equal(HttpStatusCode.Forbidden, demPut.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.Forbidden, (await demPut.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delDelete = await deletedClient.DeleteAsync("/api/admin/courses/crs-1");
        Assert.Equal(HttpStatusCode.Unauthorized, delDelete.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.UserNotFound, (await delDelete.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task CreateCourse_ValidRequest_PersistsAndAppearsInGetAllCourses()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_create", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var request = new UpsertAdminCourseRequest
        {
            CourseCode = "  COMP 305  ",
            CourseName = "  Software Engineering  ",
            BelongTo = "   ",
            CreditHours = 3.5m,
            Oral = 10.00m,
            Coursework = 20.50m,
            Final = 60.00m,
            Lab = 9.50m
        };

        var createResp = await client.PostAsJsonAsync("/api/admin/courses", request);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

        var created = await createResp.Content.ReadFromJsonAsync<AdminCourseListItemDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.False(string.IsNullOrWhiteSpace(created.CourseId));
        Assert.Equal("COMP 305", created.CourseCode);
        Assert.Equal("Software Engineering", created.CourseName);
        Assert.Null(created.BelongTo);
        Assert.Equal(3.5m, created.CreditHours);
        Assert.Equal(10.00m, created.Oral);
        Assert.Equal(20.50m, created.Coursework);
        Assert.Equal(60.00m, created.Final);
        Assert.Equal(9.50m, created.Lab);
        Assert.Equal(0, created.OfferingsCount);

        // Verify existing GET /api/admin/courses returns the newly created course.
        var list = await client.GetFromJsonAsync<List<AdminCourseListItemDto>>("/api/admin/courses", JsonOptions);
        var fromGet = Assert.Single(list!);
        Assert.Equal(created.CourseId, fromGet.CourseId);
        Assert.Equal("COMP 305", fromGet.CourseCode);
    }

    [Fact]
    public async Task CreateCourse_ValidationFailures_ReturnBadRequest()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_val", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // Empty CourseCode
        var badCode = ValidCourseRequest();
        badCode.CourseCode = "   ";
        var r1 = await client.PostAsJsonAsync("/api/admin/courses", badCode);
        Assert.Equal(HttpStatusCode.BadRequest, r1.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidCourseCode, (await r1.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Overlong CourseCode (> 50)
        var longCode = ValidCourseRequest();
        longCode.CourseCode = new string('A', 51);
        var r2 = await client.PostAsJsonAsync("/api/admin/courses", longCode);
        Assert.Equal(HttpStatusCode.BadRequest, r2.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidCourseCode, (await r2.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Empty CourseName
        var badName = ValidCourseRequest();
        badName.CourseName = "";
        var r3 = await client.PostAsJsonAsync("/api/admin/courses", badName);
        Assert.Equal(HttpStatusCode.BadRequest, r3.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidCourseName, (await r3.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Overlong BelongTo (> 200)
        var longBelong = ValidCourseRequest();
        longBelong.BelongTo = new string('B', 201);
        var r4 = await client.PostAsJsonAsync("/api/admin/courses", longBelong);
        Assert.Equal(HttpStatusCode.BadRequest, r4.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidBelongTo, (await r4.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Zero or 2-decimal CreditHours (column is decimal(4,1))
        var zeroCredits = ValidCourseRequest();
        zeroCredits.CreditHours = 0m;
        var r5 = await client.PostAsJsonAsync("/api/admin/courses", zeroCredits);
        Assert.Equal(HttpStatusCode.BadRequest, r5.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidCreditHours, (await r5.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var twoDecimalCredits = ValidCourseRequest();
        twoDecimalCredits.CreditHours = 3.25m;
        var r6 = await client.PostAsJsonAsync("/api/admin/courses", twoDecimalCredits);
        Assert.Equal(HttpStatusCode.BadRequest, r6.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidCreditHours, (await r6.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Negative grade component
        var negativeLab = ValidCourseRequest();
        negativeLab.Lab = -1m;
        var r7 = await client.PostAsJsonAsync("/api/admin/courses", negativeLab);
        Assert.Equal(HttpStatusCode.BadRequest, r7.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidGradeValue, (await r7.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 3-decimal grade component (column is decimal(6,2))
        var badPrecisionFinal = ValidCourseRequest();
        badPrecisionFinal.Final = 50.125m;
        var r8 = await client.PostAsJsonAsync("/api/admin/courses", badPrecisionFinal);
        Assert.Equal(HttpStatusCode.BadRequest, r8.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.InvalidGradeValue, (await r8.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task CreateAndUpdateCourse_DuplicateCourseCode_ReturnsConflict()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_dup", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var firstResp = await client.PostAsJsonAsync("/api/admin/courses", ValidCourseRequest("COMP 101", "Intro CS"));
        Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);
        var first = await firstResp.Content.ReadFromJsonAsync<AdminCourseListItemDto>(JsonOptions);

        // Duplicate on POST (case-insensitive) -> 409 Conflict
        var dupPost = await client.PostAsJsonAsync("/api/admin/courses", ValidCourseRequest("comp 101", "Another CS"));
        Assert.Equal(HttpStatusCode.Conflict, dupPost.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.DuplicateCourseCode, (await dupPost.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Create second distinct course
        var secondResp = await client.PostAsJsonAsync("/api/admin/courses", ValidCourseRequest("COMP 102", "Data Structures"));
        Assert.Equal(HttpStatusCode.Created, secondResp.StatusCode);
        var second = await secondResp.Content.ReadFromJsonAsync<AdminCourseListItemDto>(JsonOptions);

        // Updating second course to collide with first's CourseCode -> 409 Conflict
        var dupPut = await client.PutAsJsonAsync($"/api/admin/courses/{second!.CourseId}", ValidCourseRequest("COMP 101", "Data Structures"));
        Assert.Equal(HttpStatusCode.Conflict, dupPut.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.DuplicateCourseCode, (await dupPut.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Updating first course keeping its own CourseCode -> 200 OK
        var selfPut = await client.PutAsJsonAsync($"/api/admin/courses/{first!.CourseId}", ValidCourseRequest("COMP 101", "Intro CS Updated"));
        Assert.Equal(HttpStatusCode.OK, selfPut.StatusCode);
    }

    [Fact]
    public async Task UpdateCourse_ExistingAndNonexistent_HandlesCorrectlyAndPreservesOfferings()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_upd", UserRoles.Admin, true);

        await factory.SeedAsync(db =>
        {
            db.Courses.Add(new Course
            {
                CourseId = "CRS-UPD-1",
                CourseCode = "MATH 101",
                CourseName = "Calculus I",
                BelongTo = "Math",
                CreditHours = 3.0m,
                Final = 70.00m
            });
            db.CourseOfferings.Add(new CourseOffering
            {
                OfferingId = "OFF-UPD-1",
                CourseId = "CRS-UPD-1",
                Term = "Term 1"
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var updateReq = new UpsertAdminCourseRequest
        {
            CourseCode = "MATH 101A",
            CourseName = "Calculus I Revised",
            BelongTo = "Mathematics",
            CreditHours = 4.0m,
            Oral = 5.00m,
            Coursework = 25.00m,
            Final = 70.00m,
            Lab = null
        };

        var okResp = await client.PutAsJsonAsync("/api/admin/courses/CRS-UPD-1", updateReq);
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        var updated = await okResp.Content.ReadFromJsonAsync<AdminCourseListItemDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal("CRS-UPD-1", updated.CourseId);
        Assert.Equal("MATH 101A", updated.CourseCode);
        Assert.Equal("Calculus I Revised", updated.CourseName);
        Assert.Equal("Mathematics", updated.BelongTo);
        Assert.Equal(4.0m, updated.CreditHours);
        Assert.Equal(5.00m, updated.Oral);
        Assert.Equal(25.00m, updated.Coursework);
        Assert.Equal(70.00m, updated.Final);
        Assert.Null(updated.Lab);
        Assert.Equal(1, updated.OfferingsCount);

        // Nonexistent course -> 404 Not Found
        var notFoundResp = await client.PutAsJsonAsync("/api/admin/courses/DOES-NOT-EXIST", updateReq);
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.CourseNotFound, (await notFoundResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task DeleteCourse_WithoutDependenciesSucceeds_AndWithDependenciesBlockedSafely()
    {
        await using var factory = new AdminCourseTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var studentId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_del", UserRoles.Admin, true);

        await factory.SeedAsync(db =>
        {
            db.Users.Add(new User
            {
                UserId = studentId,
                Username = "stu_del",
                Email = "stu_del@uniway.test",
                FullName = "Student Del",
                Role = UserRoles.Student,
                PasswordHash = "HASHED-VALUE",
                NationalId = "NID-STU-DEL",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            });
            db.Students.Add(new Student { StudentUserId = studentId });
            db.FacultyStudents.Add(new FacultyStudent { FacultyStudentUserId = studentId, StudentCode = "STU-DEL-1", StudentAcademic = "2" });

            // Course A: NO dependencies -> deletable
            db.Courses.Add(new Course
            {
                CourseId = "CRS-FREE",
                CourseCode = "ELEC 101",
                CourseName = "Free Elective",
                CreditHours = 2.0m
            });

            // Course B: Has CourseOffering + Enrollment -> MUST NOT be deleted
            db.Courses.Add(new Course
            {
                CourseId = "CRS-USED",
                CourseCode = "COMP 201",
                CourseName = "Algorithms",
                CreditHours = 3.0m
            });
            db.CourseOfferings.Add(new CourseOffering
            {
                OfferingId = "OFF-USED-1",
                CourseId = "CRS-USED",
                Term = "Term 1"
            });
            db.Enrollments.Add(new Enrollment
            {
                FacultyStudentUserId = studentId,
                OfferingId = "OFF-USED-1",
                Coursework = 25m,
                Final = 65m
            });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // 1. Delete nonexistent course -> 404
        var missingResp = await client.DeleteAsync("/api/admin/courses/NO-SUCH-COURSE");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.CourseNotFound, (await missingResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 2. Delete course WITHOUT dependencies -> 204 No Content
        var delFreeResp = await client.DeleteAsync("/api/admin/courses/CRS-FREE");
        Assert.Equal(HttpStatusCode.NoContent, delFreeResp.StatusCode);

        // 3. Delete course WITH dependencies -> 409 Conflict (COURSE_HAS_DEPENDENCIES)
        var delUsedResp = await client.DeleteAsync("/api/admin/courses/CRS-USED");
        Assert.Equal(HttpStatusCode.Conflict, delUsedResp.StatusCode);
        Assert.Equal(AdminCourseErrorCodes.CourseHasDependencies, (await delUsedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Verify CRS-FREE is gone, while CRS-USED, OFF-USED-1, and Enrollment remain untouched!
        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.Courses.AnyAsync(c => c.CourseId == "CRS-FREE"));
            Assert.True(await db.Courses.AnyAsync(c => c.CourseId == "CRS-USED"));
            Assert.True(await db.CourseOfferings.AnyAsync(o => o.OfferingId == "OFF-USED-1"));
            Assert.True(await db.Enrollments.AnyAsync(e => e.OfferingId == "OFF-USED-1" && e.FacultyStudentUserId == studentId));
        });

        // Verify GET /api/admin/courses reflects only CRS-USED remaining.
        var remaining = await client.GetFromJsonAsync<List<AdminCourseListItemDto>>("/api/admin/courses", JsonOptions);
        var kept = Assert.Single(remaining!);
        Assert.Equal("CRS-USED", kept.CourseId);
        Assert.Equal(1, kept.OfferingsCount);
    }

    private static UpsertAdminCourseRequest ValidCourseRequest(
        string code = "COMP 401",
        string name = "Operating Systems") => new()
    {
        CourseCode = code,
        CourseName = name,
        BelongTo = "CS",
        CreditHours = 3.0m,
        Oral = 10.00m,
        Coursework = 20.00m,
        Final = 60.00m,
        Lab = 10.00m
    };

    private sealed class AdminCourseTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAdminCourseTests_{Guid.NewGuid():N}";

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

        public Task SeedUserAsync(string userId, string username, string role, bool isActive) => SeedAsync(db =>
        {
            db.Users.Add(new User
            {
                UserId = userId,
                Username = username,
                Email = $"{username}@uniway.test",
                FullName = $"User {username}",
                Role = role,
                PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                NationalId = $"NID-{userId[..8]}",
                IsActive = isActive,
                CreatedAt = DateTime.UtcNow
            });
        });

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
