using System.Data;
using System.Globalization;
using Dapper;
using ConstraintStore;
using ConstraintStore.Infrastructure;
using Constraint = ConstraintStore.Constraint;

namespace DRC.ConstraintStore.Sqlite;

public class SqliteConstraintStore<TOptions> : BaseConstraintStore<TOptions> where TOptions : IConstraintStoreOptions
{
    private readonly BaseConnectionFactory<TOptions> _connectionFactory;
    private readonly TOptions _options;

    public SqliteConstraintStore(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
        _connectionFactory = connectionFactory;
        _options = options;
    }

    // Try to reserve a specific key for a stream. Returns true if reservation succeeded.
    protected override async Task<bool> TryReserveCore(string domain, string ns, string streamId, string keyName, string keyValue, TimeSpan ttl)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var now = DateTime.UtcNow;
        var expires = now.Add(ttl);

        // First check if an exact key row exists
        var existsSql = $"SELECT Expires FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName AND KeyValue = @KeyValue LIMIT 1;";

        using (var tx = conn.BeginTransaction())
        {
            var existing = await conn.QueryFirstOrDefaultAsync<dynamic>(existsSql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue }, tx).ConfigureAwait(false);

            if (existing == null)
            {
                // Try to insert a new reservation. This may fail if a concurrent inserter wins the race.
                var insertSql = $"INSERT INTO {table} (Domain, Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc) VALUES (@Domain, @Namespace, @StreamId, @KeyName, @KeyValue, @Expires, @CreatedUtc);";
                try
                {
                    await conn.ExecuteAsync(insertSql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue, Expires = expires.ToString("o"), CreatedUtc = now.ToString("o") }, tx).ConfigureAwait(false);
                    tx.Commit();
                    return true;
                }
                catch (Exception)
                {
                    // Insert failed (likely due to concurrent insert). Rollback and fall through to re-check the row.
                    tx.Rollback();
                }
            }
            else
            {
                // There is an existing reservation row; check if it's expired and can be overwritten
                string? expiresStr = existing.Expires as string;
                var expired = true;
                if (!string.IsNullOrEmpty(expiresStr) && DateTime.TryParse(expiresStr, null, DateTimeStyles.AdjustToUniversal, out var existingExpires))
                {
                    expired = existingExpires <= now;
                }

                if (!expired)
                {
                    // Active reservation present
                    tx.Rollback();
                    return false;
                }

                // Existing reservation is expired � attempt to update it
                var updateSql = $"UPDATE {table} SET Expires = @Expires, CreatedUtc = @CreatedUtc WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName AND KeyValue = @KeyValue;";
                await conn.ExecuteAsync(updateSql, new { Expires = expires.ToString("o"), CreatedUtc = now.ToString("o"), Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue }, tx).ConfigureAwait(false);
                tx.Commit();
                return true;
            }
        }

        // If we reached here it means an insert attempt failed due to a race. Re-query without the old transaction and try to overwrite if expired.
        using (var tx2 = conn.BeginTransaction())
        {
            var existing2 = await conn.QueryFirstOrDefaultAsync<dynamic>(existsSql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue }, tx2).ConfigureAwait(false);
            if (existing2 == null)
            {
                // Unexpected: no row after failed insert -> try a single insert attempt again
                var insertSql = $"INSERT INTO {table} (Domain, Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc) VALUES (@Domain, @Namespace, @StreamId, @KeyName, @KeyValue, @Expires, @CreatedUtc);";
                try
                {
                    await conn.ExecuteAsync(insertSql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue, Expires = expires.ToString("o"), CreatedUtc = now.ToString("o") }, tx2).ConfigureAwait(false);
                    tx2.Commit();
                    return true;
                }
                catch (Exception)
                {
                    tx2.Rollback();
                    return false;
                }
            }

            // Check expiry on the re-fetched row
            string? expiresStr2 = existing2.Expires as string;
            var expired2 = true;
            if (!string.IsNullOrEmpty(expiresStr2) && DateTime.TryParse(expiresStr2, null, DateTimeStyles.AdjustToUniversal, out var existingExpires2))
            {
                expired2 = existingExpires2 <= now;
            }

            if (!expired2)
            {
                tx2.Rollback();
                return false;
            }

            // Overwrite expired reservation
            var updateSql2 = $"UPDATE {table} SET Expires = @Expires, CreatedUtc = @CreatedUtc WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName AND KeyValue = @KeyValue;";
            await conn.ExecuteAsync(updateSql2, new { Expires = expires.ToString("o"), CreatedUtc = now.ToString("o"), Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue }, tx2).ConfigureAwait(false);
            tx2.Commit();
            return true;
        }
    }

    // Confirm: mark reservation as confirmed by setting a long expiration (effectively permanent)
    protected override async Task ConfirmCore(string domain, string ns, string streamId, string keyName)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        // Set Expires to a far future date to indicate confirmed
        var confirmDate = DateTime.MaxValue.ToUniversalTime().ToString("o");
        var sql = $"UPDATE {table} SET Expires = @Expires WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName;";
        await conn.ExecuteAsync(sql, new { Expires = confirmDate, Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName }).ConfigureAwait(false);
    }

    // Release a specific key reservation
    protected override async Task ReleaseCore(string domain, string ns, string streamId, string keyName)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"DELETE FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName;";
        await conn.ExecuteAsync(sql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName }).ConfigureAwait(false);
    }

    // Release all keys for a stream
    protected override async Task ReleaseAllForStreamCore(string domain, string ns, string streamId)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"DELETE FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId;";
        await conn.ExecuteAsync(sql, new { Domain = domain, Namespace = ns, StreamId = streamId }).ConfigureAwait(false);
    }

    // Clean up expired reservations
    protected override async Task CleanUpCore()
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var now = DateTime.UtcNow;
        var sql = $"DELETE FROM {table} WHERE Expires <= @Now;";
        await conn.ExecuteAsync(sql, new { Now = now.ToString("o") }). ConfigureAwait(false);
    }

    // Helper examples for provider-specific operations (kept public for tests if needed)
    public async Task<IEnumerable<Constraint>> ListConstraintsAsync(CancellationToken ct = default)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"SELECT Domain, Namespace as Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc FROM {table};";
        var rows = await conn.QueryAsync(sql);
        var result = rows.Select(r => new Constraint((string)r.Domain, (string)r.Namespace, (string)r.StreamId, (string)r.KeyName, (string)r.KeyValue, DateTime.Parse((string)r.Expires)));
        return result;
    }
}
