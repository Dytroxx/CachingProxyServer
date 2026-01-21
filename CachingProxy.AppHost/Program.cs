var builder = DistributedApplication.CreateBuilder(args);

// Add the caching proxy with default origin configuration
var cachingProxy = builder.AddProject<Projects.CachingProxy>("caching-proxy")
    .WithEnvironment("PROXY_ORIGIN", "http://dummyjson.com")
    .WithHttpEndpoint(name: "proxy");

builder.Build().Run();
