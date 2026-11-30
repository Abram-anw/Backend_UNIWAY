using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace UniWay.Infrastructure.Persistence.Context;

/// <summary>
/// Design-time factory used only by `dotnet ef` so migrations can be generated before
/// WebApi DI is wired up in Phase D. It reads the same appsettings + environment
/// overrides the application will use; it contains no secrets.
/// </summary>
public sealed class UniWayDbContextFactory : IDesignTimeDbContextFactory<UniWayDbContext>
{
    public UniWayDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(FindContentRoot())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is required to create UniWayDbContext at design time.");
        }

        var options = new DbContextOptionsBuilder<UniWayDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new UniWayDbContext(options);
    }

    private static string FindContentRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "appsettings.json")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return Directory.GetCurrentDirectory();
    }
}
