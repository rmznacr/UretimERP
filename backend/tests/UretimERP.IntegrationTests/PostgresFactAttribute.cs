namespace UretimERP.IntegrationTests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("URETIMERP_TEST_POSTGRES")))
            Skip = "Set URETIMERP_TEST_POSTGRES to an isolated PostgreSQL connection string to run integration tests.";
    }
}
