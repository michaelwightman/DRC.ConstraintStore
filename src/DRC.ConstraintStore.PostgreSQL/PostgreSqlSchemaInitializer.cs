using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.PostgreSQL;

public class PostgreSqlSchemaInitializer<TOptions> : BaseSchemaInitializer<TOptions> where TOptions : IConstraintStoreOptions
{
    public PostgreSqlSchemaInitializer(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
    }

    protected override string GenerateCreateTablesSql()
    {
        var table = Options.ConstraintsTableName;
        // Use TIMESTAMPTZ to store UTC timestamps with timezone awareness
        return $@"
CREATE TABLE IF NOT EXISTS {table} (
    Domain TEXT NOT NULL,
    Namespace TEXT NOT NULL,
    StreamId TEXT NOT NULL,
    KeyName TEXT NOT NULL,
    KeyValue TEXT NOT NULL,
    Expires TIMESTAMPTZ NOT NULL,
    CreatedUtc TIMESTAMPTZ NOT NULL,
    PRIMARY KeyValue (Domain, Namespace, StreamId, KeyName, KeyValue)
);

CREATE INDEX IF NOT EXISTS IX_Constraints_Expires ON {table} (Expires);
CREATE INDEX IF NOT EXISTS IX_Constraints_Stream ON {table} (Domain, Namespace, StreamId);
";
    }
}

