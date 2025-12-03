﻿using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.Sqlite;

public class SqliteSchemaInitializer<TOptions> : BaseSchemaInitializer<TOptions> where TOptions : IConstraintStoreOptions
{
    public SqliteSchemaInitializer(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
    }
    protected override string GenerateCreateTablesSql()
    {
        var tableName = Options.ConstraintsTableName;
        // Schema aligned with SqliteConstraintStore usage:
        // Columns: Domain, Namespace, StreamId, KeyName, KeyValue, Expires, CreatedUtc
        // Composite primary key prevents duplicate reservations for the same key.
        return $@"
CREATE TABLE IF NOT EXISTS {tableName} (
    Domain TEXT NOT NULL,
    Namespace TEXT NOT NULL,
    StreamId TEXT NOT NULL,
    KeyName TEXT NOT NULL,
    KeyValue TEXT NOT NULL,
    Expires TEXT NOT NULL,
    CreatedUtc TEXT NOT NULL,
    PRIMARY KEY (Domain, Namespace, StreamId, KeyName, KeyValue)
);

-- Index to speed up cleanup of expired rows
CREATE INDEX IF NOT EXISTS IX_{tableName}_Expires ON {tableName} (Expires);

-- Index to speed up deletes/queries by stream
CREATE INDEX IF NOT EXISTS IX_{tableName}_Stream ON {tableName} (Domain, Namespace, StreamId);
";
    }
}
