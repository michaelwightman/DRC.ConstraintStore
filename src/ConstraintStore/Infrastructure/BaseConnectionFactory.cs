using System.Data;

namespace ConstraintStore.Infrastructure;

public abstract class BaseConnectionFactory<TOptions>where TOptions : IConstraintStoreOptions
{
    protected readonly TOptions Options;

    protected BaseConnectionFactory(TOptions options)
    {
        Options = options;
        InitializeProviderBatteries();
    }

    // Providers implement creating a concrete IDbConnection
    protected abstract IDbConnection CreateConnectionCore();

    // Public factory method
    public virtual IDbConnection CreateConnection()
    {
        return CreateConnectionCore();
    }

    // Providers can override when special runtime initialization is required (e.g. SQLite)
    protected virtual void InitializeProviderBatteries() { }
}