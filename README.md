# Caching Proxy

A .NET 10 + .NET Aspire caching HTTP proxy that forwards requests to an origin server and caches GET/HEAD responses to disk.
This project was inspired by the [roadmap.sh](https://roadmap.sh/projects/caching-server) projects section.

## Architecture

```mermaid
flowchart TB
    subgraph Client
        C[HTTP Client<br/>curl / browser]
    end

    subgraph "CachingProxy.AppHost"
        AH[Aspire Orchestrator]
        Dashboard[Aspire Dashboard<br/>Traces • Metrics • Logs]
    end

    subgraph "CachingProxy"
        CLI[Program.cs<br/>CLI Wiring]
        PS[ProxyServer.cs<br/>HTTP Pipeline]
        HU[HttpHeaderUtilities.cs<br/>Header Filtering]
        DC[DiskCache.cs<br/>Persistence]
        PO[ProxyOptions.cs<br/>Configuration]
    end

    subgraph "CachingProxy.ServiceDefaults"
        SD[Extensions.cs<br/>OpenTelemetry • Health]
    end

    subgraph Origin
        OS[Origin Server<br/>e.g. dummyjson.com]
    end

    subgraph Storage
        FS[(Disk Cache<br/>%LOCALAPPDATA%)]
    end

    C -->|Request| PS
    PS -->|X-Cache: HIT| C
    PS -->|X-Cache: MISS| C
    PS --> HU
    PS --> DC
    DC --> FS
    PS -->|Forward| OS
    OS -->|Response| PS
    CLI --> PS
    CLI --> PO
    PS --> SD
    AH -.->|Orchestrates| CLI
    PS -.->|Telemetry| Dashboard
```

## Request Flow

```mermaid
sequenceDiagram
    participant Client
    participant Proxy as CachingProxy
    participant Cache as DiskCache
    participant Origin as Origin Server

    Client->>Proxy: GET /products
    Proxy->>Cache: TryGetAsync(cacheKey)
    
    alt Cache HIT
        Cache-->>Proxy: CacheEntry
        Proxy-->>Client: 200 OK + X-Cache: HIT
    else Cache MISS
        Cache-->>Proxy: null
        Proxy->>Origin: GET /products
        Origin-->>Proxy: 200 OK + body
        Proxy->>Cache: SetAsync(cacheKey, entry)
        Proxy-->>Client: 200 OK + X-Cache: MISS
    end
```

## Features

- **HTTP Forward Proxy**: Forwards requests to a configurable origin server
- **Disk-Based Caching**: Persists cached responses across restarts
- **Cache Headers**: Returns `X-Cache: HIT` or `X-Cache: MISS` to indicate cache status
- **TTL Support**: Optional time-to-live for cached entries
- **CLI Tool**: Installable as a global .NET tool
- **Aspire Integration**: Full observability with OpenTelemetry, health checks, and dashboard

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Repository Structure

```
CachingProxy.slnx                  # XML-based solution file
Directory.Build.props              # Shared build properties (TargetFramework, Nullable, etc.)
Directory.Packages.props           # Central package versioning
.editorconfig                      # Code style enforcement
│
├── CachingProxy.AppHost/          # Aspire orchestrator
│   └── Program.cs                 # Distributed app builder
│
├── CachingProxy.ServiceDefaults/  # Shared defaults
│   └── Extensions.cs              # OpenTelemetry, health checks, resilience
│
├── CachingProxy/                  # Proxy implementation + CLI
│   ├── Program.cs                 # CLI wiring (System.CommandLine)
│   ├── ProxyServer.cs             # HTTP pipeline + forwarding
│   ├── DiskCache.cs               # Disk persistence + TTL
│   ├── ProxyOptions.cs            # Immutable configuration record
│   └── HttpHeaderUtilities.cs     # Hop-by-hop header filtering
│
└── README.md
```

## Usage

### Run Directly

```bash
# Start the proxy on port 3000, forwarding to dummyjson.com
dotnet run --project CachingProxy -- --port 3000 --origin http://dummyjson.com
```

### CLI Options

| Option           | Description                                      | Required |
|------------------|--------------------------------------------------|----------|
| `--port`         | Port for the proxy server                        | Yes*     |
| `--origin`       | Origin server base URL                           | Yes*     |
| `--ttl-seconds`  | Cache TimeToLive in seconds (optional)           | No       |
| `--cache-dir`    | Custom cache directory (optional)                | No       |
| `--clear-cache`  | Clear all cached entries and exit                | No       |

*Required unless `--clear-cache` is specified.

### Test Cache Behavior

```bash
# First request - should return X-Cache: MISS
curl -i http://localhost:3000/products

# Second request - should return X-Cache: HIT
curl -i http://localhost:3000/products
```

Example output:

```
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Cache: MISS
...

HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Cache: HIT
...
```

### Clear Cache

```bash
dotnet run --project CachingProxy -- --clear-cache
```

### Run with Aspire Dashboard

```bash
# From the solution root
dotnet run --project CachingProxy.AppHost
```

This launches the Aspire dashboard with full observability including:
- Distributed tracing
- Metrics
- Structured logging
- Health checks at `/health` and `/alive`

### Health Endpoints

When running in development mode, the following endpoints are available:

- `GET /health` - Overall health status
- `GET /alive` - Liveness probe

## Package as Global Tool

```bash
# Build and pack
dotnet pack CachingProxy -c Release

# Install globally
dotnet tool install -g --add-source ./CachingProxy/nupkg CachingProxy

# Verify installation
caching-proxy --help

# Run as global tool
caching-proxy --port 3000 --origin http://dummyjson.com
```

### Uninstall Global Tool

```bash
dotnet tool uninstall -g CachingProxy
```

## Cache Details

### Cache Entry Structure

```mermaid
classDiagram
    class CacheEntry {
        +int StatusCode
        +Dictionary~string, string[]~ Headers
        +Dictionary~string, string[]~ ContentHeaders
        +byte[] Body
        +DateTimeOffset StoredAtUtc
    }
    
    class DiskCache {
        -string _root
        +DefaultCacheDir() string
        +Clear() void
        +TryGetAsync(cacheKey, ttl, ct) CacheEntry?
        +SetAsync(cacheKey, entry, ct) Task
        +ComputeCacheKey(method, uri, accept, auth, cookie) string
    }
    
    DiskCache --> CacheEntry : stores/retrieves
```

### Cache Key Generation

The cache key is a SHA-256 hash of:
- HTTP method (GET, HEAD)
- Full forward URL (origin + path + query string)
- `Accept` header
- `Authorization` header
- `Cookie` header

### Cache Location

Default cache directory:
- **Windows**: `%LOCALAPPDATA%\caching-proxy\cache`
- **Linux/macOS**: `~/.local/share/caching-proxy/cache`

Override with `--cache-dir`:

```bash
caching-proxy --port 3000 --origin http://example.com --cache-dir /path/to/cache
```

### Hop-by-Hop Headers

The following headers are stripped and not cached or forwarded:
- `Connection`
- `Keep-Alive`
- `Proxy-Authenticate`
- `Proxy-Authorization`
- `TE`
- `Trailers`
- `Transfer-Encoding`
- `Upgrade`

## Testing

The project includes comprehensive unit and integration tests compatible with Aspire.

### Test Projects

- **CachingProxy.Tests**: Unit tests for core components
  - DiskCache operations (get, set, expiry, TTL)
  - HttpHeaderUtilities (header filtering, hop-by-hop detection)
  - Component integration (cache + headers)
  
- **CachingProxy.AppHost.Tests**: Aspire integration tests
  - Distributed application startup
  - End-to-end request forwarding
  - Cache HIT/MISS verification

### Running Tests

```bash
# Run all tests
dotnet test CachingProxy.slnx

# Run unit tests only
dotnet test CachingProxy.Tests/CachingProxy.Tests.csproj

# Run Aspire integration tests only
dotnet test CachingProxy.AppHost.Tests/CachingProxy.AppHost.Tests.csproj
```

### Test Coverage

**31 tests** covering:
- ✅ Cache persistence and retrieval
- ✅ TTL expiration
- ✅ Cache key computation
- ✅ Header filtering (hop-by-hop headers)
- ✅ Aspire distributed application startup
- ✅ End-to-end proxy forwarding
- ✅ X-Cache header validation (HIT/MISS)

All tests use:
- **xUnit** for test framework
- **FluentAssertions** for readable assertions
- **Aspire.Hosting.Testing** for distributed app testing

## Development

### Project Dependencies

```mermaid
graph TD
    AppHost[CachingProxy.AppHost] --> Proxy[CachingProxy]
    Proxy --> SD[CachingProxy.ServiceDefaults]
    Tests[CachingProxy.Tests] -.-> Proxy
    AppHostTests[CachingProxy.AppHost.Tests] -.-> AppHost
    
    AppHost -.->|Aspire.Hosting.AppHost| NuGet1[(NuGet)]
    SD -.->|OpenTelemetry.*| NuGet2[(NuGet)]
    SD -.->|Microsoft.Extensions.*| NuGet3[(NuGet)]
    Proxy -.->|System.CommandLine| NuGet4[(NuGet)]
    Tests -.->|xUnit + FluentAssertions| NuGet5[(NuGet)]
    AppHostTests -.->|Aspire.Hosting.Testing| NuGet6[(NuGet)]
```

### Build

```bash
dotnet build CachingProxy.slnx
```

### Run Tests

```bash
dotnet test
```

### Restore Packages

```bash
dotnet restore CachingProxy.slnx
```

### Format Code

```bash
dotnet format CachingProxy.slnx
```

## Configuration via Environment Variables

When running through Aspire, you can configure defaults via environment variables:

| Variable       | Description               |
|----------------|---------------------------|
| `PROXY_PORT`   | Default port (3000)       |
| `PROXY_ORIGIN` | Default origin URL        |

CLI arguments take precedence over environment variables.

## License

MIT
