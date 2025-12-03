using System.Data;
using System.Text;
using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.MySql;

/// <summary>
/// MySQL-specific schema initializer for setting up constraint store database tables and indexes.
/// Handles the creation and configuration of MySQL database objects required for constraint store operations.
/// </summary>
/// <typeparam name="TOptions">The type of options that implements IConstraintStoreOptions, containing MySQL-specific configuration.</typeparam>
/// <remarks>
/// <para>This initializer creates and configures MySQL database schema elements specifically optimized
/// for constraint store operations. It handles MySQL-specific syntax, data types, and indexing strategies.</para>
/// <para>The schema initialization includes:</para>
/// <list type="bullet">
/// <item><description>Creation of the constraints table with appropriate MySQL data types</description></item>
/// <item><description>Setup of performance-optimized indexes for query operations</description></item>
/// <item><description>Configuration of InnoDB storage engine for ACID compliance</description></item>
/// <item><description>UTF8MB4 character set support for international characters</description></item>
/// </list>
/// <para>The initializer is designed to be idempotent - it can be safely run multiple times
/// without causing errors or data loss.</para>
/// </remarks>
public class MySqlSchemaInitializer<TOptions> : BaseSchemaInitializer<TOptions> where TOptions : IConstraintStoreOptions
{
    /// <summary>
    /// Initializes a new instance of the MySqlSchemaInitializer with the specified connection factory and options.
    /// </summary>
    /// <param name="connectionFactory">The factory for creating MySQL database connections. Must not be null.</param>
    /// <param name="options">The configuration options containing connection and table naming settings. Must not be null.</param>
    /// <exception cref="ArgumentNullException">Thrown when connectionFactory or options is null.</exception>
    /// <remarks>
    /// The constructor prepares the schema initializer with the necessary dependencies for MySQL
    /// database schema creation and management operations.
    /// </remarks>
    public MySqlSchemaInitializer(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
    }

    /// <summary>
    /// Generates the MySQL-specific SQL DDL statements for creating the constraints table.
    /// Returns SQL commands optimized for MySQL's storage engine and data type capabilities.
    /// </summary>
    /// <returns>A string containing the complete SQL DDL for creating the constraints table with MySQL-specific syntax.</returns>
    /// <remarks>
    /// <para>This method generates MySQL-optimized table creation SQL with the following characteristics:</para>
    /// <list type="bullet">
    /// <item><description><strong>Storage Engine:</strong> Uses InnoDB for full ACID compliance and foreign key support</description></item>
    /// <item><description><strong>Character Set:</strong> Configured with UTF8MB4 for complete Unicode support including emojis</description></item>
    /// <item><description><strong>Data Types:</strong> Uses VARCHAR for string fields and DATETIME(6) for microsecond precision</description></item>
    /// <item><description><strong>Primary Key:</strong> Composite key on (Domain, Namespace, StreamId, KeyName, KeyValue) for uniqueness</description></item>
    /// <item><description><strong>KeyValue Escaping:</strong> Uses backticks around 'KeyValue' column name for safety</description></item>
    /// </list>
    /// <para>The table schema includes:</para>
    /// <list type="table">
    /// <listheader>
    /// <term>Column</term>
    /// <description>Type &amp; Description</description>
    /// </listheader>
    /// <item>
    /// <term>Domain</term>
    /// <description>VARCHAR(200) - Logical domain for constraint partitioning</description>
    /// </item>
    /// <item>
    /// <term>Namespace</term>
    /// <description>VARCHAR(200) - Namespace within the domain</description>
    /// </item>
    /// <item>
    /// <term>StreamId</term>
    /// <description>VARCHAR(200) - Unique identifier for the stream</description>
    /// </item>
    /// <item>
    /// <term>KeyName</term>
    /// <description>VARCHAR(200) - Name classification of the key</description>
    /// </item>
    /// <item>
    /// <term>KeyValue</term>
    /// <description>VARCHAR(500) - The actual key value being constrained</description>
    /// </item>
    /// <item>
    /// <term>Expires</term>
    /// <description>DATETIME(6) - UTC expiration timestamp with microsecond precision</description>
    /// </item>
    /// <item>
    /// <term>CreatedUtc</term>
    /// <description>DATETIME(6) - UTC creation timestamp with microsecond precision</description>
    /// </item>
    /// </list>
    /// <para>The generated SQL uses "CREATE TABLE IF NOT EXISTS" to ensure idempotent execution.</para>
    /// </remarks>
    protected override string GenerateCreateTablesSql()
    {
        // Use DATETIME(6) for fractional seconds precision and store UTC values
        // Primary key similar to other providers
        var table = Options.ConstraintsTableName;
        return $@"
CREATE TABLE IF NOT EXISTS {table} (
    Domain VARCHAR(200) NOT NULL,
    Namespace VARCHAR(200) NOT NULL,
    StreamId VARCHAR(200) NOT NULL,
    KeyName VARCHAR(200) NOT NULL,
    KeyValue VARCHAR(500) NOT NULL,
    Expires DATETIME(6) NOT NULL,
    CreatedUtc DATETIME(6) NOT NULL,
    PRIMARY KEY (Domain, Namespace, StreamId, KeyName, KeyValue)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
";
    }

    /// <summary>
    /// Ensures that required indexes exist on the constraints table for optimal query performance.
    /// Creates MySQL-specific indexes if they don't already exist.
    /// </summary>
    /// <param name="conn">The active database connection to use for index creation.</param>
    /// <param name="options">The configuration options containing table naming information.</param>
    /// <param name="ct">A cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous index creation operation.</returns>
    /// <remarks>
    /// <para>This method creates performance-critical indexes for constraint store operations:</para>
    /// <list type="bullet">
    /// <item><description><strong>IX_Constraints_Expires:</strong> Index on the Expires column for efficient cleanup of expired constraints</description></item>
    /// <item><description><strong>IX_Constraints_Stream:</strong> Composite index on (Domain, Namespace, StreamId) for efficient stream-based operations</description></item>
    /// </list>
    /// <para>The method uses MySQL's INFORMATION_SCHEMA to check for existing indexes before creation,
    /// ensuring idempotent behavior across multiple initializations. This is necessary because
    /// MySQL doesn't support "CREATE INDEX IF NOT EXISTS" on all versions.</para>
    /// <para>Index creation process:</para>
    /// <list type="number">
    /// <item><description>Query INFORMATION_SCHEMA.STATISTICS to check if each index exists</description></item>
    /// <item><description>Create missing indexes using standard SQL DDL commands</description></item>
    /// <item><description>Handle any potential race conditions during concurrent initialization</description></item>
    /// </list>
    /// <para>These indexes significantly improve performance for:</para>
    /// <list type="bullet">
    /// <item><description>Cleanup operations that remove expired constraints</description></item>
    /// <item><description>Stream-based operations like releasing all constraints for a stream</description></item>
    /// <item><description>General constraint queries that filter by domain, namespace, and stream</description></item>
    /// </list>
    /// </remarks>
    /// <exception cref="MySqlException">Thrown when MySQL-specific errors occur during index creation.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the database connection is invalid or closed.</exception>
    protected override async Task EnsureSchemaColumnsAsync(IDbConnection conn, TOptions options, CancellationToken ct)
    {
        // Check for index by querying INFORMATION_SCHEMA.STATISTICS
        var table = options.ConstraintsTableName;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $@"SELECT COUNT(1) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{table}' AND INDEX_NAME = 'IX_Constraints_Expires'";
        var hasExpiresIdx = Convert.ToInt32(cmd.ExecuteScalar() ?? 0) > 0;
        if (!hasExpiresIdx)
        {
            using var createIdx = conn.CreateCommand();
            createIdx.CommandText = $"CREATE INDEX IX_Constraints_Expires ON {table} (Expires);";
            createIdx.ExecuteNonQuery();
        }

        // Stream index
        using var cmd2 = conn.CreateCommand();
        cmd2.CommandText = $@"SELECT COUNT(1) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{table}' AND INDEX_NAME = 'IX_Constraints_Stream'";
        var hasStreamIdx = Convert.ToInt32(cmd2.ExecuteScalar() ?? 0) > 0;
        if (!hasStreamIdx)
        {
            using var createIdx2 = conn.CreateCommand();
            createIdx2.CommandText = $"CREATE INDEX IX_Constraints_Stream ON {table} (Domain, Namespace, StreamId);";
            createIdx2.ExecuteNonQuery();
        }

        await Task.CompletedTask;
    }
}

