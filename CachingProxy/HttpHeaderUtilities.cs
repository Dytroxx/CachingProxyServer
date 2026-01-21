namespace CachingProxy;

using System.Net.Http.Headers;

/// <summary>
/// Utilities for filtering and copying HTTP headers in proxy scenarios.
/// </summary>
internal static class HttpHeaderUtilities
{
    /// <summary>
    /// Hop-by-hop headers that must not be forwarded or cached.
    /// See RFC 2616 Section 13.5.1 and RFC 7230 Section 6.1.
    /// </summary>
    private static readonly HashSet<string> HopByHopHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection",
        "Keep-Alive",
        "Proxy-Authenticate",
        "Proxy-Authorization",
        "TE",
        "Trailers",
        "Transfer-Encoding",
        "Upgrade"
    };

    /// <summary>
    /// Determines if a header is a hop-by-hop header that should be stripped.
    /// </summary>
    public static bool IsHopByHop(string headerName) =>
        HopByHopHeaders.Contains(headerName);

    /// <summary>
    /// Determines if a header should be forwarded (not hop-by-hop and not Host).
    /// </summary>
    public static bool ShouldForward(string headerName) =>
        !IsHopByHop(headerName) &&
        !string.Equals(headerName, "Host", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Copies headers from HttpHeaders to the response, stripping hop-by-hop headers.
    /// </summary>
    public static void CopyToResponse(HttpContext context, HttpHeaders headers)
    {
        foreach (var (key, values) in headers)
        {
            if (IsHopByHop(key)) continue;
            context.Response.Headers[key] = values.ToArray();
        }
    }

    /// <summary>
    /// Copies headers from a dictionary to the response, stripping hop-by-hop headers.
    /// </summary>
    public static void CopyToResponse(HttpContext context, IReadOnlyDictionary<string, string[]> headers)
    {
        foreach (var (key, values) in headers)
        {
            if (IsHopByHop(key)) continue;
            context.Response.Headers[key] = values;
        }
    }

    /// <summary>
    /// Copies request headers to the outgoing HttpRequestMessage, excluding hop-by-hop and Host headers.
    /// Uses TryAddWithoutValidation to preserve original header values.
    /// </summary>
    public static void CopyRequestHeaders(HttpRequest source, HttpRequestMessage destination)
    {
        foreach (var header in source.Headers)
        {
            if (!ShouldForward(header.Key)) continue;

            // Try to add to request headers first; if that fails, add to content headers
            if (!destination.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
            {
                destination.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }
        }
    }

    /// <summary>
    /// Converts HttpHeaders to a dictionary, excluding hop-by-hop headers.
    /// </summary>
    public static Dictionary<string, string[]> ToDictionary(HttpHeaders headers)
    {
        var dict = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, values) in headers)
        {
            if (IsHopByHop(key)) continue;
            dict[key] = values.ToArray();
        }
        return dict;
    }
}
