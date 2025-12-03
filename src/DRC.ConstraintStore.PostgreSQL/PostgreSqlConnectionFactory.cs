using System.Data;
using Npgsql;
using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.PostgreSQL;

public class PostgreSqlConnectionFactory<TOptions> : BaseConnectionFactory<TOptions> where TOptions : IConstraintStoreOptions
{
    public PostgreSqlConnectionFactory(TOptions options) : base(options)
    {
    }

    protected override IDbConnection CreateConnectionCore()
    {
        if (string.IsNullOrWhiteSpace(Options.ConnectionString))
            throw new ArgumentException("ConnectionString must be provided in options.", nameof(Options));

        return new NpgsqlConnection(Options.ConnectionString);
    }

    // Minimal provider initialization: attempt to open a connection to surface basic connectivity issues early.
    protected override void InitializeProviderBatteries()
    {
        try
        {
            using var conn = CreateConnectionCore();
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1;";
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Swallow initialization errors to match other providers' behaviour;
            // real operations will surface any connection problems.
        }
    }
}

