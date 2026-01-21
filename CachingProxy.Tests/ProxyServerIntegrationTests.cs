using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;

namespace CachingProxy.Tests;

/// <summary>
/// Integration tests for DiskCache and HttpHeaderUtilities working together.
/// Note: ProxyServer integration tests are in CachingProxy.AppHost.Tests using Aspire testing.
/// </summary>
public class ComponentIntegrationTests : IDisposable
{
    private readonly DiskCache _cache;
    private readonly string _testCacheDir;

    public ComponentIntegrationTests()
    {
        _testCacheDir = Path.Combine(Path.GetTempPath(), $"cache-test-integration-{Guid.NewGuid()}");
        _cache = new DiskCache(_testCacheDir);
    }

    [Fact]
    public async Task DiskCache_WithHttpHeaders_RoundTrip()
    {
        // Arrange
        var cacheKey = "test-key";
        var entry = new CacheEntry(
            StatusCode: 200,
            Headers: new Dictionary<string, string[]>
            {
                ["Cache-Control"] = ["public, max-age=3600"],
                ["X-Custom-Header"] = ["test-value"]
            },
            ContentHeaders: new Dictionary<string, string[]>
            {
                ["Content-Type"] = ["application/json"]
            },
            Body: "test body"u8.ToArray(),
            StoredAtUtc: DateTimeOffset.UtcNow
        );

        // Act - Write
        await _cache.SetAsync(cacheKey, entry, CancellationToken.None);

        // Assert - Read
        var result = await _cache.TryGetAsync(cacheKey, TimeSpan.FromHours(1), CancellationToken.None);
        result.Should().NotBeNull();
        result!.StatusCode.Should().Be(200);
        result.Headers.Should().ContainKey("Cache-Control");
        result.ContentHeaders.Should().ContainKey("Content-Type");
        result.ContentHeaders["Content-Type"].Should().ContainSingle("application/json");
        result.Body.Should().Equal(entry.Body);
    }

    [Fact]
    public async Task HttpHeaderUtilities_FilteredHeaders_CacheableWithDiskCache()
    {
        // Arrange
        var response = new HttpResponseMessage();
        response.Headers.Add("Connection", "keep-alive");
        response.Headers.Add("X-Custom-Header", "value");
        response.Content = new StringContent("test");

        // Act - Filter headers
        var filteredHeaders = HttpHeaderUtilities.ToDictionary(response.Headers);
        var contentHeaders = HttpHeaderUtilities.ToDictionary(response.Content.Headers);

        // Save to cache
        var entry = new CacheEntry(
            StatusCode: 200,
            Headers: filteredHeaders,
            ContentHeaders: contentHeaders,
            Body: "test"u8.ToArray(),
            StoredAtUtc: DateTimeOffset.UtcNow
        );
        await _cache.SetAsync("filter-test", entry, CancellationToken.None);

        // Retrieve from cache
        var cached = await _cache.TryGetAsync("filter-test", TimeSpan.FromHours(1), CancellationToken.None);

        // Assert
        cached.Should().NotBeNull();
        cached!.Headers.Should().ContainKey("X-Custom-Header");
        cached.Headers.Should().NotContainKey("Connection");
    }

    public void Dispose()
    {
        _cache.Clear();
        if (Directory.Exists(_testCacheDir))
        {
            Directory.Delete(_testCacheDir, true);
        }
    }
}
