using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CachingProxy.AppHost.Tests;

public class AppHostTests : IDisposable
{
    private readonly string _testCacheDir;

    public AppHostTests()
    {
        // Use unique cache directory per test run to ensure idempotency
        _testCacheDir = Path.Combine(Path.GetTempPath(), $"cache-apphost-test-{Guid.NewGuid()}");
        Directory.CreateDirectory(_testCacheDir);
        
        // Set environment variable for all tests in this class
        Environment.SetEnvironmentVariable("CACHE_DIR", _testCacheDir);
    }

    [Fact]
    public async Task AppHost_StartsSuccessfully()
    {
        // Arrange
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.CachingProxy_AppHost>();
        appHost.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options =>
        {
            options.ShutdownTimeout = TimeSpan.FromSeconds(5);
        });
        
        // Act
        await using var app = await appHost.BuildAsync();
        await app.StartAsync();

        // Assert
        app.Should().NotBeNull();
    }

    [Fact]
    public async Task CachingProxy_ForwardsRequest_ReturnsOriginResponse()
    {
        // Arrange
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.CachingProxy_AppHost>();
        appHost.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options =>
        {
            options.ShutdownTimeout = TimeSpan.FromSeconds(5);
        });
        
        await using var app = await appHost.BuildAsync();
        await app.StartAsync();

        var httpClient = app.CreateHttpClient("caching-proxy", "proxy");

        // Act - Request forwarded to dummyjson.com/health
        var response = await httpClient.GetAsync("/health");

        // Assert - Should forward to origin and return its response
        response.Should().BeSuccessful();
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("status"); // dummyjson.com returns JSON with "status" field
    }

    [Fact]
    public async Task CachingProxy_CachesGetRequest_ReturnsXCacheHeader()
    {
        // Arrange
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.CachingProxy_AppHost>();
        appHost.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options =>
        {
            options.ShutdownTimeout = TimeSpan.FromSeconds(5);
        });
        
        await using var app = await appHost.BuildAsync();
        await app.StartAsync();

        var httpClient = app.CreateHttpClient("caching-proxy", "proxy");

        // Use a unique path per test run to ensure idempotency
        var testPath = $"/products/{DateTime.UtcNow.Ticks}";

        // Act - Make two requests to the same resource
        var response1 = await httpClient.GetAsync(testPath);
        var xCache1 = response1.Headers.TryGetValues("X-Cache", out var values1) ? values1.FirstOrDefault() : null;

        var response2 = await httpClient.GetAsync(testPath);
        var xCache2 = response2.Headers.TryGetValues("X-Cache", out var values2) ? values2.FirstOrDefault() : null;

        // Assert - Verify cache behavior (idempotent with unique path)
        response1.StatusCode.Should().Be(response2.StatusCode);
        
        // First request to a unique path should be MISS
        xCache1.Should().Be("MISS", "first request to unique path should always be a cache miss");
        xCache2.Should().Be("HIT", "second request should always be served from cache");
    }

    public void Dispose()
    {
        // Clean up environment variable
        Environment.SetEnvironmentVariable("CACHE_DIR", null);
        
        // Clean up test cache directory
        if (Directory.Exists(_testCacheDir))
        {
            try
            {
                Directory.Delete(_testCacheDir, recursive: true);
            }
            catch
            {
                // Best effort cleanup - ignore failures
            }
        }
    }
}
