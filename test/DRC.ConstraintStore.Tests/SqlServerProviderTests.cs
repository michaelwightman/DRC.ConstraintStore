using Xunit;
using DRC.ConstraintStore.SqlServer;
using ConstraintStore;

namespace DRC.ConstraintStore.Tests;

public class SqlServerProviderTests : IDisposable
{
    private readonly TestOptions _options;
    
    public SqlServerProviderTests()
    {
        // Using a test database name that can be easily identified and cleaned up
        _options = new TestOptions
        {
            ConnectionString = "Server=localhost;Database=TestConstraintsSqlServer;Integrated Security=true;TrustServerCertificate=true;",
            StoreName = "TestStore",
        };
    }

    [Fact]
    public void SqlServerConnectionFactory_CanBeConstructed()
    {
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        Assert.NotNull(factory);
    }

    [Fact]
    public void SqlServerConstraintStore_CanBeConstructed()
    {
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        Assert.NotNull(store);
    }

    [Fact(Skip = "Requires SQL Server")]
    public void SqlServerConnectionFactory_CreatesConnection()
    {
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var connection = factory.CreateConnection();
        Assert.NotNull(connection);
        if (connection.State != System.Data.ConnectionState.Open)
        {
            connection.Open();
        }
        Assert.True(connection.State == System.Data.ConnectionState.Open);
        connection.Dispose();
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CanReserveKey()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        var result = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        
        // Assert
        Assert.True(result);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CannotReserveSameKeyTwice()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        var firstReservation = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromHours(1));
        
        // Small delay to ensure different timestamps
        await Task.Delay(10);
        
        var secondReservation = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromHours(1));
        
        // Assert
        Assert.True(firstReservation);
        Assert.False(secondReservation);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CanConfirmReservation()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        await store.Confirm("TestDomain", "TestNamespace", "Stream1", "KeyType1");
        
        // Assert - Should not throw any exception
        Assert.True(true);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CanReleaseSpecificKeyType()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        await store.Release("TestDomain", "TestNamespace", "Stream1", "KeyType1");
        
        // Verify key can be reserved again after release
        var canReserveAgain = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        
        // Assert
        Assert.True(canReserveAgain);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CanReleaseAllKeysForStream()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act - Reserve multiple keys for the same stream
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType2", "Key2", TimeSpan.FromMinutes(5));
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType3", "Key3", TimeSpan.FromMinutes(5));
        
        // Release all constraints for the stream
        await store.ReleaseAllForStream("TestDomain", "TestNamespace", "Stream1");
        
        // Verify all keys can be reserved again
        var canReserveKey1 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        var canReserveKey2 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType2", "Key2", TimeSpan.FromMinutes(5));
        var canReserveKey3 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType3", "Key3", TimeSpan.FromMinutes(5));
        
        // Assert
        Assert.True(canReserveKey1);
        Assert.True(canReserveKey2);
        Assert.True(canReserveKey3);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CanReserveMultipleKeysForSameStream()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        var result1 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        var result2 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType2", "Key2", TimeSpan.FromMinutes(5));
        var result3 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key3", TimeSpan.FromMinutes(5));
        
        // Assert
        Assert.True(result1);
        Assert.True(result2);
        Assert.True(result3);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CleanUpExpiredConstraints()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        // Reserve a key with very short TTL
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMilliseconds(1));
        
        // Wait for expiration
        await Task.Delay(TimeSpan.FromMilliseconds(10));
        
        // Clean up expired constraints
        await store.CleanUp();
        
        // Try to reserve the same key again - should succeed since the expired one was cleaned up
        var canReserveAfterCleanup = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        
        // Assert
        Assert.True(canReserveAfterCleanup);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_CanReserveKeysAcrossMultipleStreams()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        var stream1Result = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        var stream2Result = await store.TryReserve("TestDomain", "TestNamespace", "Stream2", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        var stream3Result = await store.TryReserve("TestDomain", "TestNamespace", "Stream3", "KeyType1", "Key1", TimeSpan.FromMinutes(5));
        
        // Assert - Same key can be reserved for different streams
        Assert.True(stream1Result);
        Assert.True(stream2Result);
        Assert.True(stream3Result);
    }

    [Fact(Skip = "Requires SQL Server")]
    public async Task SqlServerConstraintStore_StreamIsolation_ReleasingOneStreamDoesNotAffectOthers()
    {
        // Arrange
        var factory = new SqlServerConnectionFactory<TestOptions>(_options);
        var schemaInitializer = new SqlServerSchemaInitializer<TestOptions>(factory, _options);
        await schemaInitializer.EnsureSchemaCreatedAsync();
        
        var store = new SqlServerConstraintStore<TestOptions>(factory, _options);
        
        // Act
        // Reserve keys for multiple streams - same key name but different streams
        await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "SharedKey", TimeSpan.FromMinutes(5));
        await store.TryReserve("TestDomain", "TestNamespace", "Stream2", "KeyType1", "SharedKey", TimeSpan.FromMinutes(5));
        
        // Release constraints for Stream1 only
        await store.ReleaseAllForStream("TestDomain", "TestNamespace", "Stream1");
        
        // Try to reserve the key again for each stream
        var canReserveStream1 = await store.TryReserve("TestDomain", "TestNamespace", "Stream1", "KeyType1", "SharedKey", TimeSpan.FromMinutes(5));
        var canReserveStream2 = await store.TryReserve("TestDomain", "TestNamespace", "Stream2", "KeyType1", "SharedKey", TimeSpan.FromMinutes(5));
        
        // Assert
        Assert.True(canReserveStream1); // Stream1 was released, so should be available
        Assert.False(canReserveStream2); // Stream2 still has the key reserved, so can't reserve it again
    }

    public void Dispose()
    {
        // Note: For SQL Server integration tests, you would typically clean up the test database
        // This is left as a placeholder since it requires an actual SQL Server instance
    }
}
