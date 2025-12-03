using System.Data;
using Microsoft.Data.Sqlite;
using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.Sqlite;

public class SqliteConnectionFactory<TOptions> : BaseConnectionFactory<TOptions> where TOptions : IConstraintStoreOptions
{
    public SqliteConnectionFactory(TOptions options) : base(options)
    {
    }
    protected override IDbConnection CreateConnectionCore()
    {
        var conn = new SqliteConnection(Options.ConnectionString);
        return conn;
    }

    // Ensure SQLite has necessary setup (e.g. enable WAL, set foreign keys)
    protected override void InitializeProviderBatteries()
    {
        try
        {
            using var conn = CreateConnectionCore();
            conn.Open();
            // Enable foreign keys and WAL for better concurrency
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL;";
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Swallow initialization errors; higher layers can handle runtime failures.
        }
    }
}
