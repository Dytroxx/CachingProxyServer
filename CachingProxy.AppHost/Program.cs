var builder = DistributedApplication.CreateBuilder(args);

// Add the caching proxy with default origin configuration
var cachingProxy = builder.AddProject<Projects.CachingProxy>("caching-proxy")
    .WithEnvironment("PROXY_ORIGIN", "http://dummyjson.com")
    .WithHttpEndpoint(name: "proxy", env: "PROXY_PORT");

builder.Build().Run();
