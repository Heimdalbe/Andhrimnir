using Andhrimnir.Persistence;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace Andhrimnir.IntegrationTests;

public sealed class MySqlFixture : IAsyncLifetime
{
    private MySqlContainer? container;
    private string connectionString = "";

    public async Task InitializeAsync()
    {
        var local = Environment.GetEnvironmentVariable("ANDHRIMNIR_INTEGRATION_MYSQL");
        if (string.IsNullOrEmpty(local))
        {
            container = new MySqlBuilder().WithImage("mysql:8.4").WithEnvironment("MYSQL_ROOT_HOST", "%").Build();
            await container.StartAsync();
            connectionString = new MySqlConnectionStringBuilder(container.GetConnectionString()) { UserID = "root" }.ConnectionString;
            return;
        }

        var connection = new MySqlConnectionStringBuilder(local);
        if (connection.Server is not ("127.0.0.1" or "localhost"))
            throw new InvalidOperationException("Integration tests require a local MySQL instance.");
        connectionString = connection.ConnectionString;
    }

    public AndhrimnirDbContext CreateContext(string testDatabase)
    {
        var connection = new MySqlConnectionStringBuilder(connectionString) { Database = testDatabase };
        var options = new DbContextOptionsBuilder<AndhrimnirDbContext>()
            .UseMySql(connection.ConnectionString, new MySqlServerVersion(new Version(8, 4))).Options;
        return new AndhrimnirDbContext(options);
    }

    public async Task DisposeAsync()
    {
        if (container is not null) await container.DisposeAsync();
    }
}

[CollectionDefinition("MySQL")]
public sealed class MySqlCollection : ICollectionFixture<MySqlFixture>;
