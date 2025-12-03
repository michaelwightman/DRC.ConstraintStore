namespace ConstraintStore.Infrastructure;

public abstract class BaseConstraintStore<TOptions> : IConstraintStore where TOptions : IConstraintStoreOptions
{
    protected readonly BaseConnectionFactory<TOptions> ConnectionFactory;
    protected readonly TOptions Options;

    protected BaseConstraintStore(BaseConnectionFactory<TOptions> connectionFactory, TOptions options)
    {
        ConnectionFactory = connectionFactory;
        Options = options;
    }

    // IConstraintStore implementation delegates to provider-specific core methods.
    public Task<bool> TryReserve(string domain, string ns, string streamId, string keyName, string keyValue, TimeSpan ttl)
        => TryReserveCore(domain, ns, streamId, keyName, keyValue, ttl);

    public Task Confirm(string domain, string ns, string streamId, string keyName)
        => ConfirmCore(domain, ns, streamId, keyName);

    public Task Release(string domain, string ns, string streamId, string keyName)
        => ReleaseCore(domain, ns, streamId, keyName);

    public Task ReleaseAllForStream(string domain, string ns, string streamId)
        => ReleaseAllForStreamCore(domain, ns, streamId);

    public Task CleanUp()
        => CleanUpCore();

    // Provider implementations must implement these core methods.
    protected abstract Task<bool> TryReserveCore(string domain, string ns, string streamId, string keyName, string keyValue, TimeSpan ttl);
    protected abstract Task ConfirmCore(string domain, string ns, string streamId, string keyName);
    protected abstract Task ReleaseCore(string domain, string ns, string streamId, string keyName);
    protected abstract Task ReleaseAllForStreamCore(string domain, string ns, string streamId);
    protected abstract Task CleanUpCore();
}