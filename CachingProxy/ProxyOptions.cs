namespace CachingProxy;

/// <summary>
/// Immutable configuration options for the caching proxy server.
/// </summary>
internal sealed record ProxyOptions(
    int Port,
    Uri Origin,
    string CacheDir,
    TimeSpan? Ttl
);
