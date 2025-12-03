using System.Data;
using Dapper;
using ConstraintStore;
using ConstraintStore.Infrastructure;
using Constraint = ConstraintStore.Constraint;

namespace DRC.ConstraintStore.PostgreSQL;

public class PostgreSqlConstraintStore<TOptions> : BaseConstraintStore<TOptions> where TOptions : IConstraintStoreOptions
{
    private readonly BaseConnectionFactory<TOptions> _connectionFactory;
    private readonly TOptions _options;

    public PostgreSqlConstraintStore(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
        _connectionFactory = connectionFactory;
        _options = options;
    }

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
                var insertSql = $"INSERT INTO {table} (Domain, Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc) VALUES (@Domain, @Namespace, @StreamId, @KeyName, @KeyValue, @Expires, @CreatedUtc);";
                try
                {
                    await conn.ExecuteAsync(insertSql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue, Expires = expires, CreatedUtc = now }, tx).ConfigureAwait(false);
                    tx.Commit();
                    return true;
                }
                catch (Npgsql.PostgresException pgEx)
                {
                    // 23505 -> unique_violation (concurrent insert)
                    if (pgEx.SqlState == "23505")
                    {
                        tx.Rollback();
                    }
                    else
                    {
                        tx.Rollback();
                        throw;
                    }
                }
                catch (Exception)
                {
                    tx.Rollback();
                }
            }
            else
            {
                DateTime? existingExpires = existing.expires as DateTime? ?? (existing.Expires as DateTime?);
                var expired = true;
                if (existingExpires.HasValue)
                {
                    expired = existingExpires.Value <= now;
                }

                if (!expired)
                {
                    tx.Rollback();
                    return false;
                }

                var updateSql = $"UPDATE {table} SET Expires = @Expires, CreatedUtc = @CreatedUtc WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName AND KeyValue = @KeyValue;";
                await conn.ExecuteAsync(updateSql, new { Expires = expires, CreatedUtc = now, Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue }, tx).ConfigureAwait(false);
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
                var insertSql = $"INSERT INTO {table} (Domain, Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc) VALUES (@Domain, @Namespace, @StreamId, @KeyName, @KeyValue, @Expires, @CreatedUtc);";
                try
                {
                    await conn.ExecuteAsync(insertSql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue, Expires = expires, CreatedUtc = now }, tx2).ConfigureAwait(false);
                    tx2.Commit();
                    return true;
                }
                catch (Npgsql.PostgresException pgEx)
                {
                    if (pgEx.SqlState == "23505")
                    {
                        tx2.Rollback();
                        return false;
                    }

                    tx2.Rollback();
                    throw;
                }
                catch (Exception)
                {
                    tx2.Rollback();
                    return false;
                }
            }

            DateTime? existingExpires2 = existing2.expires as DateTime? ?? (existing2.Expires as DateTime?);
            var expired2 = true;
            if (existingExpires2.HasValue)
            {
                expired2 = existingExpires2.Value <= now;
            }

            if (!expired2)
            {
                tx2.Rollback();
                return false;
            }

            var updateSql2 = $"UPDATE {table} SET Expires = @Expires, CreatedUtc = @CreatedUtc WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName AND KeyValue = @KeyValue;";
            await conn.ExecuteAsync(updateSql2, new { Expires = expires, CreatedUtc = now, Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName, KeyValue = keyValue }, tx2).ConfigureAwait(false);
            tx2.Commit();
            return true;
        }
    }

    protected override async Task ConfirmCore(string domain, string ns, string streamId, string keyName)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var confirmDate = DateTime.MaxValue.ToUniversalTime();
        var sql = $"UPDATE {table} SET Expires = @Expires WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName;";
        await conn.ExecuteAsync(sql, new { Expires = confirmDate, Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName }).ConfigureAwait(false);
    }

    protected override async Task ReleaseCore(string domain, string ns, string streamId, string keyName)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"DELETE FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName;";
        await conn.ExecuteAsync(sql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName }).ConfigureAwait(false);
    }

    protected override async Task ReleaseAllForStreamCore(string domain, string ns, string streamId)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"DELETE FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId;";
        await conn.ExecuteAsync(sql, new { Domain = domain, Namespace = ns, StreamId = streamId }).ConfigureAwait(false);
    }

    protected override async Task CleanUpCore()
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var now = DateTime.UtcNow;
        var sql = $"DELETE FROM {table} WHERE Expires <= @Now;";
        await conn.ExecuteAsync(sql, new { Now = now }). ConfigureAwait(false);
    }

    public async Task<IEnumerable<Constraint>> ListConstraintsAsync(CancellationToken ct = default)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"SELECT Domain, Namespace as Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc FROM {table};";
        var rows = await conn.QueryAsync(sql);
        var result = rows.Select(r => new Constraint((string)r.Domain, (string)r.Namespace, (string)r.StreamId, (string)r.KeyName, (string)r.KeyValue, (DateTime)r.Expires));
        return result;
    }
}

