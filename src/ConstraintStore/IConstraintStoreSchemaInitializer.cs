namespace ConstraintStore;

/// <summary>
/// Abstraction for provider-specific schema initialization.
/// Implementations must be safe to call multiple times.
/// </summary>
public interface IConstraintStoreSchemaInitializer
{
    Task EnsureSchemaCreatedAsync(CancellationToken ct = default);
}