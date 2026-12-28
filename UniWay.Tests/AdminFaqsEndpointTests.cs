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
using UniWay.Application.Features.FAQs;
using UniWay.Application.Features.FAQs.DTOs;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class AdminFaqsEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task FaqEndpoints_Unauthenticated_ReturnUnauthorized()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/faqs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/faqs/faq-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/admin/faqs", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/admin/faqs/faq-1", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/admin/faqs/faq-1")).StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.DoctorAdmin)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Control)]
    public async Task FaqEndpoints_NonAdminRoles_ReturnForbidden(string role)
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(userId, $"user_{role}", role, true);

        using var client = factory.CreateAuthenticatedClient(userId, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/faqs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/faqs/faq-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/faqs", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/admin/faqs/faq-1", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/admin/faqs/faq-1")).StatusCode);
    }

    [Fact]
    public async Task FaqEndpoints_LiveDbAdminValidation_RejectsDisabledDemotedAndDeletedAdmins()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var disabledId = Guid.NewGuid().ToString();
        var demotedId = Guid.NewGuid().ToString();
        var deletedId = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(disabledId, "admin_dis", isActive: false);
        await factory.SeedUserAsync(demotedId, "admin_dem", UserRoles.Doctor, isActive: true);

        using var disabledClient = factory.CreateAuthenticatedClient(disabledId, UserRoles.Admin);
        using var demotedClient = factory.CreateAuthenticatedClient(demotedId, UserRoles.Admin);
        using var deletedClient = factory.CreateAuthenticatedClient(deletedId, UserRoles.Admin);

        var disGet = await disabledClient.GetAsync("/api/admin/faqs");
        Assert.Equal(HttpStatusCode.Forbidden, disGet.StatusCode);
        Assert.Equal(FaqErrorCodes.AccountDisabled, (await disGet.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var demPost = await demotedClient.PostAsJsonAsync("/api/admin/faqs", ValidRequest());
        Assert.Equal(HttpStatusCode.Forbidden, demPost.StatusCode);
        Assert.Equal(FaqErrorCodes.Forbidden, (await demPost.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delDelete = await deletedClient.DeleteAsync("/api/admin/faqs/faq-1");
        Assert.Equal(HttpStatusCode.Unauthorized, delDelete.StatusCode);
        Assert.Equal(FaqErrorCodes.UserNotFound, (await delDelete.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task GetAllAndGetById_ValidAdmin_ReturnsOrderedFaqsWithoutInternalColumns()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminId, "admin_list");
        await factory.SeedAsync(db =>
        {
            db.Faqentries.AddRange(
                new Faqentry { Faqid = "FAQ-2", Question = "When do exams start?", Answer = "In January.", IsPublished = true, ManagedByAdminId = adminId },
                new Faqentry { Faqid = "FAQ-1", Question = "How do I register?", Answer = "Through the portal.", IsPublished = false, ManagedByAdminId = adminId });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var listResp = await client.GetAsync("/api/admin/faqs");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var rawJson = await listResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("managedByAdminId", rawJson, StringComparison.OrdinalIgnoreCase);

        var list = JsonSerializer.Deserialize<List<FaqDto>>(rawJson, JsonOptions);
        Assert.NotNull(list);
        Assert.Equal(2, list.Count);
        Assert.Equal("FAQ-1", list[0].FaqId);
        Assert.Equal("How do I register?", list[0].Question);
        Assert.Equal("Through the portal.", list[0].Answer);
        Assert.False(list[0].IsPublished);

        Assert.Equal("FAQ-2", list[1].FaqId);
        Assert.True(list[1].IsPublished);

        var detailResp = await client.GetAsync("/api/admin/faqs/FAQ-2");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detail = await detailResp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal("FAQ-2", detail.FaqId);
        Assert.Equal("When do exams start?", detail.Question);
        Assert.Equal("In January.", detail.Answer);
    }

    [Fact]
    public async Task Create_ValidFaq_PersistsTrimmedValuesAndUsesAuthenticatedAdminProfile()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        var otherAdminId = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminId, "admin_create");
        await factory.SeedAdminAsync(otherAdminId, "admin_other");

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // Also send a spoofed managedByAdminId to prove client-supplied identity is ignored.
        var payloadJson = JsonSerializer.Serialize(new
        {
            question = "  How do I reset my password?  ",
            answer = "  Contact IT support or Student Affairs.  ",
            managedByAdminId = otherAdminId
        });

        using var content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
        var resp = await client.PostAsync("/api/admin/faqs", content);

        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var created = await resp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.NotNull(created);
        Assert.False(string.IsNullOrWhiteSpace(created.FaqId));
        Assert.Equal("How do I reset my password?", created.Question);
        Assert.Equal("Contact IT support or Student Affairs.", created.Answer);
        Assert.True(created.IsPublished);

        await factory.VerifyDatabaseAsync(async db =>
        {
            var entity = await db.Faqentries.SingleAsync(f => f.Faqid == created.FaqId);
            Assert.Equal("How do I reset my password?", entity.Question);
            Assert.Equal("Contact IT support or Student Affairs.", entity.Answer);
            Assert.Equal(adminId, entity.ManagedByAdminId);
        });
    }

    [Fact]
    public async Task Create_ValidationFailures_ReturnBadRequest()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedAdminAsync(adminId, "admin_val");

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // Empty question
        var emptyQ = await client.PostAsJsonAsync("/api/admin/faqs", new UpsertFaqRequest
        {
            Question = "   ",
            Answer = "Valid answer"
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyQ.StatusCode);
        Assert.Equal(FaqErrorCodes.InvalidQuestion, (await emptyQ.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Question exceeding 1000 chars
        var longQ = await client.PostAsJsonAsync("/api/admin/faqs", new UpsertFaqRequest
        {
            Question = new string('Q', 1001),
            Answer = "Valid answer"
        });
        Assert.Equal(HttpStatusCode.BadRequest, longQ.StatusCode);
        Assert.Equal(FaqErrorCodes.InvalidQuestion, (await longQ.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        // Empty answer
        var emptyA = await client.PostAsJsonAsync("/api/admin/faqs", new UpsertFaqRequest
        {
            Question = "Valid question?",
            Answer = "   "
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyA.StatusCode);
        Assert.Equal(FaqErrorCodes.InvalidAnswer, (await emptyA.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task Create_AdminWithoutAdminProfileRow_ReturnsForbidden()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminWithoutProfileId = Guid.NewGuid().ToString();
        await factory.SeedUserAsync(adminWithoutProfileId, "admin_noprofile", UserRoles.Admin, isActive: true);

        using var client = factory.CreateAuthenticatedClient(adminWithoutProfileId, UserRoles.Admin);

        var resp = await client.PostAsJsonAsync("/api/admin/faqs", ValidRequest());
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        Assert.Equal(FaqErrorCodes.AdminProfileNotFound, (await resp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    [Fact]
    public async Task Update_QuestionOnlyAnswerOnlyAndBoth_SucceedsAndLeavesUnrelatedFaqsUntouched()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminId, "admin_upd");
        await factory.SeedAsync(db =>
        {
            db.Faqentries.AddRange(
                new Faqentry { Faqid = "FAQ-TARGET", Question = "Original Q?", Answer = "Original A.", IsPublished = true, ManagedByAdminId = adminId },
                new Faqentry { Faqid = "FAQ-OTHER", Question = "Unrelated Q?", Answer = "Unrelated A.", IsPublished = true, ManagedByAdminId = adminId });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        // 1. Update question only
        var qResp = await client.PutAsJsonAsync("/api/admin/faqs/FAQ-TARGET", new UpsertFaqRequest
        {
            Question = "  Updated Question Only?  ",
            Answer = "Original A."
        });
        Assert.Equal(HttpStatusCode.OK, qResp.StatusCode);
        var qUpdated = await qResp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.Equal("Updated Question Only?", qUpdated?.Question);
        Assert.Equal("Original A.", qUpdated?.Answer);
        Assert.True(qUpdated?.IsPublished);

        // 2. Update answer only
        var aResp = await client.PutAsJsonAsync("/api/admin/faqs/FAQ-TARGET", new UpsertFaqRequest
        {
            Question = "Updated Question Only?",
            Answer = "  Updated Answer Only.  "
        });
        Assert.Equal(HttpStatusCode.OK, aResp.StatusCode);
        var aUpdated = await aResp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.Equal("Updated Question Only?", aUpdated?.Question);
        Assert.Equal("Updated Answer Only.", aUpdated?.Answer);

        // 3. Update both question and answer (and toggle IsPublished)
        var bothResp = await client.PutAsJsonAsync("/api/admin/faqs/FAQ-TARGET", new UpsertFaqRequest
        {
            Question = "Final Question?",
            Answer = "Final Answer.",
            IsPublished = false
        });
        Assert.Equal(HttpStatusCode.OK, bothResp.StatusCode);
        var bothUpdated = await bothResp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.Equal("Final Question?", bothUpdated?.Question);
        Assert.Equal("Final Answer.", bothUpdated?.Answer);
        Assert.False(bothUpdated?.IsPublished);

        // Verify unrelated FAQ remained completely untouched
        await factory.VerifyDatabaseAsync(async db =>
        {
            var other = await db.Faqentries.SingleAsync(f => f.Faqid == "FAQ-OTHER");
            Assert.Equal("Unrelated Q?", other.Question);
            Assert.Equal("Unrelated A.", other.Answer);
            Assert.True(other.IsPublished);
        });
    }

    [Fact]
    public async Task CrossAdminPermissions_AnyAdminCanEditAndDeleteFaqCreatedByAnotherAdmin()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminAId = Guid.NewGuid().ToString();
        var adminBId = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminAId, "admin_a");
        await factory.SeedAdminAsync(adminBId, "admin_b");

        using var clientA = factory.CreateAuthenticatedClient(adminAId, UserRoles.Admin);
        using var clientB = factory.CreateAuthenticatedClient(adminBId, UserRoles.Admin);

        // Admin A creates an FAQ
        var createResp = await clientA.PostAsJsonAsync("/api/admin/faqs", new UpsertFaqRequest
        {
            Question = "Created by Admin A?",
            Answer = "Initial answer by Admin A."
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.NotNull(created);

        // Admin B edits Admin A's FAQ -> MUST SUCCEED (no creator ownership restriction)
        var editResp = await clientB.PutAsJsonAsync($"/api/admin/faqs/{created.FaqId}", new UpsertFaqRequest
        {
            Question = "Edited by Admin B?",
            Answer = "Updated answer by Admin B."
        });
        Assert.Equal(HttpStatusCode.OK, editResp.StatusCode);
        var edited = await editResp.Content.ReadFromJsonAsync<FaqDto>(JsonOptions);
        Assert.Equal("Edited by Admin B?", edited?.Question);
        Assert.Equal("Updated answer by Admin B.", edited?.Answer);

        // Admin B deletes Admin A's FAQ -> MUST SUCCEED
        var deleteResp = await clientB.DeleteAsync($"/api/admin/faqs/{created.FaqId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.Faqentries.AnyAsync(f => f.Faqid == created.FaqId));
        });
    }

    [Fact]
    public async Task Delete_ExistingFaq_RemovesOnlyTargetRecord()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();

        await factory.SeedAdminAsync(adminId, "admin_del");
        await factory.SeedAsync(db =>
        {
            db.Faqentries.AddRange(
                new Faqentry { Faqid = "FAQ-DEL", Question = "Delete me?", Answer = "Yes.", IsPublished = true, ManagedByAdminId = adminId },
                new Faqentry { Faqid = "FAQ-KEEP", Question = "Keep me?", Answer = "Yes.", IsPublished = true, ManagedByAdminId = adminId });
        });

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var delResp = await client.DeleteAsync("/api/admin/faqs/FAQ-DEL");
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

        await factory.VerifyDatabaseAsync(async db =>
        {
            Assert.False(await db.Faqentries.AnyAsync(f => f.Faqid == "FAQ-DEL"));
            Assert.True(await db.Faqentries.AnyAsync(f => f.Faqid == "FAQ-KEEP"));
        });
    }

    [Fact]
    public async Task NonExistentFaqId_ReturnsNotFoundForGetUpdateAndDelete()
    {
        await using var factory = new FaqTestWebApplicationFactory();
        var adminId = Guid.NewGuid().ToString();
        await factory.SeedAdminAsync(adminId, "admin_nf");

        using var client = factory.CreateAuthenticatedClient(adminId, UserRoles.Admin);

        var getResp = await client.GetAsync("/api/admin/faqs/missing-faq-id");
        Assert.Equal(HttpStatusCode.NotFound, getResp.StatusCode);
        Assert.Equal(FaqErrorCodes.FaqNotFound, (await getResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var putResp = await client.PutAsJsonAsync("/api/admin/faqs/missing-faq-id", ValidRequest());
        Assert.Equal(HttpStatusCode.NotFound, putResp.StatusCode);
        Assert.Equal(FaqErrorCodes.FaqNotFound, (await putResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);

        var delResp = await client.DeleteAsync("/api/admin/faqs/missing-faq-id");
        Assert.Equal(HttpStatusCode.NotFound, delResp.StatusCode);
        Assert.Equal(FaqErrorCodes.FaqNotFound, (await delResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions))?.Title);
    }

    private static UpsertFaqRequest ValidRequest() => new()
    {
        Question = "How do I view my transcript?",
        Answer = "Open the Academic Records section in the app."
    };

    private sealed class FaqTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayFaqTests_{Guid.NewGuid():N}";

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

        public Task SeedUserAsync(string userId, string username, string role, bool isActive = true) => SeedAsync(db =>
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

        public Task SeedAdminAsync(string userId, string username, bool isActive = true) => SeedAsync(db =>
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
