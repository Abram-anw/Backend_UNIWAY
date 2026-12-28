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
using UniWay.Application.Features.Authentication.DTOs;
using UniWay.Application.Features.Authentication.Interfaces;
using UniWay.Application.Features.Users;
using UniWay.Application.Features.Users.DTOs;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using Xunit;

namespace UniWay.Tests;

public sealed class ProfileEndpointTests
{
    private const string TestJwtSecret = "UniWay-Test-Only-Signing-Secret-Key-At-Least-32-Chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task GetProfileMe_Doctor_ReturnsDoctorProfileAndNullAffairsProfile()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "doc_test", UserRoles.Doctor, nationalId: "SECRET-NID-DOC"));
            db.Doctors.Add(new Doctor
            {
                DoctorUserId = userId,
                DoctorCode = "DOC-1001",
                IsAdvisor = true,
                Specialization = "Computer Science"
            });
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Doctor);
        var response = await client.GetAsync("/api/profile/me");
        var rawJson = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nationalId", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SECRET-NID-DOC", rawJson, StringComparison.Ordinal);

        var profile = JsonSerializer.Deserialize<UserProfileDto>(rawJson, JsonOptions);
        Assert.NotNull(profile);
        Assert.Equal(userId, profile.UserId);
        Assert.Equal(UserRoles.Doctor, profile.Role);
        Assert.NotNull(profile.DoctorProfile);
        Assert.Equal("DOC-1001", profile.DoctorProfile.DoctorCode);
        Assert.True(profile.DoctorProfile.IsAdvisor);
        Assert.Equal("Computer Science", profile.DoctorProfile.Specialization);
        Assert.Null(profile.AffairsProfile);
    }

    [Fact]
    public async Task GetProfileMe_DoctorAdmin_WithDoctorRecord_ReturnsDoctorProfile()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "docadmin_test", UserRoles.DoctorAdmin, nationalId: "SECRET-NID-DA"));
            db.Doctors.Add(new Doctor
            {
                DoctorUserId = userId,
                DoctorCode = "DOC-1002",
                IsAdvisor = false,
                Specialization = "Information Systems"
            });
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.DoctorAdmin);
        var response = await client.GetAsync("/api/profile/me");
        var rawJson = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nationalId", rawJson, StringComparison.OrdinalIgnoreCase);

        var profile = JsonSerializer.Deserialize<UserProfileDto>(rawJson, JsonOptions);
        Assert.NotNull(profile);
        Assert.Equal(userId, profile.UserId);
        Assert.Equal(UserRoles.DoctorAdmin, profile.Role);
        Assert.NotNull(profile.DoctorProfile);
        Assert.Equal("DOC-1002", profile.DoctorProfile.DoctorCode);
        Assert.False(profile.DoctorProfile.IsAdvisor);
        Assert.Equal("Information Systems", profile.DoctorProfile.Specialization);
        Assert.Null(profile.AffairsProfile);
    }

    [Fact]
    public async Task GetProfileMe_DoctorAdmin_WithoutDoctorRecord_ReturnsNotFoundProfileNotFound()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "doctoradmin_missing_doc", UserRoles.DoctorAdmin));
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.DoctorAdmin);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(UserProfileErrorCodes.ProfileNotFound, problem.Title);
    }

    [Fact]
    public async Task GetProfileMe_Affairs_ReturnsAffairsProfileAndNullDoctorProfile()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "affairs_test", UserRoles.Affairs));
            db.StudentAffairs.Add(new StudentAffair
            {
                AffairsUserId = userId,
                EmployeeNumber = "EMP-AFF-900",
                JobTitle = "Senior Affairs Specialist"
            });
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Affairs);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
        Assert.NotNull(profile);
        Assert.Equal(UserRoles.Affairs, profile.Role);
        Assert.Null(profile.DoctorProfile);
        Assert.NotNull(profile.AffairsProfile);
        Assert.Equal("EMP-AFF-900", profile.AffairsProfile.EmployeeNumber);
        Assert.Equal("Senior Affairs Specialist", profile.AffairsProfile.JobTitle);
    }

    [Fact]
    public async Task GetProfileMe_Admin_WithAdminRecord_ReturnsBaseProfileWithNullRoleProfiles()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "admin_test", UserRoles.Admin));
            db.Admins.Add(new Admin { AdminUserId = userId });
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Admin);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
        Assert.NotNull(profile);
        Assert.Equal(UserRoles.Admin, profile.Role);
        Assert.Null(profile.DoctorProfile);
        Assert.Null(profile.AffairsProfile);
    }

    [Theory]
    [InlineData(UserRoles.Student)]
    [InlineData(UserRoles.Control)]
    public async Task GetProfileMe_ExcludedRoles_ReturnsForbidden(string role)
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, $"excluded_{role}", role));
        });

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetProfileMe_Unauthenticated_ReturnsUnauthorized()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(UserRoles.Doctor)]
    [InlineData(UserRoles.Affairs)]
    [InlineData(UserRoles.Admin)]
    public async Task GetProfileMe_MissingRoleTableRow_ReturnsNotFoundProfileNotFound(string role)
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, $"missing_{role}", role));
        });

        using var client = factory.CreateAuthenticatedClient(userId, role);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(UserProfileErrorCodes.ProfileNotFound, problem.Title);
    }

    [Fact]
    public async Task GetProfileMe_DisabledAccount_ReturnsForbiddenAccountDisabled()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "disabled_doc", UserRoles.Doctor, isActive: false));
            db.Doctors.Add(new Doctor { DoctorUserId = userId, DoctorCode = "DOC-DIS-1", IsAdvisor = false });
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Doctor);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(UserProfileErrorCodes.AccountDisabled, problem.Title);
    }

    [Fact]
    public async Task GetProfileMe_StaleJwtRoleChangedToStudentInDb_ReturnsForbiddenRoleNotSupported()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "demoted_user", UserRoles.Student));
        });

        // Token still carries an older 'doctor' claim, but DB role is now 'student'.
        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Doctor);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(UserProfileErrorCodes.RoleNotSupported, problem.Title);
    }

    [Fact]
    public async Task GetProfileMe_DeletedUser_ReturnsNotFoundUserNotFound()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var missingUserId = Guid.NewGuid().ToString();

        using var client = factory.CreateAuthenticatedClient(missingUserId, UserRoles.Admin);
        var response = await client.GetAsync("/api/profile/me");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(problem);
        Assert.Equal(UserProfileErrorCodes.UserNotFound, problem.Title);
    }

    [Fact]
    public async Task GetProfileMe_ClientQueryUserIdIgnored_ReturnsAuthenticatedUsersOwnProfile()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var doctorAId = Guid.NewGuid().ToString();
        var doctorBId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(doctorAId, "doctor_a", UserRoles.Doctor));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorAId, DoctorCode = "DOC-A", IsAdvisor = false, Specialization = "Spec A" });

            db.Users.Add(CreateUser(doctorBId, "doctor_b", UserRoles.Doctor));
            db.Doctors.Add(new Doctor { DoctorUserId = doctorBId, DoctorCode = "DOC-B", IsAdvisor = true, Specialization = "Spec B" });
        });

        using var client = factory.CreateAuthenticatedClient(doctorAId, UserRoles.Doctor);
        var response = await client.GetAsync($"/api/profile/me?userId={doctorBId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
        Assert.NotNull(profile);
        Assert.Equal(doctorAId, profile.UserId);
        Assert.Equal("Spec A", profile.DoctorProfile?.Specialization);
    }

    [Fact]
    public async Task GetAuthMe_Student_RemainsUnchangedAndReturnsOk()
    {
        await using var factory = new ProfileTestWebApplicationFactory();
        var userId = Guid.NewGuid().ToString();
        await factory.SeedAsync(db =>
        {
            db.Users.Add(CreateUser(userId, "student_auth_me", UserRoles.Student));
        });

        using var client = factory.CreateAuthenticatedClient(userId, UserRoles.Student);
        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var currentUser = await response.Content.ReadFromJsonAsync<CurrentUserDto>(JsonOptions);
        Assert.NotNull(currentUser);
        Assert.Equal(userId, currentUser.UserId);
        Assert.Equal(UserRoles.Student, currentUser.Role);
    }

    private static User CreateUser(
        string userId,
        string username,
        string role,
        bool isActive = true,
        string? nationalId = null) => new()
        {
            UserId = userId,
            Username = username,
            Email = $"{username}@uniway.test",
            FullName = $"Test {username}",
            Role = role,
            PasswordHash = "HASHED-VALUE-NEVER-EXPOSED",
            NationalId = nationalId ?? $"NID-{userId[..8]}",
            Phone = "+201000000000",
            Address = "Cairo",
            Gender = "Male",
            DateOfBirth = new DateOnly(1990, 5, 15),
            IsActive = isActive,
            CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        };

    private sealed class ProfileTestWebApplicationFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"UniWayProfileTests_{Guid.NewGuid():N}";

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

                // Ensure JwtBearer validates with the same test signing key regardless of local User Secrets.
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
