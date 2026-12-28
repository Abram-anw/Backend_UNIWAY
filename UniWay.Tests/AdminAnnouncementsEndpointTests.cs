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
using UniWay.Application.Features.Announcements;
using UniWay.Application.Features.Announcements.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Domain.Common;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class AdminAnnouncementsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AnnouncementsEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/announcements")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/announcements/ann-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/announcements", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/announcements/ann-1", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/announcements/ann-1")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task AnnouncementsEndpoints_NonAdminRoles_ReturnForbidden(string role)
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", $"User {role}", role, true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/announcements")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/announcements/ann-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/announcements", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/announcements/ann-1", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/announcements/ann-1")).StatusCode);
    }

    [Fact]
    public async Task AnnouncementsEndpoints_LiveDbAdminValidation_RejectsDisabledDemotedAndDeletedAdmins()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var disabledId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(disabledId, "admin_dis", "Disabled Admin", UserRoles.Admin, false);
        await factory.SeedUserAsync(demotedId, "admin_dem", "Demoted Admin", UserRoles.Doctor, true);

        using var disabledClient = factory.CreateAuthenticatedClient(disabledId, UserRoles.Admin);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Admin);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Admin);

        var disPost = await disabledClient.PostAsJsonAsync("/api/announcements", ValidRequest());
        Assert.Equal(HttpStatusCode.Forbidden, disPost.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.AccountDisabled, (await disPost.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var demGet = await demotedClient.GetAsync("/api/announcements");
        Assert.Equal(HttpStatusCode.Forbidden, demGet.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.Forbidden, (await demGet.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delDelete = await deletedClient.DeleteAsync("/api/announcements/ann-1");
        Assert.Equal(HttpStatusCode.Unauthorized, delDelete.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.UserNotFound, (await delDelete.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task Create_ValidRequestByAdmin_PersistsAndAttributesToAuthenticatedAdmin()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_creator", "Admin One", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var publishTime = new DateTime(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc);
        var expireTime = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc);

        var resp = await client.PostAsJsonAsync("/api/announcements", new UpsertAnnouncementRequest
        {
            Title = "  Semester Registration Open  ",
            Content = "  Registration starts Sunday at 9 AM.  ",
            Status = "published",
            PublishedAt = publishTime,
            ExpiresAt = expireTime
        });

        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var rawJson = await resp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("HASHED-VALUE", rawJson, StringComparison.Ordinal);

        var created = JsonSerializer.Deserialize<AnnouncementDto>(rawJson, JsonOptions);
        Assert.NotNull(created);
        Assert.False(string.IsNullOrWhiteSpace(created.AnnouncementId));
        Assert.Equal("Semester Registration Open", created.Title);
        Assert.Equal("Registration starts Sunday at 9 AM.", created.Content);
        Assert.Equal(AnnouncementConstants.StatusPublished, created.Status);
        Assert.Equal(publishTime, created.PublishedAt);
        Assert.Equal(expireTime, created.ExpiresAt);
        Assert.Equal(adminId, created.CreatedByUserId);
        Assert.Equal("Admin One", created.CreatorName);
        Assert.Equal(UserRoles.Admin, created.CreatorRole);
        Assert.True(created.IsOwnedByCurrentUser);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.Announcements.SingleAsync(a => a.AnnouncementId == created.AnnouncementId);
            Assert.Equal(adminId, entity.CreatedByUserId);
            Assert.Equal("Semester Registration Open", entity.Title);
        });
    }

    [Fact]
    public async Task Create_ClientSendsFakeCreatorIdAndOwnershipFlag_IgnoresClientFieldsAndUsesJwtAdmin()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var victimDoctorId = Guid.NewGuid().ToString();

        await factory.SeedUserAsync(adminId, "admin_real", "Real Admin", UserRoles.Admin, true);
        await factory.SeedUserAsync(victimDoctorId, "doc_victim", "Dr. Victim", UserRoles.Doctor, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var spoofedJson = JsonSerializer.Serialize(new
        {
            title = "Spoof Test",
            content = "Trying to impersonate another creator.",
            status = "Published",
            createdByUserId = victimDoctorId,
            creatorId = victimDoctorId,
            userId = victimDoctorId,
            isOwnedByCurrentUser = false
        });

        using var content = new StringContent(spoofedJson, Encoding.UTF8, "application/json");
        var resp = await client.PostAsync("/api/announcements", content);

        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var created = await resp.Content.ReadFromJsonAsync<AnnouncementDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.Equal(adminId, created.CreatedByUserId);
        Assert.NotEqual(victimDoctorId, created.CreatedByUserId);
        Assert.Equal("Real Admin", created.CreatorName);
        Assert.True(created.IsOwnedByCurrentUser);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.Announcements.SingleAsync(a => a.AnnouncementId == created.AnnouncementId);
            Assert.Equal(adminId, entity.CreatedByUserId);
        });
    }

    [Fact]
    public async Task ViewAllAndById_AdminSeesAllCreatorsWithAccurateServerCalculatedOwnership()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var currentAdminId = Guid.NewGuid().ToString();
        var otherAdminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(currentAdminId, "admin1", "Current Admin", UserRoles.Admin));
            db.Users.Add(CreateUser(otherAdminId, "admin2", "Other Admin", UserRoles.Admin));
            db.Users.Add(CreateUser(doctorId, "doc1", "Dr. Samy", UserRoles.Doctor));
            db.Users.Add(CreateUser(affairsId, "aff1", "Affairs Officer", UserRoles.Affairs));

            db.Announcements.AddRange(
                CreateAnnouncement("ANN-OWN", "Own Notice", currentAdminId),
                CreateAnnouncement("ANN-ADMIN2", "Other Admin Notice", otherAdminId),
                CreateAnnouncement("ANN-DOC", "Doctor Notice", doctorId),
                CreateAnnouncement("ANN-AFF", "Affairs Notice", affairsId));
        });

        using var client = factory.CreateAuthenticatedClient(currentAdminId, UserRoles.Admin);

        var listResp = await client.GetAsync("/api/announcements");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var list = await listResp.Content.ReadFromJsonAsync<List<AnnouncementDto>>(JsonOptions);
        Assert.NotNull(list);
        Assert.Equal(4, list.Count);

        var own = Assert.Single(list, a => a.AnnouncementId == "ANN-OWN");
        var otherAdmin = Assert.Single(list, a => a.AnnouncementId == "ANN-ADMIN2");
        var doc = Assert.Single(list, a => a.AnnouncementId == "ANN-DOC");
        var aff = Assert.Single(list, a => a.AnnouncementId == "ANN-AFF");

        Assert.True(own.IsOwnedByCurrentUser);
        Assert.Equal("Current Admin", own.CreatorName);

        Assert.False(otherAdmin.IsOwnedByCurrentUser);
        Assert.Equal("Other Admin", otherAdmin.CreatorName);
        Assert.Equal(UserRoles.Admin, otherAdmin.CreatorRole);

        Assert.False(doc.IsOwnedByCurrentUser);
        Assert.Equal("Dr. Samy", doc.CreatorName);
        Assert.Equal(UserRoles.Doctor, doc.CreatorRole);

        Assert.False(aff.IsOwnedByCurrentUser);
        Assert.Equal("Affairs Officer", aff.CreatorName);
        Assert.Equal(UserRoles.Affairs, aff.CreatorRole);

        // Verify GET /api/announcements/{id} for each creator
        foreach (var (id, expectedOwned) in new[]
                 {
                     ("ANN-OWN", true),
                     ("ANN-ADMIN2", false),
                     ("ANN-DOC", false),
                     ("ANN-AFF", false)
                 })
        {
            var detailResp = await client.GetAsync($"/api/announcements/{id}");
            Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
            var detail = await detailResp.Content.ReadFromJsonAsync<AnnouncementDto>(JsonOptions);
            Assert.NotNull(detail);
            Assert.Equal(expectedOwned, detail.IsOwnedByCurrentUser);
        }
    }

    [Fact]
    public async Task Edit_OwnAnnouncement_SucceedsAndPreservesCreator()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminId, "admin_owner", "Owner Admin", UserRoles.Admin));
            db.Announcements.Add(CreateAnnouncement("ANN-EDIT-OWN", "Initial Title", adminId));
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var updateResp = await client.PutAsJsonAsync("/api/announcements/ANN-EDIT-OWN", new UpsertAnnouncementRequest
        {
            Title = "  Updated Own Title  ",
            Content = "  Updated body text.  ",
            Status = "Archived"
        });

        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<AnnouncementDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal("Updated Own Title", updated.Title);
        Assert.Equal("Updated body text.", updated.Content);
        Assert.Equal(AnnouncementConstants.StatusArchived, updated.Status);
        Assert.Equal(adminId, updated.CreatedByUserId);
        Assert.True(updated.IsOwnedByCurrentUser);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.Announcements.SingleAsync(a => a.AnnouncementId == "ANN-EDIT-OWN");
            Assert.Equal("Updated Own Title", entity.Title);
            Assert.Equal("Updated body text.", entity.Content);
            Assert.Equal(AnnouncementConstants.StatusArchived, entity.Status);
            Assert.Equal(adminId, entity.CreatedByUserId);
        });
    }

    [Theory]
    [InlineData(UserRoles.Admin, "ANN-OTHER-ADMIN", "Other Admin Original")]
    [InlineData(UserRoles.Doctor, "ANN-DOCTOR", "Doctor Original")]
    [InlineData(UserRoles.Affairs, "ANN-AFFAIRS", "Affairs Original")]
    public async Task Edit_AnnouncementCreatedByAnotherUser_IsRejectedAndUnchanged(
        string creatorRole,
        string announcementId,
        string originalTitle)
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var currentAdminId = Guid.NewGuid().ToString();
        var creatorId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(currentAdminId, "admin_acting", "Acting Admin", UserRoles.Admin));
            db.Users.Add(CreateUser(creatorId, $"creator_{creatorRole}", $"Creator {creatorRole}", creatorRole));
            db.Announcements.Add(CreateAnnouncement(announcementId, originalTitle, creatorId));
        });

        using var client = factory.CreateAuthenticatedClient(currentAdminId, UserRoles.Admin);

        var resp = await client.PutAsJsonAsync($"/api/announcements/{announcementId}", new UpsertAnnouncementRequest
        {
            Title = "Unauthorized Overwrite",
            Content = "Should never be saved.",
            Status = "Published"
        });

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        var problem = await resp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal(AnnouncementErrorCodes.NotAnnouncementOwner, problem?.Title);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.Announcements.SingleAsync(a => a.AnnouncementId == announcementId);
            Assert.Equal(originalTitle, entity.Title);
            Assert.Equal(creatorId, entity.CreatedByUserId);
        });
    }

    [Fact]
    public async Task Edit_UsingAnotherAnnouncementIdWhileOwningADifferentOne_IsRejected()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var adminA = Guid.NewGuid().ToString();
        var adminB = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(adminA, "admin_a", "Admin A", UserRoles.Admin));
            db.Users.Add(CreateUser(adminB, "admin_b", "Admin B", UserRoles.Admin));
            db.Announcements.Add(CreateAnnouncement("ANN-A", "Admin A Announcement", adminA));
            db.Announcements.Add(CreateAnnouncement("ANN-B", "Admin B Announcement", adminB));
        });

        using var clientA = factory.CreateAuthenticatedClient(adminA, UserRoles.Admin);

        var resp = await clientA.PutAsJsonAsync("/api/announcements/ANN-B", new UpsertAnnouncementRequest
        {
            Title = "Cross-ID Tamper",
            Content = "Admin A trying to edit Admin B's ID."
        });

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.NotAnnouncementOwner, (await resp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.Equal("Admin B Announcement", (await db.Announcements.SingleAsync(a => a.AnnouncementId == "ANN-B")).Title);
            Assert.Equal("Admin A Announcement", (await db.Announcements.SingleAsync(a => a.AnnouncementId == "ANN-A")).Title);
        });
    }

    [Fact]
    public async Task Delete_AdminCanDeleteOwnOtherAdminDoctorAndAffairsAnnouncements_IndependentOfEditRestriction()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var currentAdminId = Guid.NewGuid().ToString();
        var otherAdminId = Guid.NewGuid().ToString();
        var doctorId = Guid.NewGuid().ToString();
        var affairsId = Guid.NewGuid().ToString();

        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(currentAdminId, "admin_del", "Deleting Admin", UserRoles.Admin));
            db.Users.Add(CreateUser(otherAdminId, "admin_other", "Other Admin", UserRoles.Admin));
            db.Users.Add(CreateUser(doctorId, "doc_del", "Dr. Notice", UserRoles.Doctor));
            db.Users.Add(CreateUser(affairsId, "aff_del", "Affairs Notice", UserRoles.Affairs));

            db.Announcements.AddRange(
                CreateAnnouncement("ANN-DEL-OWN", "Own", currentAdminId),
                CreateAnnouncement("ANN-DEL-ADMIN2", "Other Admin", otherAdminId),
                CreateAnnouncement("ANN-DEL-DOC", "Doctor", doctorId),
                CreateAnnouncement("ANN-DEL-AFF", "Affairs", affairsId));
        });

        using var client = factory.CreateAuthenticatedClient(currentAdminId, UserRoles.Admin);

        // Verify edit is forbidden on non-owned announcements while delete succeeds on ALL four.
        foreach (var nonOwnedId in new[] { "ANN-DEL-ADMIN2", "ANN-DEL-DOC", "ANN-DEL-AFF" })
        {
            var editResp = await client.PutAsJsonAsync($"/api/announcements/{nonOwnedId}", ValidRequest());
            Assert.Equal(HttpStatusCode.Forbidden, editResp.StatusCode);
        }

        foreach (var id in new[] { "ANN-DEL-OWN", "ANN-DEL-ADMIN2", "ANN-DEL-DOC", "ANN-DEL-AFF" })
        {
            var deleteResp = await client.DeleteAsync($"/api/announcements/{id}");
            Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);
        }

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.Empty(await db.Announcements.ToListAsync());
        });
    }

    [Fact]
    public async Task NonExistentAnnouncementId_ReturnsNotFoundForGetEditAndDelete()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_nf", "Admin NF", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var getResp = await client.GetAsync("/api/announcements/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, getResp.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.AnnouncementNotFound, (await getResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var putResp = await client.PutAsJsonAsync("/api/announcements/does-not-exist", ValidRequest());
        Assert.Equal(HttpStatusCode.NotFound, putResp.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.AnnouncementNotFound, (await putResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delResp = await client.DeleteAsync("/api/announcements/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, delResp.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.AnnouncementNotFound, (await delResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task Create_ValidationFailures_ReturnBadRequest()
    {
        await using var factory = new AnnouncementsTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminId, "admin_val", "Admin Val", UserRoles.Admin, true);

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var emptyTitle = await client.PostAsJsonAsync("/api/announcements", new UpsertAnnouncementRequest
        {
            Title = "   ",
            Content = "Valid content"
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyTitle.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.InvalidTitle, (await emptyTitle.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var longTitle = await client.PostAsJsonAsync("/api/announcements", new UpsertAnnouncementRequest
        {
            Title = new string('T', 251),
            Content = "Valid content"
        });
        Assert.Equal(HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.InvalidTitle, (await longTitle.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var emptyContent = await client.PostAsJsonAsync("/api/announcements", new UpsertAnnouncementRequest
        {
            Title = "Valid Title",
            Content = "   "
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyContent.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.InvalidContent, (await emptyContent.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var badStatus = await client.PostAsJsonAsync("/api/announcements", new UpsertAnnouncementRequest
        {
            Title = "Valid Title",
            Content = "Valid content",
            Status = "InvalidStatus"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badStatus.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.InvalidStatus, (await badStatus.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var badDates = await client.PostAsJsonAsync("/api/announcements", new UpsertAnnouncementRequest
        {
            Title = "Valid Title",
            Content = "Valid content",
            Status = "Published",
            PublishedAt = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc),
            ExpiresAt = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc)
        });
        Assert.Equal(HttpStatusCode.BadRequest, badDates.StatusCode);
        Assert.Equal(AnnouncementErrorCodes.InvalidExpirationDate, (await badDates.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    private static UpsertAnnouncementRequest ValidRequest() => new()
    {
        Title = "Exam Schedule Update",
        Content = "Final exams begin on January 10.",
        Status = AnnouncementConstants.StatusPublished
    };

    private static User CreateUser(string userId, string username, string fullName, string role, bool isActive = true) => new()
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

    private static Announcement CreateAnnouncement(string id, string title, string createdByUserId) => new()
    {
        AnnouncementId = id,
        Title = title,
        Content = $"Content for {title}",
        Status = AnnouncementConstants.StatusPublished,
        PublishedAt = DateTime.UtcNow,
        CreatedByUserId = createdByUserId
    };

    private sealed class AnnouncementsTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayAnnouncementsTests_{Guid.NewGuid():N}";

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

        public Task SeedUserAsync(string userId, string username, string fullName, string role, bool isActive)
            => SeedAsync(db => db.Users.Add(CreateUser(userId, username, fullName, role, isActive)));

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
