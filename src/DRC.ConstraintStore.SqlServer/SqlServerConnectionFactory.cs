using System.Data;
using Microsoft.Data.SqlClient;
using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.SqlServer;

public class SqlServerConnectionFactory<TOptions> : BaseConnectionFactory<TOptions> where TOptions : IConstraintStoreOptions
{
    public SqlServerConnectionFactory(TOptions options) : base(options)
    {
    }

    protected override IDbConnection CreateConnectionCore()
    {
        return new SqlConnection(Options.ConnectionString);
    }

    // Small connectivity check / provider initialization
    protected override void InitializeProviderBatteries()
    {
        try
        {
            using var conn = CreateConnectionCore();
            conn.Open();
            using var cmd = conn.CreateCommand();
            // Simple sanity check
            cmd.CommandText = "SELECT 1;";
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Swallow - higher layers handle runtime failures
        }
    }
}

