using System.CommandLine;
using CachingProxy;

var portOpt = new Option<int?>("--port") { Description = "Port for the proxy server" };
var originOpt = new Option<string?>("--origin") { Description = "Origin server base URL" };
var clearOpt = new Option<bool>("--clear-cache") { Description = "Clear cache and exit" };
var cacheDirOpt = new Option<string?>("--cache-dir") { Description = "Cache directory (optional)" };
var ttlOpt = new Option<int?>("--ttl-seconds") { Description = "Cache TTL in seconds (optional)" };

var root = new RootCommand("Caching proxy server - forwards HTTP requests to an origin and caches GET/HEAD responses")
{
    portOpt, originOpt, clearOpt, cacheDirOpt, ttlOpt
};

root.SetAction(async (parseResult, ct) =>
{
    var port = parseResult.GetValue(portOpt);
    var origin = parseResult.GetValue(originOpt);
    var clear = parseResult.GetValue(clearOpt);
    var cacheDir = parseResult.GetValue(cacheDirOpt);
    var ttlSeconds = parseResult.GetValue(ttlOpt);
    
    // Support environment variables as fallback (for Aspire integration and testing)
    var cachePath = cacheDir ?? Environment.GetEnvironmentVariable("CACHE_DIR") ?? DiskCache.DefaultCacheDir();
    var disk = new DiskCache(cachePath);

    if (clear)
    {
        Console.WriteLine($"Clearing cache at: {cachePath}");
        disk.Clear();
        Console.WriteLine("Cache cleared successfully.");
        return;
    }

    var effectivePort = port ?? GetEnvInt("PROXY_PORT");
    var effectiveOrigin = origin ?? Environment.GetEnvironmentVariable("PROXY_ORIGIN");

    if (effectivePort is null or <= 0)
    {
        Console.Error.WriteLine("Error: --port is required and must be > 0 (or set PROXY_PORT environment variable)");
        Environment.ExitCode = 1;
        return;
    }

    if (string.IsNullOrWhiteSpace(effectiveOrigin))
    {
        Console.Error.WriteLine("Error: --origin is required (or set PROXY_ORIGIN environment variable)");
        Environment.ExitCode = 1;
        return;
    }

    Uri originUri;
    try
    {
        originUri = new Uri(effectiveOrigin, UriKind.Absolute);
        if (originUri.Scheme != "http" && originUri.Scheme != "https")
        {
            throw new UriFormatException("Origin must use http or https scheme");
        }
    }
    catch (UriFormatException ex)
    {
        Console.Error.WriteLine($"Error: Invalid origin URL '{effectiveOrigin}': {ex.Message}");
        Environment.ExitCode = 1;
        return;
    }

    var options = new ProxyOptions(
        Port: effectivePort.Value,
        Origin: originUri,
        CacheDir: cachePath,
        Ttl: ttlSeconds is null ? null : TimeSpan.FromSeconds(ttlSeconds.Value)
    );

    Console.WriteLine($"Starting caching proxy on port {options.Port}");
    Console.WriteLine($"Forwarding to origin: {options.Origin}");
    Console.WriteLine($"Cache directory: {options.CacheDir}");
    if (options.Ttl.HasValue)
        Console.WriteLine($"Cache TTL: {options.Ttl.Value.TotalSeconds} seconds");

    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

    await ProxyServer.RunAsync(args, options, cts.Token);
});

return await root.Parse(args).InvokeAsync();

static int? GetEnvInt(string name)
{
    var value = Environment.GetEnvironmentVariable(name);
    return int.TryParse(value, out var result) ? result : null;
}

// Make Program accessible for integration tests
public partial class Program { }