using System.Data;
using MySqlConnector;
using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.MySql;

/// <summary>
/// Factory class for creating MySQL database connections for constraint store operations.
/// Provides MySQL-specific connection management and initialization logic.
/// </summary>
/// <typeparam name="TOptions">The type of options that implements IConstraintStoreOptions, containing MySQL connection configuration.</typeparam>
/// <remarks>
/// <para>This factory encapsulates the creation and configuration of MySQL database connections
/// using the MySqlConnector library. It handles connection string validation and provides
/// basic connectivity verification during initialization.</para>
/// <para>The factory follows the provider pattern established by the constraint store framework,
/// allowing for database-specific connection logic while maintaining a consistent interface.</para>
/// <para>Key features:</para>
/// <list type="bullet">
/// <item><description>Automatic connection string validation</description></item>
/// <item><description>MySQL-specific connection configuration</description></item>
/// <item><description>Connection health verification during initialization</description></item>
/// <item><description>Integration with the constraint store dependency injection system</description></item>
/// </list>
/// </remarks>
public class MySqlConnectionFactory<TOptions> : BaseConnectionFactory<TOptions> where TOptions : IConstraintStoreOptions
{
    /// <summary>
    /// Initializes a new instance of the MySqlConnectionFactory with the specified options.
    /// </summary>
    /// <param name="options">The configuration options containing MySQL connection string and other settings. Must not be null.</param>
    /// <exception cref="ArgumentNullException">Thrown when options is null.</exception>
    /// <remarks>
    /// The constructor validates the provided options and prepares the factory for connection creation.
    /// The actual connection validation occurs during the initialization phase.
    /// </remarks>
    public MySqlConnectionFactory(TOptions options) : base(options)
    {
    }

    /// <summary>
    /// Creates a new MySQL database connection using the configured connection string.
    /// This method implements the core connection creation logic specific to MySQL.
    /// </summary>
    /// <returns>A new IDbConnection instance configured for MySQL database access.</returns>
    /// <exception cref="ArgumentException">Thrown when the connection string is null, empty, or whitespace.</exception>
    /// <exception cref="MySqlException">Thrown when MySQL-specific connection errors occur.</exception>
    /// <remarks>
    /// <para>This method creates a new MySqlConnection instance using the connection string
    /// from the configured options. The connection is returned in a closed state and must
    /// be opened by the caller.</para>
    /// <para>The connection string should include all necessary MySQL connection parameters
    /// such as server, database, username, password, and any other MySQL-specific settings.</para>
    /// <para>Example connection string format:</para>
    /// <code>Server=localhost;Database=mydb;Uid=myuser;Pwd=mypassword;</code>
    /// </remarks>
    protected override IDbConnection CreateConnectionCore()
    {
        if (string.IsNullOrWhiteSpace(Options.ConnectionString))
            throw new ArgumentException("ConnectionString must be provided in options.", nameof(Options));

        return new MySqlConnection(Options.ConnectionString);
    }

    /// <summary>
    /// Performs MySQL-specific initialization and connectivity verification.
    /// This method attempts to establish a connection to validate the configuration.
    /// </summary>
    /// <remarks>
    /// <para>This method provides early detection of connectivity issues by attempting
    /// to open a test connection to the MySQL server. It helps identify configuration
    /// problems during application startup rather than during first use.</para>
    /// <para>The initialization process:</para>
    /// <list type="number">
    /// <item><description>Creates a test connection using the configured connection string</description></item>
    /// <item><description>Attempts to open the connection to verify server accessibility</description></item>
    /// <item><description>Closes the connection immediately after verification</description></item>
    /// <item><description>Silently handles any errors to prevent application startup failures</description></item>
    /// </list>
    /// <para>Any errors encountered during initialization are intentionally suppressed
    /// to match the behavior of other database providers. Real connectivity issues
    /// will be surfaced during actual constraint store operations.</para>
    /// <para>No server-side setup or configuration is performed by default. The MySQL
    /// database and tables should be properly configured before using the constraint store.</para>
    /// </remarks>
    protected override void InitializeProviderBatteries()
    {
        try
        {
            using var conn = CreateConnectionCore();
            conn.Open();
            // no additional server-side setup required by default
        }
        catch
        {
            // Swallow initialization errors to match other providers' behaviour;
            // real operations will surface any connection problems.
        }
    }
}

