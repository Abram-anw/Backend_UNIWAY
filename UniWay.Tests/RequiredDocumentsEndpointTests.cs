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
using UniWay.Application.Features.StudentAffairs.Documents;
using UniWay.Application.Features.StudentAffairs.Documents.DTOs;
using UniWay.Application.Features.StudentAffairs.Requests.DTOs;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class RequiredDocumentsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AdminAndStudentEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new RequiredDocumentsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/required-documents")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/required-documents/doc-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/admin/required-documents", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/admin/required-documents/doc-1", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/admin/required-documents/doc-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/student/required-documents")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task AdminEndpoints_NonAdminRoles_ReturnForbidden(string role)
    {
        await using var factory = new RequiredDocumentsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"nonadmin_{role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/required-documents")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/required-documents/doc-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/required-documents", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/admin/required-documents/doc-1", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/admin/required-documents/doc-1")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Admin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Control)]
    public async Task StudentEndpoint_NonStudentRoles_ReturnForbidden(string role)
    {
        await using var factory = new RequiredDocumentsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"nonstu_{role}", role, isActive: true);

        using var client = factory.CreateAuthenticatedClient(userId, role);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/required-documents")).StatusCode);
    }

    [Fact]
    public async Task AdminCrud_CreateListGetByIdUpdateDelete_WorksPreservesOwnershipAndRejectsInvalidInput()
    {
        await using var factory = new RequiredDocumentsTestWebApplicationFactory();
        var adminA = Guid.NewGuid().ToString();
        var adminB = Guid.NewGuid().ToString();
        var adminNoProfile = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminA, "admin_a");
        await factory.SeedAdminAsync(adminB, "admin_b");
        await factory.SeedUserAsync(adminNoProfile, "admin_nop", UserRoles.Admin, isActive: true);

        using var clientA = factory.CreateAuthenticatedClient(adminA, UserRoles.Admin);
        using var clientB = factory.CreateAuthenticatedClient(adminB, UserRoles.Admin);
        using var clientNoProfile = factory.CreateAuthenticatedClient(adminNoProfile, UserRoles.Admin);

        // Admin without dbo.Admins row gets 403 ADMIN_PROFILE_NOT_FOUND on Create
        var noProfResp = await clientNoProfile.PostAsJsonAsync("/api/admin/required-documents", ValidRequest());
        Assert.Equal(HttpStatusCode.Forbidden, noProfResp.StatusCode);
        Assert.Equal(RequiredDocumentErrorCodes.AdminProfileNotFound, (await noProfResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Create with spoofed managedByAdminId -> ignored; JWT Admin A recorded
        var spoofJson = JsonSerializer.Serialize(new
        {
            documentName = "  National ID Copy  ",
            description = "  Clear scan of front and back.  ",
            type = "  General  ",
            managedByAdminId = adminB
        });
        using var createBody = new StringContent(spoofJson, Encoding.UTF8, "application/json");
        var createResp = await clientA.PostAsync("/api/admin/required-documents", createBody);
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var rawCreate = await createResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("managedByAdminId", rawCreate, StringComparison.OrdinalIgnoreCase);

        var created = JsonSerializer.Deserialize<RequiredDocumentDto>(rawCreate, JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("National ID Copy", created.DocumentName);
        Assert.Equal("Clear scan of front and back.", created.Description);
        Assert.Equal("General", created.Type);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.RequiredDocuments.SingleAsync(d => d.RequiredDocumentId == created.RequiredDocumentId);
            Assert.Equal(adminA, entity.ManagedByAdminId);
        });

        // Create a second document with different Type
        var doc2Resp = await clientA.PostAsJsonAsync("/api/admin/required-documents", new UpsertRequiredDocumentRequest
        {
            DocumentName = "Military Form 6",
            Description = "Stamped military deferral form.",
            Type = "Military"
        });
        Assert.Equal(HttpStatusCode.Created, doc2Resp.StatusCode);
        var doc2 = await doc2Resp.Content.ReadFromJsonAsync<RequiredDocumentDto>(JsonOptions);
        Assert.NotNull(doc2);

        // List all + filter by ?type=
        var all = await clientA.GetFromJsonAsync<List<RequiredDocumentDto>>("/api/admin/required-documents", JsonOptions);
        Assert.Equal(2, all!.Count);

        var filtered = await clientA.GetFromJsonAsync<List<RequiredDocumentDto>>("/api/admin/required-documents?type=military", JsonOptions);
        Assert.Single(filtered!, d => d.RequiredDocumentId == doc2.RequiredDocumentId);

        // Get by ID
        var byId = await clientA.GetFromJsonAsync<RequiredDocumentDto>($"/api/admin/required-documents/{created.RequiredDocumentId}", JsonOptions);
        Assert.Equal("National ID Copy", byId?.DocumentName);

        // Update by Admin B -> updates fields while preserving original ManagedByAdminId = adminA
        var updateResp = await clientB.PutAsJsonAsync($"/api/admin/required-documents/{created.RequiredDocumentId}", new UpsertRequiredDocumentRequest
        {
            DocumentName = "  Updated National ID Copy  ",
            Description = "   ",
            Type = "Identity"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<RequiredDocumentDto>(JsonOptions);
        Assert.Equal("Updated National ID Copy", updated?.DocumentName);
        Assert.Null(updated?.Description);
        Assert.Equal("Identity", updated?.Type);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.RequiredDocuments.SingleAsync(d => d.RequiredDocumentId == created.RequiredDocumentId);
            Assert.Equal(adminA, entity.ManagedByAdminId);
        });

        // Validation failures -> 400
        Assert.Equal(HttpStatusCode.BadRequest, (await clientA.PostAsJsonAsync("/api/admin/required-documents", new UpsertRequiredDocumentRequest { DocumentName = "   " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await clientA.PostAsJsonAsync("/api/admin/required-documents", new UpsertRequiredDocumentRequest { DocumentName = new string('A', 201) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await clientA.PostAsJsonAsync("/api/admin/required-documents", new UpsertRequiredDocumentRequest { DocumentName = "Valid", Description = new string('D', 1001) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await clientA.PostAsJsonAsync("/api/admin/required-documents", new UpsertRequiredDocumentRequest { DocumentName = "Valid", Type = new string('T', 101) })).StatusCode);

        // Missing ID -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.GetAsync("/api/admin/required-documents/missing-id")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.PutAsJsonAsync("/api/admin/required-documents/missing-id", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.DeleteAsync("/api/admin/required-documents/missing-id")).StatusCode);

        // Delete one -> leaves other untouched
        Assert.Equal(HttpStatusCode.NoContent, (await clientA.DeleteAsync($"/api/admin/required-documents/{created.RequiredDocumentId}")).StatusCode);
        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.RequiredDocuments.AnyAsync(d => d.RequiredDocumentId == created.RequiredDocumentId));
            Assert.True(await db.RequiredDocuments.AnyAsync(d => d.RequiredDocumentId == doc2.RequiredDocumentId));
        });
    }

    [Fact]
    public async Task StudentLookup_ReturnsDocumentsSupportsTypeFilterEmptyResultAndHidesAdminInfo()
    {
        await using var factory = new RequiredDocumentsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var stuActive = Guid.NewGuid().ToString();
        var stuInactive = Guid.NewGuid().ToString();
        var stuNoProfile = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminId, "admin_rd");
        await factory.SeedFacultyStudentAsync(stuActive, "stu_rd", "Active Student", "STU-RD-1", isActive: true);
        await factory.SeedFacultyStudentAsync(stuInactive, "stu_rd_dis", "Disabled Student", "STU-RD-2", isActive: false);
        await factory.SeedUserAsync(stuNoProfile, "stu_rd_nop", UserRoles.Student, isActive: true);

        await factory.SeedAsync(db =>
        {
            db.RequiredDocuments.AddRange(
                new RequiredDocument { RequiredDocumentId = "RD-1", DocumentName = "Birth Certificate", Description = "Original", Type = "General", ManagedByAdminId = adminId },
                new RequiredDocument { RequiredDocumentId = "RD-2", DocumentName = "Military Form", Description = "Form 6", Type = "Military", ManagedByAdminId = adminId },
                new RequiredDocument { RequiredDocumentId = "RD-3", DocumentName = "Personal Photos", Description = "4x6", Type = null, ManagedByAdminId = adminId });
        });

        using var activeClient = factory.CreateAuthenticatedClient(stuActive, UserRoles.Student);
        using var inactiveClient = factory.CreateAuthenticatedClient(stuInactive, UserRoles.Student);
        using var noProfileClient = factory.CreateAuthenticatedClient(stuNoProfile, UserRoles.Student);

        // Inactive & missing-profile students rejected with 403
        Assert.Equal(HttpStatusCode.Forbidden, (await inactiveClient.GetAsync("/api/student/required-documents")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noProfileClient.GetAsync("/api/student/required-documents")).StatusCode);

        // Active student retrieves all documents without exposing ManagedByAdminId
        var allResp = await activeClient.GetAsync("/api/student/required-documents");
        Assert.Equal(HttpStatusCode.OK, allResp.StatusCode);
        var raw = await allResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(adminId, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("managedByAdminId", raw, StringComparison.OrdinalIgnoreCase);

        var all = JsonSerializer.Deserialize<List<RequiredDocumentDto>>(raw, JsonOptions);
        Assert.Equal(3, all!.Count);

        // Type filter (case-insensitive)
        var military = await activeClient.GetFromJsonAsync<List<RequiredDocumentDto>>("/api/student/required-documents?type=MILITARY", JsonOptions);
        var onlyMil = Assert.Single(military!);
        Assert.Equal("RD-2", onlyMil.RequiredDocumentId);

        // Unmatched type filter returns empty collection
        var none = await activeClient.GetFromJsonAsync<List<RequiredDocumentDto>>("/api/student/required-documents?type=NonExistentType", JsonOptions);
        Assert.NotNull(none);
        Assert.Empty(none);
    }

    [Fact]
    public async Task StudentPriceHardening_ManipulatedClientPriceIsIgnoredAndPersistsNullWithIntactReviewRecord()
    {
        await using var factory = new RequiredDocumentsTestWebApplicationFactory();
        var stuId = Guid.NewGuid().ToString();
        await factory.SeedFacultyStudentAsync(stuId, "stu_price", "Price Test Student", "STU-PRC-1");

        using var studentClient = factory.CreateAuthenticatedClient(stuId, UserRoles.Student);

        foreach (var rawPayload in new[]
                 {
                     JsonSerializer.Serialize(new { typeName = "Enrollment Certificate", details = "Normal submit" }),
                     JsonSerializer.Serialize(new { typeName = "Transcript Copy", details = "High price spoof", price = 9999.99m }),
                     JsonSerializer.Serialize(new { typeName = "ID Replacement", details = "Negative price spoof", price = -50m }),
                     JsonSerializer.Serialize(new { typeName = "Transfer Form", details = "Zero price spoof", price = 0m })
                 })
        {
            using var content = new StringContent(rawPayload, Encoding.UTF8, "application/json");
            var resp = await studentClient.PostAsync("/api/student/requests", content);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);

            var created = await resp.Content.ReadFromJsonAsync<SubmitStudentRequestResponseDto>(JsonOptions);
            Assert.NotNull(created);
            Assert.Null(created.Price);
            Assert.Equal(RequestConstants.StatusPending, created.Status);

            await factory.VerifyDatabaseAsync(async db =>
            {
                var req = await db.Requests.SingleAsync(r => r.RequestId == created.RequestId);
                Assert.Null(req.Price);
                Assert.Equal(RequestConstants.StatusPending, req.Status);

                var review = await db.RequestReviews.SingleAsync(rv => rv.RequestId == created.RequestId);
                Assert.Equal(stuId, review.FacultyStudentUserId);
                Assert.Null(review.AffairsUserId);
            });
        }
    }

    private static UpsertRequiredDocumentRequest ValidRequest() => new()
    {
        DocumentName = "Student ID Copy",
        Description = "Photocopy of valid university ID card.",
        Type = "General"
    };

    private sealed class RequiredDocumentsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayRequiredDocumentsTests_{Guid.NewGuid():N}";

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

        public Task SeedUserAsync(string userId, string username, string role, bool isActive = true)
            => SeedAsync(db => db.Users.Add(new User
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
            }));

        public Task SeedAdminAsync(string userId, string username, bool isActive = true)
            => SeedAsync(db =>
            {
                db.Users.Add(new User
                {
                    UserId = userId,
                    Username = username,
                    Email = $"{username}@uniway.test",
                    FullName = $"Admin {username}",
                    Role = UserRoles.Admin,
                    PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
                    NationalId = $"NID-{userId[..8]}",
                    IsActive = isActive,
                    CreatedAt = DateTime.UtcNow
                });
                db.Admins.Add(new Admin { AdminUserId = userId });
            });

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
