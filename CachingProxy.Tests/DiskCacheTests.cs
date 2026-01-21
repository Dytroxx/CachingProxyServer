namespace CachingProxy.Tests;

public class DiskCacheTests : IDisposable
{
    private readonly string _testCacheDir;
    private readonly DiskCache _cache;

    public DiskCacheTests()
    {
        _testCacheDir = Path.Combine(Path.GetTempPath(), $"cache-test-{Guid.NewGuid()}");
        _cache = new DiskCache(_testCacheDir);
    }

    [Fact]
    public async Task TryGetAsync_WhenEntryDoesNotExist_ReturnsNull()
    {
        // Arrange
        var cacheKey = "nonexistent-key";

        // Act
        var result = await _cache.TryGetAsync(cacheKey, ttl: null, CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task SetAsync_ThenGet_ReturnsStoredEntry()
    {
        // Arrange
        var cacheKey = "test-key";
        var entry = new CacheEntry(
            StatusCode: 200,
            Headers: new Dictionary<string, string[]> { ["Content-Type"] = ["application/json"] },
            ContentHeaders: new Dictionary<string, string[]>(),
            Body: "test body"u8.ToArray(),
            StoredAtUtc: DateTimeOffset.UtcNow
        );

        // Act
        await _cache.SetAsync(cacheKey, entry, CancellationToken.None);
        var result = await _cache.TryGetAsync(cacheKey, ttl: null, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.StatusCode.Should().Be(200);
        result.Headers.Should().ContainKey("Content-Type");
        result.Body.Should().Equal("test body"u8.ToArray());
    }

    [Fact]
    public async Task TryGetAsync_WhenEntryExpired_ReturnsNull()
    {
        // Arrange
        var cacheKey = "expired-key";
        var entry = new CacheEntry(
            StatusCode: 200,
            Headers: new Dictionary<string, string[]>(),
            ContentHeaders: new Dictionary<string, string[]>(),
            Body: Array.Empty<byte>(),
            StoredAtUtc: DateTimeOffset.UtcNow.AddHours(-2) // Stored 2 hours ago
        );
        await _cache.SetAsync(cacheKey, entry, CancellationToken.None);

        // Act - TTL of 1 hour, so entry is expired
        var result = await _cache.TryGetAsync(cacheKey, ttl: TimeSpan.FromHours(1), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task TryGetAsync_WhenEntryNotExpired_ReturnsEntry()
    {
        // Arrange
        var cacheKey = "valid-key";
        var entry = new CacheEntry(
            StatusCode: 200,
            Headers: new Dictionary<string, string[]>(),
            ContentHeaders: new Dictionary<string, string[]>(),
            Body: Array.Empty<byte>(),
            StoredAtUtc: DateTimeOffset.UtcNow.AddMinutes(-30) // Stored 30 minutes ago
        );
        await _cache.SetAsync(cacheKey, entry, CancellationToken.None);

        // Act - TTL of 1 hour, so entry is still valid
        var result = await _cache.TryGetAsync(cacheKey, ttl: TimeSpan.FromHours(1), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
    }

    [Fact]
    public void Clear_RemovesAllEntries()
    {
        // Arrange - Create some cache files
        File.WriteAllText(Path.Combine(_testCacheDir, "file1.json"), "{}");
        File.WriteAllText(Path.Combine(_testCacheDir, "file2.json"), "{}");

        // Act
        _cache.Clear();

        // Assert
        Directory.GetFiles(_testCacheDir).Should().BeEmpty();
    }

    [Fact]
    public void ComputeCacheKey_WithSameInputs_ReturnsSameKey()
    {
        // Arrange
        var method = "GET";
        var uri = new Uri("http://example.com/api/resource");
        var accept = "application/json";
        var auth = "Bearer token123";
        var cookie = "session=abc";

        // Act
        var key1 = DiskCache.ComputeCacheKey(method, uri, accept, auth, cookie);
        var key2 = DiskCache.ComputeCacheKey(method, uri, accept, auth, cookie);

        // Assert
        key1.Should().Be(key2);
    }

    [Fact]
    public void ComputeCacheKey_WithDifferentInputs_ReturnsDifferentKeys()
    {
        // Arrange
        var uri = new Uri("http://example.com/api/resource");

        // Act
        var key1 = DiskCache.ComputeCacheKey("GET", uri, "application/json", null, null);
        var key2 = DiskCache.ComputeCacheKey("POST", uri, "application/json", null, null);

        // Assert
        key1.Should().NotBe(key2);
    }

    [Fact]
    public void DefaultCacheDir_ReturnsValidPath()
    {
        // Act
        var path = DiskCache.DefaultCacheDir();

        // Assert
        path.Should().NotBeNullOrEmpty();
        path.Should().Contain("caching-proxy");
        path.Should().Contain("cache");
    }

    public void Dispose()
    {
        if (Directory.Exists(_testCacheDir))
            Directory.Delete(_testCacheDir, recursive: true);
    }
}
