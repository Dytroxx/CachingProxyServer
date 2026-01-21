namespace CachingProxy;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

/// <summary>
/// Disk-based cache for HTTP responses with optional TTL expiry.
/// </summary>
internal sealed class DiskCache
{
    private readonly string _root;

    public DiskCache(string root)
    {
        _root = root;
        Directory.CreateDirectory(_root);
    }

    /// <summary>
    /// Returns the default cache directory under user's local app data.
    /// </summary>
    public static string DefaultCacheDir()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(baseDir, "caching-proxy", "cache");
    }

    /// <summary>
    /// Clears all cached entries.
    /// </summary>
    public void Clear()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        Directory.CreateDirectory(_root);
    }

    /// <summary>
    /// Attempts to retrieve a cached entry. Returns null if not found or expired.
    /// </summary>
    public async Task<CacheEntry?> TryGetAsync(string cacheKey, TimeSpan? ttl, CancellationToken ct)
    {
        var path = GetPathForKey(cacheKey);
        if (!File.Exists(path))
            return null;

        try
        {
            await using var stream = File.OpenRead(path);
            var entry = await JsonSerializer.DeserializeAsync<CacheEntry>(stream, cancellationToken: ct);
            if (entry is null)
                return null;

            // No TTL means never expires
            if (ttl is null)
                return entry;

            // Check if entry has expired
            var age = DateTimeOffset.UtcNow - entry.StoredAtUtc;
            if (age > ttl.Value)
            {
                TryDeleteFile(path);
                return null;
            }

            return entry;
        }
        catch (JsonException)
        {
            // Corrupted cache file - delete and treat as miss
            TryDeleteFile(path);
            return null;
        }
    }

    /// <summary>
    /// Stores an entry in the cache.
    /// </summary>
    public async Task SetAsync(string cacheKey, CacheEntry entry, CancellationToken ct)
    {
        var path = GetPathForKey(cacheKey);
        var tempPath = path + ".tmp";

        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, entry, cancellationToken: ct);
        }

        File.Move(tempPath, path, overwrite: true);
    }

    /// <summary>
    /// Computes a cache key from method, URL, and vary headers.
    /// </summary>
    public static string ComputeCacheKey(string method, Uri forwardUri, string? accept, string? authorization, string? cookie)
    {
        var raw = $"{method}\n{forwardUri}\naccept:{accept}\nauthorization:{authorization}\ncookie:{cookie}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash);
    }

    private string GetPathForKey(string cacheKey) =>
        Path.Combine(_root, cacheKey + ".json");

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // Best-effort cleanup - ignore failures
        }
    }
}

/// <summary>
/// Represents a cached HTTP response.
/// </summary>
internal sealed record CacheEntry(
    int StatusCode,
    Dictionary<string, string[]> Headers,
    Dictionary<string, string[]> ContentHeaders,
    byte[] Body,
    DateTimeOffset StoredAtUtc
);
