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

public sealed class AffairsRequestsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Endpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "Certificate" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/requests/available")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/requests/my-assigned")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/requests/completed")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/affairs/requests/req-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/affairs/requests/req-1/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsync("/api/affairs/requests/req-1/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/affairs/requests/req-1/reject", new RejectStudentRequestDto { RejectionNote = "Incomplete." })).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Control)]
    public async Task AffairsEndpoints_NonAffairsRoles_ReturnForbidden(string role)
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", $"User {role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/requests/available")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/requests/my-assigned")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/requests/completed")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/affairs/requests/req-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/affairs/requests/req-1/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/affairs/requests/req-1/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/affairs/requests/req-1/reject", new RejectStudentRequestDto { RejectionNote = "Incomplete." })).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Control)]
    public async Task StudentSubmissionEndpoint_NonStudentRoles_ReturnForbidden(string role)
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"nonstu_{role}", $"NonStu {role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var resp = await client.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "Enrollment Proof" });
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    [Fact]
    public async Task StudentSubmission_ValidStudent_AtomicallyCreatesRequestAndUnclaimedRequestReview()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var stuId = Guid.NewGuid().ToString();
        var otherStuId = Guid.NewGuid().ToString();
        var affId = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(stuId, "stu_sub", "Ahmed Samir", "STU-SUB-01", "3");
        await factory.SeedFacultyStudentAsync(otherStuId, "stu_other", "Other Student", "STU-SUB-02", "2");
        await factory.SeedAffairsAsync(affId, "aff_sub", "Officer Sub", "EMP-SUB");

        using var studentClient = factory.CreateAuthenticatedClient(stuId, UserRoles.Student);

        // Send spoofed student/affairs IDs and status to confirm server ignores client-supplied identity/workflow fields.
        var spoofJson = JsonSerializer.Serialize(new
        {
            typeName = "  Enrollment Certificate  ",
            details = "  Needed for bank account opening.  ",
            price = 50.00m,
            facultyStudentUserId = otherStuId,
            studentUserId = otherStuId,
            affairsUserId = affId,
            status = "Approved"
        });

        using var body = new StringContent(spoofJson, Encoding.UTF8, "application/json");
        var resp = await studentClient.PostAsync("/api/student/requests", body);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);

        var created = await resp.Content.ReadFromJsonAsync<SubmitStudentRequestResponseDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.False(string.IsNullOrWhiteSpace(created.RequestId));
        Assert.StartsWith("REQ-", created.TrackingCode, StringComparison.Ordinal);
        Assert.Equal("Enrollment Certificate", created.TypeName);
        Assert.Equal("Needed for bank account opening.", created.Details);
        Assert.Null(created.Price);
        Assert.Equal(RequestConstants.StatusPending, created.Status);

        // Verify exact database state: 1 Requests row (Price = null) + 1 RequestReviews row with AffairsUserId == null.
        await factory.VerifyDatabaseAsync(async db =>
        {
            var req = await db.Requests.SingleAsync(r => r.RequestId == created.RequestId);
            Assert.Equal(RequestConstants.StatusPending, req.Status);
            Assert.Null(req.Price);
            Assert.Null(req.UpdatedAt);
            Assert.Null(req.RejectionReason);

            var reviews = await db.RequestReviews.Where(rv => rv.RequestId == created.RequestId).ToListAsync();
            var review = Assert.Single(reviews);
            Assert.Equal(stuId, review.FacultyStudentUserId);
            Assert.Null(review.AffairsUserId);
        });
    }

    [Fact]
    public async Task StudentSubmission_MissingFacultyProfileOrInvalidFields_ReturnsErrorWithoutCreatingOrphanRows()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var studentNoProfile = Guid.NewGuid().ToString();
        var validStudent = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(studentNoProfile, "stu_noprof", "No Profile Student", UserRoles.Student, isActive: true);
        await factory.SeedFacultyStudentAsync(validStudent, "stu_valid", "Valid Student", "STU-VAL-1", "1");

        using var noProfileClient = factory.CreateAuthenticatedClient(studentNoProfile, UserRoles.Student);
        using var validClient = factory.CreateAuthenticatedClient(validStudent, UserRoles.Student);

        var noProfResp = await noProfileClient.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "Certificate" });
        Assert.Equal(HttpStatusCode.Forbidden, noProfResp.StatusCode);
        Assert.Equal(AffairsRequestErrorCodes.StudentProfileNotFound, (await noProfResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var badType = await validClient.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
        Assert.Equal(AffairsRequestErrorCodes.InvalidTypeName, (await badType.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.Empty(await db.Requests.ToListAsync());
            Assert.Empty(await db.RequestReviews.ToListAsync());
        });
    }

    [Fact]
    public async Task ClaimWorkflow_AvailableVisibilityExclusiveClaimInPlaceUpdateAndCompletedLists()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var stuId = Guid.NewGuid().ToString();
        var affA = Guid.NewGuid().ToString();
        var affB = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(stuId, "stu_flow", "Mariam Hany", "STU-FLOW-01", "4");
        await factory.SeedAffairsAsync(affA, "aff_a", "Officer A", "EMP-A");
        await factory.SeedAffairsAsync(affB, "aff_b", "Officer B", "EMP-B");

        using var studentClient = factory.CreateAuthenticatedClient(stuId, UserRoles.Student);
        using var clientA = factory.CreateAuthenticatedClient(affA, UserRoles.Affairs);
        using var clientB = factory.CreateAuthenticatedClient(affB, UserRoles.Affairs);

        // 1. Student submits two requests
        var sub1 = await (await studentClient.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "Transcript Copy" }))
            .Content.ReadFromJsonAsync<SubmitStudentRequestResponseDto>(JsonOptions);
        var sub2 = await (await studentClient.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "Military Deferral" }))
            .Content.ReadFromJsonAsync<SubmitStudentRequestResponseDto>(JsonOptions);
        Assert.NotNull(sub1);
        Assert.NotNull(sub2);

        // 2. Both Officer A and Officer B see both requests as Available
        var availA = await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/available", JsonOptions);
        var availB = await clientB.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/available", JsonOptions);
        Assert.Equal(2, availA!.Count);
        Assert.Equal(2, availB!.Count);
        Assert.All(availA, item =>
        {
            Assert.Equal(RequestConstants.AssignmentAvailable, item.AssignmentState);
            Assert.False(item.IsClaimedByMe);
            Assert.Null(item.AssignedAffairsUserId);
            Assert.Equal("Mariam Hany", item.StudentName);
            Assert.Equal("STU-FLOW-01", item.StudentCode);
        });

        // Cannot approve or reject an unclaimed request -> 409 REQUEST_NOT_CLAIMED
        var approveUnclaimed = await clientA.PutAsync($"/api/affairs/requests/{sub1!.RequestId}/approve", null);
        Assert.Equal(HttpStatusCode.Conflict, approveUnclaimed.StatusCode);
        Assert.Equal(AffairsRequestErrorCodes.RequestNotClaimed, (await approveUnclaimed.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // 3. Officer A claims Request 1 -> updates existing RequestReviews row in-place
        var claimResp = await clientA.PostAsync($"/api/affairs/requests/{sub1.RequestId}/claim", null);
        Assert.Equal(HttpStatusCode.OK, claimResp.StatusCode);
        var claimed = await claimResp.Content.ReadFromJsonAsync<AffairsRequestDetailDto>(JsonOptions);
        Assert.NotNull(claimed);
        Assert.Equal(RequestConstants.AssignmentClaimedByMe, claimed.AssignmentState);
        Assert.True(claimed.IsClaimedByMe);
        Assert.Equal(affA, claimed.AssignedAffairsUserId);
        Assert.Equal("Officer A", claimed.AssignedEmployeeName);

        // Verify STILL only 1 RequestReviews row for Request 1 (updated in-place, never inserted twice!)
        await factory.VerifyDatabaseAsync(async db =>
        {
            var rows = await db.RequestReviews.Where(rv => rv.RequestId == sub1.RequestId).ToListAsync();
            var row = Assert.Single(rows);
            Assert.Equal(stuId, row.FacultyStudentUserId);
            Assert.Equal(affA, row.AffairsUserId);
        });

        // 4. Request 1 immediately disappears from Officer B's available AND operational lists
        var availBAfter = await clientB.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/available", JsonOptions);
        Assert.Single(availBAfter!, r => r.RequestId == sub2!.RequestId);
        var opBAfter = await clientB.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests", JsonOptions);
        Assert.DoesNotContain(opBAfter!, r => r.RequestId == sub1.RequestId);

        // 5. Officer A sees Request 1 in my-assigned and operational list as ClaimedByMe (and Request 2 as Available)
        var myAssignedA = await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/my-assigned", JsonOptions);
        var assignedItem = Assert.Single(myAssignedA!);
        Assert.Equal(sub1.RequestId, assignedItem.RequestId);
        Assert.Equal(RequestConstants.AssignmentClaimedByMe, assignedItem.AssignmentState);

        var opA = await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests", JsonOptions);
        Assert.Equal(2, opA!.Count);
        Assert.Equal(RequestConstants.AssignmentClaimedByMe, Assert.Single(opA, r => r.RequestId == sub1.RequestId).AssignmentState);
        Assert.Equal(RequestConstants.AssignmentAvailable, Assert.Single(opA, r => r.RequestId == sub2!.RequestId).AssignmentState);

        // 6. Officer B cannot claim (409), inspect (403), approve (403), or reject (403) Request 1
        Assert.Equal(HttpStatusCode.Conflict, (await clientB.PostAsync($"/api/affairs/requests/{sub1.RequestId}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clientB.GetAsync($"/api/affairs/requests/{sub1.RequestId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clientB.PutAsync($"/api/affairs/requests/{sub1.RequestId}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clientB.PutAsJsonAsync($"/api/affairs/requests/{sub1.RequestId}/reject", new RejectStudentRequestDto { RejectionNote = "Nope." })).StatusCode);

        // Officer A cannot claim Request 1 a second time -> 409
        Assert.Equal(HttpStatusCode.Conflict, (await clientA.PostAsync($"/api/affairs/requests/{sub1.RequestId}/claim", null)).StatusCode);

        // 7. Officer A approves Request 1, claims and rejects Request 2
        var approveResp = await clientA.PutAsync($"/api/affairs/requests/{sub1.RequestId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await clientA.PostAsync($"/api/affairs/requests/{sub2!.RequestId}/claim", null)).StatusCode);
        var rejectResp = await clientA.PutAsJsonAsync($"/api/affairs/requests/{sub2.RequestId}/reject", new RejectStudentRequestDto { RejectionNote = "  Missing signature.  " });
        Assert.Equal(HttpStatusCode.OK, rejectResp.StatusCode);
        var rejected = await rejectResp.Content.ReadFromJsonAsync<AffairsRequestDetailDto>(JsonOptions);
        Assert.Equal(RequestConstants.StatusRejected, rejected!.Status);
        Assert.Equal("Missing signature.", rejected.RejectionReason);
        Assert.NotNull(rejected.UpdatedAt);

        // 8. Completed requests disappear from available and my-assigned, and appear in Officer A's completed list only
        Assert.Empty((await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/available", JsonOptions))!);
        Assert.Empty((await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/my-assigned", JsonOptions))!);
        Assert.Empty((await clientB.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/completed", JsonOptions))!);

        var completedA = await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/completed", JsonOptions);
        Assert.Equal(2, completedA!.Count);

        var completedApprovedOnly = await clientA.GetFromJsonAsync<List<AffairsRequestListItemDto>>("/api/affairs/requests/completed?status=Approved", JsonOptions);
        Assert.Single(completedApprovedOnly!, r => r.RequestId == sub1.RequestId);

        // Completed list rejects ?status=Pending -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await clientA.GetAsync("/api/affairs/requests/completed?status=Pending")).StatusCode);

        // Completed request cannot be claimed or decided again -> 409
        Assert.Equal(HttpStatusCode.Conflict, (await clientA.PostAsync($"/api/affairs/requests/{sub1.RequestId}/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await clientA.PutAsync($"/api/affairs/requests/{sub1.RequestId}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await clientA.PutAsJsonAsync($"/api/affairs/requests/{sub1.RequestId}/reject", new RejectStudentRequestDto { RejectionNote = "Late." })).StatusCode);
    }

    [Fact]
    public async Task ConcurrentClaim_TwoEmployeesSimultaneously_ExactlyOneSucceedsAndOneGetsConflict()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var stuId = Guid.NewGuid().ToString();
        var affA = Guid.NewGuid().ToString();
        var affB = Guid.NewGuid().ToString();

        await factory.SeedFacultyStudentAsync(stuId, "stu_race", "Karim Adel", "STU-RACE-01", "3");
        await factory.SeedAffairsAsync(affA, "aff_race_a", "Race Officer A", "EMP-RA");
        await factory.SeedAffairsAsync(affB, "aff_race_b", "Race Officer B", "EMP-RB");

        using var studentClient = factory.CreateAuthenticatedClient(stuId, UserRoles.Student);
        using var clientA = factory.CreateAuthenticatedClient(affA, UserRoles.Affairs);
        using var clientB = factory.CreateAuthenticatedClient(affB, UserRoles.Affairs);

        var submitted = await (await studentClient.PostAsJsonAsync("/api/student/requests", new SubmitStudentRequestDto { TypeName = "Race Test Request" }))
            .Content.ReadFromJsonAsync<SubmitStudentRequestResponseDto>(JsonOptions);
        Assert.NotNull(submitted);

        var claimA = clientA.PostAsync($"/api/affairs/requests/{submitted!.RequestId}/claim", null);
        var claimB = clientB.PostAsync($"/api/affairs/requests/{submitted.RequestId}/claim", null);

        var responses = await Task.WhenAll(claimA, claimB);
        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => s).ToArray();
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, statuses);

        // Verify STILL exactly one RequestReviews row with a non-null AffairsUserId
        await factory.VerifyDatabaseAsync(async db =>
        {
            var rows = await db.RequestReviews.Where(rv => rv.RequestId == submitted.RequestId).ToListAsync();
            var row = Assert.Single(rows);
            Assert.True(row.AffairsUserId == affA || row.AffairsUserId == affB);
        });
    }

    [Fact]
    public async Task ValidationAndErrorHandling_CoversNotFoundMissingReviewNoteLimitsAndInactiveUsers()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        var affActive = Guid.NewGuid().ToString();
        var affDisabled = Guid.NewGuid().ToString();
        var stuId = Guid.NewGuid().ToString();

        await factory.SeedAffairsAsync(affActive, "aff_err", "Active Officer", "EMP-ERR", isActive: true);
        await factory.SeedAffairsAsync(affDisabled, "aff_dis", "Disabled Officer", "EMP-DIS", isActive: false);
        await factory.SeedFacultyStudentAsync(stuId, "stu_err", "Error Student", "STU-ERR", "2");

        await factory.SeedAsync(db =>
        {
            db.Requests.AddRange(
                CreateRequest("REQ-ORPHAN", "TRK-ORPH", "Orphan", RequestConstants.StatusPending, null),
                CreateRequest("REQ-NOTE", "TRK-NOTE", "Note Validation", RequestConstants.StatusPending, null));
            db.RequestReviews.Add(new RequestReview { RequestId = "REQ-NOTE", FacultyStudentUserId = stuId, AffairsUserId = affActive });
        });

        using var activeClient = factory.CreateAuthenticatedClient(affActive, UserRoles.Affairs);
        using var disabledClient = factory.CreateAuthenticatedClient(affDisabled, UserRoles.Affairs);

        Assert.Equal(HttpStatusCode.Forbidden, (await disabledClient.GetAsync("/api/affairs/requests/available")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await activeClient.PostAsync("/api/affairs/requests/REQ-NONE/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await activeClient.PostAsync("/api/affairs/requests/REQ-ORPHAN/claim", null)).StatusCode);

        // Empty, whitespace, and >1000-char rejection notes rejected with 400
        Assert.Equal(HttpStatusCode.BadRequest, (await activeClient.PutAsJsonAsync("/api/affairs/requests/REQ-NOTE/reject", new RejectStudentRequestDto { RejectionNote = "   " })).StatusCode);
        var overlong = await activeClient.PutAsJsonAsync("/api/affairs/requests/REQ-NOTE/reject", new RejectStudentRequestDto { RejectionNote = new string('Z', 1001) });
        Assert.Equal(HttpStatusCode.BadRequest, overlong.StatusCode);
        Assert.Equal(AffairsRequestErrorCodes.RejectionNoteTooLong, (await overlong.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task EfModel_HasUpdatedCompositePkNullableAffairsUserIdAndUniqueRequestIdIndex()
    {
        await using var factory = new AffairsRequestsTestWebApplicationFactory();
        await factory.VerifyDatabaseAsync(db =>
        {
            var reviewEntity = db.Model.FindEntityType(typeof(RequestReview));
            Assert.NotNull(reviewEntity);

            var pkCols = reviewEntity!.FindPrimaryKey()!.Properties.Select(p => p.Name).ToArray();
            Assert.Equal(new[] { nameof(RequestReview.RequestId), nameof(RequestReview.FacultyStudentUserId) }, pkCols);

            var affairsProp = reviewEntity.FindProperty(nameof(RequestReview.AffairsUserId));
            Assert.NotNull(affairsProp);
            Assert.True(affairsProp!.IsNullable);

            var uniqueIndex = reviewEntity.GetIndexes().SingleOrDefault(i => i.GetDatabaseName() == "UQ_RequestReviews_RequestID");
            Assert.NotNull(uniqueIndex);
            Assert.True(uniqueIndex!.IsUnique);
            Assert.Equal(new[] { nameof(RequestReview.RequestId) }, uniqueIndex.Properties.Select(p => p.Name).ToArray());

            var requestEntity = db.Model.FindEntityType(typeof(Request));
            Assert.NotNull(requestEntity);
            Assert.Null(requestEntity!.FindProperty("FacultyStudentUserId"));
            return Task.CompletedTask;
        });
    }

    private static Request CreateRequest(string id, string trackingCode, string typeName, string status, decimal? price) => new()
    {
        RequestId = id,
        TrackingCode = trackingCode,
        TypeName = typeName,
        Details = $"Details for {typeName}",
        Status = status,
        Price = price,
        CreatedAt = DateTime.UtcNow
    };

    private sealed class AffairsRequestsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAffairsRequestsTests_{Guid.NewGuid():N}";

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

        public Task SeedAffairsAsync(string userId, string username, string fullName, string employeeNumber, bool isActive = true)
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
                    IsActive = isActive,
                    CreatedAt = DateTime.UtcNow
                });
                db.StudentAffairs.Add(new StudentAffair
                {
                    AffairsUserId = userId,
                    EmployeeNumber = employeeNumber,
                    JobTitle = "Student Affairs Officer"
                });
            });

        public Task SeedFacultyStudentAsync(string userId, string username, string fullName, string studentCode, string academicLevel)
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
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
                db.Students.Add(new Student { StudentUserId = userId });
                db.FacultyStudents.Add(new FacultyStudent
                {
                    FacultyStudentUserId = userId,
                    StudentCode = studentCode,
                    StudentAcademic = academicLevel,
                    AdmissionDate = new DateOnly(2024, 9, 1)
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
