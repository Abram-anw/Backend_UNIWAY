using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using UniWay.Domain.Enums;
using UniWay.Infrastructure.Identity;
using UniWay.Infrastructure.Persistence.Context;
using UniWay.Infrastructure.Persistence.Entities;
using UniWay.Infrastructure.Persistence.Seed;
using Xunit;

namespace UniWay.Tests;

public sealed class DevAccountSeederTests
{
    [Fact]
    public async Task SeedAsync_FreshDatabase_CreatesDoctorRecordForDoctorAdmin()
    {
        await using var db = CreateInMemoryContext();
        var seeder = CreateSeeder(db);

        var summary = await seeder.SeedAsync();

        Assert.Contains("doctor01", summary.CreatedUsernames);
        var doctorUser = await db.Users.SingleAsync(u => u.Username == "doctor01");
        var normalDoctorProfile = await db.Doctors.SingleOrDefaultAsync(d => d.DoctorUserId == doctorUser.UserId);
        Assert.NotNull(normalDoctorProfile);
        Assert.Equal("DOC-DEV-001", normalDoctorProfile.DoctorCode);

        Assert.Contains("doctoradmin01", summary.CreatedUsernames);
        var doctorAdminUser = await db.Users.SingleAsync(u => u.Username == "doctoradmin01");
        Assert.Equal(UserRoles.DoctorAdmin, doctorAdminUser.Role);

        var doctorProfile = await db.Doctors.SingleOrDefaultAsync(d => d.DoctorUserId == doctorAdminUser.UserId);
        Assert.NotNull(doctorProfile);
        Assert.Equal("DOC-DEV-002", doctorProfile.DoctorCode);
        Assert.False(doctorProfile.IsAdvisor);
        Assert.Equal("General Medicine", doctorProfile.Specialization);
    }

    [Fact]
    public async Task SeedAsync_ExistingDoctorAdminWithoutDoctorRow_SkipsWithoutRetroactiveInsert()
    {
        await using var db = CreateInMemoryContext();
        var existingUserId = Guid.NewGuid().ToString();
        db.Users.Add(new User
        {
            UserId = existingUserId,
            Username = "doctoradmin01",
            Email = "doctoradmin01@uniway.test",
            FullName = "Existing Doctor Admin",
            Role = UserRoles.DoctorAdmin,
            NationalId = "EXIST-NID-0001",
            PasswordHash = "EXISTING-HASH",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var seeder = CreateSeeder(db);
        var summary = await seeder.SeedAsync();

        Assert.Contains("doctoradmin01", summary.SkippedUsernames);
        Assert.DoesNotContain("doctoradmin01", summary.CreatedUsernames);
        Assert.False(await db.Doctors.AnyAsync(d => d.DoctorUserId == existingUserId));
    }

    private static UniWayDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<UniWayDbContext>()
            .UseInMemoryDatabase($"UniWaySeederTests_{Guid.NewGuid():N}")
            .Options;
        return new UniWayDbContext(options);
    }

    private static DevAccountSeeder CreateSeeder(UniWayDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["SeedDevAccounts"] = "true" })
            .Build();

        return new DevAccountSeeder(
            db,
            new PasswordHashService(),
            new FakeHostEnvironment { EnvironmentName = Environments.Development },
            config,
            NullLogger<DevAccountSeeder>.Instance);
    }

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "UniWay.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
