// filepath: c:\Users\wight\RiderProjects\DRC.ConstraintStore\DRC.ConstraintStore.SqlServer\SqlServerSchemaInitializer.cs
using System.Data;
using ConstraintStore;
using ConstraintStore.Infrastructure;

namespace DRC.ConstraintStore.SqlServer;

public class SqlServerSchemaInitializer<TOptions> : BaseSchemaInitializer<TOptions> where TOptions : IConstraintStoreOptions
{
    public SqlServerSchemaInitializer(BaseConnectionFactory<TOptions> connectionFactory, TOptions options) : base(connectionFactory, options)
    {
    }

    protected override string GenerateCreateTablesSql()
    {
        // Note: NVARCHAR(200) chosen to avoid SQL Server index key size limits in composite PK.
        return @"
IF OBJECT_ID(N'dbo.Constraints', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Constraints (
        Domain NVARCHAR(200) NOT NULL,
        Namespace NVARCHAR(200) NOT NULL,
        StreamId NVARCHAR(200) NOT NULL,
        KeyType NVARCHAR(200) NOT NULL,
        Key NVARCHAR(200) NOT NULL,
        Expires DATETIME2(7) NOT NULL,
        CreatedUtc DATETIME2(7) NOT NULL,
        CONSTRAINT PK_Constraints PRIMARY KEY (Domain, Namespace, StreamId, KeyType, Key)
    );
END

-- Create index to speed up cleanup of expired rows if it doesn't exist
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Constraints_Expires' AND object_id = OBJECT_ID(N'dbo.Constraints'))
BEGIN
    CREATE INDEX IX_Constraints_Expires ON dbo.Constraints (Expires);
END

-- Create index to speed up queries by stream
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Constraints_Stream' AND object_id = OBJECT_ID(N'dbo.Constraints'))
BEGIN
    CREATE INDEX IX_Constraints_Stream ON dbo.Constraints (Domain, Namespace, StreamId);
END
";
    }
}

