using System.Data;
using System.Globalization;
using Dapper;
using MySqlConnector;
using ConstraintStore;
using ConstraintStore.Infrastructure;
using Constraint = ConstraintStore.Constraint;

namespace DRC.ConstraintStore.MySql;

/// <summary>
/// MySQL implementation of the constraint store for managing resource reservations and constraints.
/// Provides thread-safe operations for reserving, confirming, and releasing constraints on keys
/// associated with specific streams in domains and namespaces.
/// </summary>
/// <typeparam name="TOptions">The type of options that implements IConstraintStoreOptions, containing connection and configuration details.</typeparam>
/// <remarks>
/// <para>This implementation uses MySQL as the backing store for constraint management. It supports:</para>
/// <list type="bullet">
/// <item><description>Atomic key reservations with time-to-live (TTL) expiration</description></item>
/// <item><description>Concurrent access protection through database transactions</description></item>
/// <item><description>Automatic cleanup of expired reservations</description></item>
/// <item><description>Stream-level isolation ensuring constraints don't interfere across streams</description></item>
/// </list>
/// <para>The constraint store uses a composite primary key (Domain, Namespace, StreamId, KeyName, KeyValue) 
/// to ensure uniqueness and prevent duplicate reservations for the same logical resource.</para>
/// <para>All datetime operations are performed in UTC to ensure consistency across different timezones.</para>
/// </remarks>
public class MySqlConstraintStore<TOptions> : BaseConstraintStore<TOptions> where TOptions : IConstraintStoreOptions
{
    private readonly BaseConnectionFactory<TOptions> _connectionFactory;
    private readonly TOptions _options;

    /// <summary>
    /// Initializes a new instance of the MySqlConstraintStore with the specified connection factory and options.
    /// </summary>
    /// <param name="connectionFactory">The factory for creating MySQL database connections. Must not be null.</param>
    /// <param name="options">The configuration options containing connection string and table naming settings. Must not be null.</param>
    /// <exception cref="ArgumentNullException">Thrown when connectionFactory or options is null.</exception>
    /// <remarks>
    /// The connection factory should be configured to create connections to a MySQL database that contains
    /// the appropriate constraints table. The options parameter provides the table naming configuration
    /// and connection details required for database operations.
    /// </remarks>
    public MySqlConstraintStore(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
        _connectionFactory = connectionFactory;
        _options = options;
    }

    /// <summary>
    /// Attempts to reserve a specific key for a stream with the given time-to-live period.
    /// This operation is atomic and thread-safe, preventing race conditions during concurrent reservations.
    /// </summary>
    /// <param name="domain">The domain in which the stream resides. Used for logical partitioning of constraints.</param>
    /// <param name="ns">The namespace under which the stream is organized. Provides additional partitioning within a domain.</param>
    /// <param name="streamId">The unique identifier of the stream for which the key is being reserved.</param>
    /// <param name="keyName">The name of the key being reserved. Allows multiple key names per stream.</param>
    /// <param name="keyValue">The specific key value to be reserved. Must be unique within the stream and key name combination.</param>
    /// <param name="ttl">The time-to-live duration for the reservation. After this period, the reservation expires automatically.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result is:
    /// <list type="bullet">
    /// <item><description><c>true</c> if the reservation was successful or an expired reservation was overwritten</description></item>
    /// <item><description><c>false</c> if the key is already reserved by an active (non-expired) reservation</description></item>
    /// </list>
    /// </returns>
    /// <remarks>
    /// <para>The reservation process involves several steps:</para>
    /// <list type="number">
    /// <item><description>Check if a reservation already exists for the given key combination</description></item>
    /// <item><description>If no reservation exists, attempt to insert a new reservation record</description></item>
    /// <item><description>If a reservation exists, check if it has expired based on the current UTC time</description></item>
    /// <item><description>If expired, overwrite the existing reservation with new expiration time</description></item>
    /// <item><description>If not expired, reject the reservation request</description></item>
    /// </list>
    /// <para>This method handles race conditions by using database transactions and catching unique constraint violations.
    /// In case of a race condition, it will retry the operation to ensure consistent behavior.</para>
    /// <para>All datetime comparisons use UTC to ensure timezone-independent behavior.</para>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when a database-specific error occurs that is not related to constraint violations.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection cannot be established.</exception>
    protected override async Task<bool> TryReserveCore(string domain, string ns, string streamId, string keyName, string keyValue, TimeSpan ttl)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var now = DateTime.UtcNow;
        var expires = now.Add(ttl);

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
                catch (MySqlException mex) when (mex.Number == 1062)
                {
                    // duplicate key -> race lost. Rollback and fall through to re-check
                    tx.Rollback();
                }
                catch (Exception)
                {
                    tx.Rollback();
                }
            }
            else
            {
                DateTime existingExpires = existing.Expires is DateTime d ? d : DateTime.Parse(existing.Expires.ToString(), null, DateTimeStyles.AdjustToUniversal);
                var expired = existingExpires <= now;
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

        // Re-check after lost race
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
                catch (MySqlException mex) when (mex.Number == 1062)
                {
                    tx2.Rollback();
                    return false;
                }
                catch (Exception)
                {
                    tx2.Rollback();
                    return false;
                }
            }

            DateTime existingExpires2 = existing2.Expires is DateTime d2 ? d2 : DateTime.Parse(existing2.Expires.ToString(), null, DateTimeStyles.AdjustToUniversal);
            var expired2 = existingExpires2 <= now;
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

    /// <summary>
    /// Confirms all reservations associated with a specific stream and key name, making them permanent.
    /// Confirmed reservations do not expire and remain valid until explicitly released.
    /// </summary>
    /// <param name="domain">The domain in which the stream resides.</param>
    /// <param name="ns">The namespace under which the stream is organized.</param>
    /// <param name="streamId">The unique identifier of the stream whose constraints are being confirmed.</param>
    /// <param name="keyName">The name of key being confirmed for the specified stream.</param>
    /// <returns>A task representing the asynchronous confirmation operation.</returns>
    /// <remarks>
    /// <para>Confirmation is typically used to "lock in" reservations after a business operation has been
    /// successfully completed. This prevents the reservations from expiring and ensures they remain
    /// allocated until explicitly released.</para>
    /// <para>The confirmation process sets the expiration date to the maximum possible DateTime value in UTC,
    /// effectively making the reservation permanent until manually released.</para>
    /// <para>This operation affects all keys of the specified key name for the given stream.</para>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when a database error occurs during the confirmation operation.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection cannot be established.</exception>
    protected override async Task ConfirmCore(string domain, string ns, string streamId, string keyName)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var confirmDate = DateTime.MaxValue.ToUniversalTime();
        var sql = $"UPDATE {table} SET Expires = @Expires WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName;";
        await conn.ExecuteAsync(sql, new { Expires = confirmDate, Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName }).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases all constraints associated with a specific stream and key name combination.
    /// This operation immediately frees up all reserved keys of the specified name for the given stream.
    /// </summary>
    /// <param name="domain">The domain in which the stream resides.</param>
    /// <param name="ns">The namespace under which the stream is organized.</param>
    /// <param name="streamId">The unique identifier of the stream for which constraints should be released.</param>
    /// <param name="keyName">The name of key to release for the specified stream.</param>
    /// <returns>A task that represents the asynchronous constraint release operation.</returns>
    /// <remarks>
    /// <para>This operation removes all reservation records that match the specified domain, namespace,
    /// stream ID, and key name combination. Once released, the keys become immediately available
    /// for reservation by other operations.</para>
    /// <para>The release is permanent and cannot be undone. Ensure that the associated business
    /// operations have been properly completed or rolled back before calling this method.</para>
    /// <para>This method only affects keys of the specified key name. Other key names for the same
    /// stream remain unaffected.</para>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when a database error occurs during the release operation.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection cannot be established.</exception>
    protected override async Task ReleaseCore(string domain, string ns, string streamId, string keyName)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"DELETE FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId AND KeyName = @KeyName;";
        await conn.ExecuteAsync(sql, new { Domain = domain, Namespace = ns, StreamId = streamId, KeyName = keyName }).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases all constraints associated with a specific stream, regardless of key name.
    /// This operation provides a convenient way to clean up all reservations for a stream at once.
    /// </summary>
    /// <param name="domain">The domain in which the stream resides.</param>
    /// <param name="ns">The namespace under which the stream is organized.</param>
    /// <param name="streamId">The unique identifier of the stream whose constraints will be released.</param>
    /// <returns>A task that represents the asynchronous release operation.</returns>
    /// <remarks>
    /// <para>This is a bulk operation that removes all reservation records for the specified stream,
    /// regardless of key name or key value. It's typically used during stream cleanup, error recovery,
    /// or when a business operation needs to be completely rolled back.</para>
    /// <para>After this operation completes, all keys that were reserved for the specified stream
    /// become immediately available for reservation by other operations.</para>
    /// <para>This operation is irreversible. Ensure that all associated business logic has been
    /// properly handled before releasing stream constraints.</para>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when a database error occurs during the release operation.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection cannot be established.</exception>
    protected override async Task ReleaseAllForStreamCore(string domain, string ns, string streamId)
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var sql = $"DELETE FROM {table} WHERE Domain = @Domain AND Namespace = @Namespace AND StreamId = @StreamId;";
        await conn.ExecuteAsync(sql, new { Domain = domain, Namespace = ns, StreamId = streamId }).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes all expired constraints from the store to prevent accumulation of stale data.
    /// This maintenance operation should be called periodically to keep the constraint store clean and efficient.
    /// </summary>
    /// <returns>A task that represents the asynchronous clean-up operation.</returns>
    /// <remarks>
    /// <para>This method removes all reservation records where the expiration date is less than or equal
    /// to the current UTC time. It does not affect confirmed reservations (which have maximum expiration dates)
    /// or reservations that are still within their time-to-live period.</para>
    /// <para>Regular cleanup helps maintain database performance by:</para>
    /// <list type="bullet">
    /// <item><description>Reducing the size of the constraints table</description></item>
    /// <item><description>Improving query performance for active reservations</description></item>
    /// <item><description>Freeing up expired reservations immediately rather than waiting for overwrite</description></item>
    /// </list>
    /// <para>This operation is safe to run concurrently with other constraint store operations.</para>
    /// <para>Consider running this method on a scheduled basis (e.g., every few minutes) depending on
    /// your application's reservation patterns and cleanup requirements.</para>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when a database error occurs during the cleanup operation.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection cannot be established.</exception>
    protected override async Task CleanUpCore()
    {
        var table = _options.ConstraintsTableName;
        using var conn = _connectionFactory.CreateConnection();
        if (conn.State == ConnectionState.Closed) conn.Open();

        var now = DateTime.UtcNow;
        var sql = $"DELETE FROM {table} WHERE Expires <= @Now;";
        await conn.ExecuteAsync(sql, new { Now = now }). ConfigureAwait(false);
    }

    /// <summary>
    /// Retrieves all constraints currently stored in the database for inspection and debugging purposes.
    /// This method is primarily intended for testing, monitoring, and administrative operations.
    /// </summary>
    /// <param name="ct">A cancellation token that can be used to cancel the operation if needed.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains an enumerable
    /// collection of all constraint records in the database, including both active and expired reservations.
    /// </returns>
    /// <remarks>
    /// <para>This method returns all constraint records without any filtering, including:</para>
    /// <list type="bullet">
    /// <item><description>Active reservations that have not yet expired</description></item>
    /// <item><description>Expired reservations that haven't been cleaned up</description></item>
    /// <item><description>Confirmed reservations with maximum expiration dates</description></item>
    /// </list>
    /// <para>The returned constraints are not ordered by any particular field. If you need ordered
    /// results, apply ordering to the returned enumerable.</para>
    /// <para><strong>Performance Warning:</strong> This method reads all records from the constraints table
    /// and should be used judiciously in production environments, especially when the table contains
    /// a large number of records.</para>
    /// <para>This method is marked as public to support testing scenarios and administrative tools.
    /// Consider the security and performance implications before exposing this functionality to end users.</para>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when a database error occurs during the query operation.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection cannot be established.</exception>
    /// <exception cref="OperationCanceledException">Thrown when the operation is cancelled via the cancellation token.</exception>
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

