namespace CachingProxy;

/// <summary>
/// HTTP proxy server that forwards requests to an origin and caches GET/HEAD responses.
/// </summary>
internal static class ProxyServer
{
    /// <summary>
    /// Runs the proxy server with the specified options.
    /// </summary>
    public static async Task RunAsync(string[] args, ProxyOptions options, CancellationToken ct)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Aspire defaults (telemetry/health/service discovery)
        builder.AddServiceDefaults();

        // Only configure explicit port if not running under Aspire (which sets ASPNETCORE_URLS)
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
        {
            builder.WebHost.ConfigureKestrel(k => k.ListenAnyIP(options.Port));
        }

        builder.Services.AddHttpClient("origin", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(100);
        });

        var app = builder.Build();
        app.MapDefaultEndpoints();

        var cache = new DiskCache(options.CacheDir);

        app.Run(async context =>
        {
            await HandleRequestAsync(context, options, cache);
        });

        await app.RunAsync(ct);
    }

    private static async Task HandleRequestAsync(HttpContext context, ProxyOptions options, DiskCache cache)
    {
        var method = context.Request.Method;
        var forwardUri = BuildForwardUri(options.Origin, context.Request);
        var isCacheableMethod = IsCacheableMethod(method);

        // Extract headers that affect cache key
        var accept = context.Request.Headers.Accept.ToString();
        var authorization = context.Request.Headers.Authorization.ToString();
        var cookie = context.Request.Headers.Cookie.ToString();
        var cacheKey = DiskCache.ComputeCacheKey(method, forwardUri, accept, authorization, cookie);

        // Try cache first for cacheable methods
        if (isCacheableMethod)
        {
            var cached = await cache.TryGetAsync(cacheKey, options.Ttl, context.RequestAborted);
            if (cached is not null)
            {
                await WriteCachedResponseAsync(context, cached);
                return;
            }
        }

        // Forward request to origin
        var response = await ForwardRequestAsync(context, forwardUri);

        // Write response to client
        await WriteOriginResponseAsync(context, response);

        // Cache successful responses for cacheable methods
        if (isCacheableMethod)
        {
            var entry = CreateCacheEntry(response);
            await cache.SetAsync(cacheKey, entry, context.RequestAborted);
        }
    }

    private static Uri BuildForwardUri(Uri origin, HttpRequest request) =>
        new(origin, request.Path + request.QueryString);

    private static bool IsCacheableMethod(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method);

    private static async Task<ForwardedResponse> ForwardRequestAsync(HttpContext context, Uri forwardUri)
    {
        var clientFactory = context.RequestServices.GetRequiredService<IHttpClientFactory>();
        var client = clientFactory.CreateClient("origin");

        using var request = CreateOutgoingRequest(context, forwardUri);
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            context.RequestAborted);

        var bodyBytes = await response.Content.ReadAsByteArrayAsync(context.RequestAborted);

        return new ForwardedResponse(
            (int)response.StatusCode,
            HttpHeaderUtilities.ToDictionary(response.Headers),
            HttpHeaderUtilities.ToDictionary(response.Content.Headers),
            bodyBytes);
    }

    private static HttpRequestMessage CreateOutgoingRequest(HttpContext context, Uri forwardUri)
    {
        var method = context.Request.Method;
        var request = new HttpRequestMessage(new HttpMethod(method), forwardUri);

        // Copy headers first (before setting content)
        foreach (var header in context.Request.Headers)
        {
            if (!HttpHeaderUtilities.ShouldForward(header.Key)) continue;

            if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
            {
                // Header belongs to content - will be added after content is set
            }
        }

        // Set body content for non-GET/HEAD/DELETE methods with content
        if (context.Request.ContentLength is > 0 &&
            !HttpMethods.IsGet(method) &&
            !HttpMethods.IsHead(method) &&
            !HttpMethods.IsDelete(method))
        {
            request.Content = new StreamContent(context.Request.Body);

            // Copy content headers
            foreach (var header in context.Request.Headers)
            {
                if (!HttpHeaderUtilities.ShouldForward(header.Key)) continue;
                request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }
        }

        return request;
    }

    private static async Task WriteCachedResponseAsync(HttpContext context, CacheEntry cached)
    {
        context.Response.StatusCode = cached.StatusCode;
        HttpHeaderUtilities.CopyToResponse(context, cached.Headers);
        HttpHeaderUtilities.CopyToResponse(context, cached.ContentHeaders);
        context.Response.Headers["X-Cache"] = "HIT";
        await context.Response.Body.WriteAsync(cached.Body, context.RequestAborted);
    }

    private static async Task WriteOriginResponseAsync(HttpContext context, ForwardedResponse response)
    {
        context.Response.StatusCode = response.StatusCode;
        HttpHeaderUtilities.CopyToResponse(context, response.Headers);
        HttpHeaderUtilities.CopyToResponse(context, response.ContentHeaders);
        context.Response.Headers["X-Cache"] = "MISS";
        await context.Response.Body.WriteAsync(response.Body, context.RequestAborted);
    }

    private static CacheEntry CreateCacheEntry(ForwardedResponse response) =>
        new(
            StatusCode: response.StatusCode,
            Headers: response.Headers,
            ContentHeaders: response.ContentHeaders,
            Body: response.Body,
            StoredAtUtc: DateTimeOffset.UtcNow);

    /// <summary>
    /// Represents a response received from the origin server.
    /// </summary>
    private sealed record ForwardedResponse(
        int StatusCode,
        Dictionary<string, string[]> Headers,
        Dictionary<string, string[]> ContentHeaders,
        byte[] Body);
}