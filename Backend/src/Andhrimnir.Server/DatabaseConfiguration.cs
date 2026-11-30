using Andhrimnir.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Andhrimnir.Server;

internal static class DatabaseConfiguration
{
    private static readonly MySqlServerVersion ServerVersion = new(new Version(8, 4));

    public static string? LoadConnectionString(string contentRoot)
    {
        var projectEnv = Path.Combine(contentRoot, "src", "Andhrimnir.Server", ".env");
        var envPath = File.Exists(projectEnv) ? projectEnv : Path.Combine(contentRoot, ".env");

        if (File.Exists(envPath))
            DotNetEnv.Env.NoClobber().Load(envPath);

        return Environment.GetEnvironmentVariable("DB_CONNECTION");
    }

    public static void Configure(DbContextOptionsBuilder options, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            options.UseMySql(ServerVersion);
        else
            options.UseMySql(connectionString, ServerVersion);
    }
}

public sealed class AndhrimnirDbContextFactory : IDesignTimeDbContextFactory<AndhrimnirDbContext>
{
    public AndhrimnirDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AndhrimnirDbContext>();
        var connectionString = DatabaseConfiguration.LoadConnectionString(Directory.GetCurrentDirectory());
        DatabaseConfiguration.Configure(options, connectionString);
        return new AndhrimnirDbContext(options.Options);
    }
}
