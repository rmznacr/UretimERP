using Npgsql;

namespace UretimERP.IntegrationTests;

internal sealed class IsolatedPostgresDatabase : IAsyncDisposable
{
    private readonly string _maintenanceConnection;
    private readonly string _databaseName;

    private IsolatedPostgresDatabase(string connectionString, string maintenanceConnection, string databaseName)
    {
        ConnectionString = connectionString;
        _maintenanceConnection = maintenanceConnection;
        _databaseName = databaseName;
    }

    public string ConnectionString { get; }

    public static async Task<IsolatedPostgresDatabase> CreateAsync()
    {
        var configured = Environment.GetEnvironmentVariable("URETIMERP_TEST_POSTGRES");
        var builder = new NpgsqlConnectionStringBuilder(configured);
        if (string.IsNullOrWhiteSpace(builder.Database) || !builder.Database.Contains("test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("URETIMERP_TEST_POSTGRES must name a test database.");

        var databaseName = $"uretimerp_it_{Guid.NewGuid():N}";
        builder.Database = "postgres";
        var maintenanceConnection = builder.ConnectionString;
        await using (var connection = new NpgsqlConnection(maintenanceConnection))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await create.ExecuteNonQueryAsync();
        }

        builder.Database = databaseName;
        return new IsolatedPostgresDatabase(builder.ConnectionString, maintenanceConnection, databaseName);
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_maintenanceConnection);
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE \"{_databaseName}\" WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
    }
}
