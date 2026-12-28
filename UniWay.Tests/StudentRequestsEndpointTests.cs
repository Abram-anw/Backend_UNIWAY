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
using UniWay.Application.Features.StudentAffairs.Requests;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class StudentRequestsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task StudentReadEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new StudentRequestsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/student/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/student/requests/req-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/student/requests/track/REQ-2026-ABCDEFGH")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Control)]
    public async Task StudentReadEndpoints_NonStudentRoles_ReturnForbidden(string role)
    {
        await using var factory = new StudentRequestsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", $"User {role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/requests/req-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/requests/track/REQ-2026-ABCDEFGH")).StatusCode);
    }

    [Fact]
    public async Task StudentReadEndpoints_InactiveNoProfileDemotedAndDeletedUsers_AreRejected()
    {
        await using var factory = new StudentRequestsTestWebApplicationFactory();
        var inactiveId = Guid.NewGuid().ToString();
        var noProfileId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(inactiveId, "stu_dis", "Disabled Student", "STU-DIS", isActive: false);
        await factory.SeedUserAsync(noProfileId, "stu_noprof", "No Profile Student", UserRoles.Student, isActive: true);
        await factory.SeedUserAsync(demotedId, "stu_dem", "Demoted Student", UserRoles.Affairs, isActive: true);

        using var inactiveClient = factory.CreateAuthenticatedClient(inactiveId, UserRoles.Student);
        using var noProfileClient = factory.CreateAuthenticatedClient(noProfileId, UserRoles.Student);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Student);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Student);

        foreach (var route in new[] { "/api/student/requests", "/api/student/requests/req-1", "/api/student/requests/track/REQ-1" })
        {
            var r1 = await inactiveClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, r1.StatusCode);
            Assert.Equal(AffairsRequestErrorCodes.AccountDisabled, (await r1.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

            var r2 = await noProfileClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, r2.StatusCode);
            Assert.Equal(AffairsRequestErrorCodes.StudentProfileNotFound, (await r2.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

            var r3 = await demotedClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, r3.StatusCode);
            Assert.Equal(AffairsRequestErrorCodes.Forbidden, (await r3.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

            var r4 = await deletedClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, r4.StatusCode);
            Assert.Equal(AffairsRequestErrorCodes.UserNotFound, (await r4.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
        }
    }

    [Fact]
    public async Task ListMyRequests_ReturnsOnlyOwnOrderedRequestsSupportsStatusFilteringAndEmptyHistory()
    {
        await using var factory = new StudentRequestsTestWebApplicationFactory();
        var stu1 = Guid.NewGuid().ToString();
        var stu2 = Guid.NewGuid().ToString();
        var stuEmpty = Guid.NewGuid().ToString();
        var affId = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(stu1, "stu1", "Student One", "STU-001");
        await factory.SeedFacultyStudentAsync(stu2, "stu2", "Student Two", "STU-002");
        await factory.SeedFacultyStudentAsync(stuEmpty, "stu3", "Student Empty", "STU-003");
        await factory.SeedAffairsAsync(affId, "aff1", "Internal Officer", "EMP-INT-1");

        var t1 = new DateTime(2026, 10, 1, 10, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 10, 2, 10, 0, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2026, 10, 3, 10, 0, 0, DateTimeKind.Utc);

        await factory.SeedAsync(db =>
        {
            db.Requests.AddRange(
                CreateRequest("REQ-P", "REQ-2026-PEND0001", "Enrollment Certificate", RequestConstants.StatusPending, t1, 50m),
                CreateRequest("REQ-A", "REQ-2026-APPR0001", "Official Transcript", RequestConstants.StatusApproved, t2, 100m, updatedAt: t2.AddHours(2)),
                CreateRequest("REQ-R", "REQ-2026-REJT0001", "Transfer Form", RequestConstants.StatusRejected, t3, 25m, updatedAt: t3.AddHours(1), rejectionReason: "Missing document."),
                CreateRequest("REQ-OTHER", "REQ-2026-OTHR0001", "Other Student Request", RequestConstants.StatusPending, t3.AddHours(5), 0m));

            db.RequestReviews.AddRange(
                new RequestReview { RequestId = "REQ-P", FacultyStudentUserId = stu1, AffairsUserId = null },
                new RequestReview { RequestId = "REQ-A", FacultyStudentUserId = stu1, AffairsUserId = affId },
                new RequestReview { RequestId = "REQ-R", FacultyStudentUserId = stu1, AffairsUserId = affId },
                new RequestReview { RequestId = "REQ-OTHER", FacultyStudentUserId = stu2, AffairsUserId = affId });
        });

        using var client1 = factory.CreateAuthenticatedClient(stu1, UserRoles.Student);
        using var clientEmpty = factory.CreateAuthenticatedClient(stuEmpty, UserRoles.Student);

        // Student 1 sees ONLY their 3 requests ordered by CreatedAt descending, with zero internal Affairs info
        var listResp = await client1.GetAsync("/api/student/requests");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var rawJson = await listResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Internal Officer", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain("EMP-INT-1", rawJson, StringComparison.Ordinal);
        Assert.DoesNotContain(affId, rawJson, StringComparison.Ordinal);

        var list = JsonSerializer.Deserialize<List<StudentRequestListItemDto>>(rawJson, JsonOptions);
        Assert.NotNull(list);
        Assert.Equal(3, list.Count);
        Assert.Equal(new[] { "REQ-R", "REQ-A", "REQ-P" }, list.Select(r => r.RequestId).ToArray());
        Assert.DoesNotContain(list, r => r.RequestId == "REQ-OTHER");

        // Status filtering: Pending, Approved, Rejected
        var pending = await client1.GetFromJsonAsync<List<StudentRequestListItemDto>>("/api/student/requests?status=pending", JsonOptions);
        Assert.Single(pending!, r => r.RequestId == "REQ-P");

        var approved = await client1.GetFromJsonAsync<List<StudentRequestListItemDto>>("/api/student/requests?status=Approved", JsonOptions);
        Assert.Single(approved!, r => r.RequestId == "REQ-A");

        var rejected = await client1.GetFromJsonAsync<List<StudentRequestListItemDto>>("/api/student/requests?status=REJECTED", JsonOptions);
        Assert.Single(rejected!, r => r.RequestId == "REQ-R");

        // Invalid status filter -> 400 INVALID_STATUS_FILTER
        var invalidStatusResp = await client1.GetAsync("/api/student/requests?status=Cancelled");
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatusResp.StatusCode);
        Assert.Equal(AffairsRequestErrorCodes.InvalidStatusFilter, (await invalidStatusResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Empty history returns empty array
        var emptyResp = await clientEmpty.GetFromJsonAsync<List<StudentRequestListItemDto>>("/api/student/requests", JsonOptions);
        Assert.NotNull(emptyResp);
        Assert.Empty(emptyResp);
    }

    [Fact]
    public async Task GetDetailsAndTrackByCode_EnforceOwnershipExposeRejectionReasonOnlyWhenRejectedAndHidePaths()
    {
        await using var factory = new StudentRequestsTestWebApplicationFactory();
        var stu1 = Guid.NewGuid().ToString();
        var stu2 = Guid.NewGuid().ToString();
        var affId = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(stu1, "stu_d1", "Student One", "STU-D1");
        await factory.SeedFacultyStudentAsync(stu2, "stu_d2", "Student Two", "STU-D2");
        await factory.SeedAffairsAsync(affId, "aff_d1", "Secret Officer", "EMP-SEC");

        var now = new DateTime(2026, 10, 5, 12, 0, 0, DateTimeKind.Utc);
        await factory.SeedAsync(db =>
        {
            db.Requests.AddRange(
                CreateRequest("REQ-OWN-REJ", "REQ-2026-OWNREJ01", "Grade Appeal", RequestConstants.StatusRejected, now, 50m, updatedAt: now.AddHours(3), rejectionReason: "Incomplete receipt."),
                CreateRequest("REQ-OWN-APP", "REQ-2026-OWNAPP01", "Enrollment Proof", RequestConstants.StatusApproved, now, 20m, updatedAt: now.AddHours(1), rejectionReason: "Stale note must be null"),
                CreateRequest("REQ-STU2", "REQ-2026-STU20001", "Private Request", RequestConstants.StatusRejected, now, 75m, updatedAt: now.AddHours(1), rejectionReason: "Private reason."));

            db.RequestReviews.AddRange(
                new RequestReview { RequestId = "REQ-OWN-REJ", FacultyStudentUserId = stu1, AffairsUserId = affId },
                new RequestReview { RequestId = "REQ-OWN-APP", FacultyStudentUserId = stu1, AffairsUserId = affId },
                new RequestReview { RequestId = "REQ-STU2", FacultyStudentUserId = stu2, AffairsUserId = affId });

            db.RequestDocuments.Add(new RequestDocument
            {
                RequestDocumentId = "DOC-OWN-1",
                RequestId = "REQ-OWN-REJ",
                FileUrl = @"C:\server\private\receipt.pdf",
                ReviewStatus = "Rejected",
                UploadedAt = now
            });
        });

        using var client1 = factory.CreateAuthenticatedClient(stu1, UserRoles.Student);

        // 1. Own rejected request by ID: returns RejectionReason & safe doc metadata, hides physical path & staff info
        var rejResp = await client1.GetAsync("/api/student/requests/REQ-OWN-REJ");
        Assert.Equal(HttpStatusCode.OK, rejResp.StatusCode);
        var rejRaw = await rejResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(@"C:\server\private\receipt.pdf", rejRaw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Secret Officer", rejRaw, StringComparison.Ordinal);
        Assert.DoesNotContain(affId, rejRaw, StringComparison.Ordinal);

        var rejDto = JsonSerializer.Deserialize<StudentRequestDetailDto>(rejRaw, JsonOptions);
        Assert.NotNull(rejDto);
        Assert.Equal("REQ-OWN-REJ", rejDto.RequestId);
        Assert.Equal("REQ-2026-OWNREJ01", rejDto.TrackingCode);
        Assert.Equal(RequestConstants.StatusRejected, rejDto.Status);
        Assert.Equal("Incomplete receipt.", rejDto.RejectionReason);
        Assert.Equal(50m, rejDto.Price);
        var doc = Assert.Single(rejDto.Documents);
        Assert.Equal("DOC-OWN-1", doc.RequestDocumentId);
        Assert.True(doc.HasFile);

        // 2. Own approved request by ID: RejectionReason is guaranteed null when status != Rejected
        var appDto = await client1.GetFromJsonAsync<StudentRequestDetailDto>("/api/student/requests/REQ-OWN-APP", JsonOptions);
        Assert.NotNull(appDto);
        Assert.Equal(RequestConstants.StatusApproved, appDto.Status);
        Assert.Null(appDto.RejectionReason);

        // 3. Track own request by tracking code (case-insensitive)
        var trackResp = await client1.GetAsync("/api/student/requests/track/req-2026-ownrej01");
        Assert.Equal(HttpStatusCode.OK, trackResp.StatusCode);
        var trackDto = await trackResp.Content.ReadFromJsonAsync<StudentRequestDetailDto>(JsonOptions);
        Assert.NotNull(trackDto);
        Assert.Equal("REQ-OWN-REJ", trackDto.RequestId);
        Assert.Equal("Incomplete receipt.", trackDto.RejectionReason);

        // 4. Another student's request by ID -> 404 Not Found (does not leak existence or data)
        var otherById = await client1.GetAsync("/api/student/requests/REQ-STU2");
        Assert.Equal(HttpStatusCode.NotFound, otherById.StatusCode);
        var otherByIdRaw = await otherById.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Private Request", otherByIdRaw, StringComparison.Ordinal);
        Assert.Equal(AffairsRequestErrorCodes.RequestNotFound, JsonSerializer.Deserialize<ProblemDetails>(otherByIdRaw, JsonOptions)?.Title);

        // 5. Another student's request by tracking code -> 404 Not Found
        var otherByTrack = await client1.GetAsync("/api/student/requests/track/REQ-2026-STU20001");
        Assert.Equal(HttpStatusCode.NotFound, otherByTrack.StatusCode);
        Assert.Equal(AffairsRequestErrorCodes.RequestNotFound, (await otherByTrack.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 6. Unknown ID and unknown tracking code -> 404 Not Found
        Assert.Equal(HttpStatusCode.NotFound, (await client1.GetAsync("/api/student/requests/REQ-UNKNOWN")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client1.GetAsync("/api/student/requests/track/REQ-UNKNOWN")).StatusCode);
    }

    [Fact]
    public async Task EndToEnd_SubmitClaimReject_StudentSeesUpdatedStatusAndRejectionReason()
    {
        await using var factory = new StudentRequestsTestWebApplicationFactory();
        var stuId = Guid.NewGuid().ToString();
        var affId = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(stuId, "stu_e2e", "Youssef Adel", "STU-E2E");
        await factory.SeedAffairsAsync(affId, "aff_e2e", "Officer E2E", "EMP-E2E");

        using var studentClient = factory.CreateAuthenticatedClient(stuId, UserRoles.Student);
        using var affairsClient = factory.CreateAuthenticatedClient(affId, UserRoles.Affairs);

        // Student submits
        var created = await (await studentClient.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto
        {
            TypeName = "Military Deferral",
            Details = "Need stamp for form 6."
        })).Content.ReadFromJsonAsync<SubmitStudentRequestResponseDto>(JsonOptions);
        Assert.NotNull(created);

        // Student sees Pending with null RejectionReason
        var beforeDecision = await studentClient.GetFromJsonAsync<StudentRequestDetailDto>($"/api/student/requests/{created!.RequestId}", JsonOptions);
        Assert.Equal(RequestConstants.StatusPending, beforeDecision!.Status);
        Assert.Null(beforeDecision.RejectionReason);

        // Affairs claims & rejects
        Assert.Equal(HttpStatusCode.OK, (await affairsClient.PostAsync($"/api/affairs/requests/{created.RequestId}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await affairsClient.PutAsJsonAsync($"/api/affairs/requests/{created.RequestId}/reject", new RejectStudentRequestDto
        {
            RejectionNote = "Please bring the stamped military form."
        })).StatusCode);

        // Student tracks by tracking code and sees Rejected + RejectionReason
        var afterDecision = await studentClient.GetFromJsonAsync<StudentRequestDetailDto>($"/api/student/requests/track/{created.TrackingCode}", JsonOptions);
        Assert.NotNull(afterDecision);
        Assert.Equal(RequestConstants.StatusRejected, afterDecision.Status);
        Assert.Equal("Please bring the stamped military form.", afterDecision.RejectionReason);
        Assert.NotNull(afterDecision.UpdatedAt);
    }

    private static Request CreateRequest(
        string id,
        string trackingCode,
        string typeName,
        string status,
        DateTime createdAt,
        decimal? price,
        DateTime? updatedAt = null,
        string? rejectionReason = null) => new()
    {
        RequestId = id,
        TrackingCode = trackingCode,
        TypeName = typeName,
        Details = $"Details for {typeName}",
        Status = status,
        Price = price,
        CreatedAt = createdAt,
        UpdatedAt = updatedAt,
        RejectionReason = rejectionReason
    };

    private sealed class StudentRequestsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayStudentRequestsTests_{Guid.NewGuid():N}";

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

        public Task SeedUserAsync(string userId, string username, string fullName, string role, bool isActive = true)
            => SeedAsync(db => db.Users.Add(new User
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
            }));

        public Task SeedFacultyStudentAsync(string userId, string username, string fullName, string studentCode, bool isActive = true)
            => SeedAsync(db =>
            {
                db.Users.Add(new User
                {
                    UserId = userId,
                    Username = username,
                    Email = $"{username}@uniway.test",
                    FullName = fullName,
                    Role = UserRoles.Student,
                    PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                    NationalId = $"NID-{userId[..8]}",
                    IsActive = isActive,
                    CreatedAt = DateTime.UtcNow
                });
                db.Students.Add(new Student { StudentUserId = userId });
                db.FacultyStudents.Add(new FacultyStudent
                {
                    FacultyStudentUserId = userId,
                    StudentCode = studentCode,
                    StudentAcademic = "3",
                    AdmissionDate = new DateOnly(2024, 9, 1)
                });
            });

        public Task SeedAffairsAsync(string userId, string username, string fullName, string employeeNumber)
            => SeedAsync(db =>
            {
                db.Users.Add(new User
                {
                    UserId = userId,
                    Username = username,
                    Email = $"{username}@uniway.test",
                    FullName = fullName,
                    Role = UserRoles.Affairs,
                    PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                    NationalId = $"NID-{userId[..8]}",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
                db.StudentAffairs.Add(new StudentAffair
                {
                    AffairsUserId = userId,
                    EmployeeNumber = employeeNumber,
                    JobTitle = "Student Affairs Officer"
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
