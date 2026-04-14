var builder = DistributedApplication.CreateBuilder(args);

var wiremock = builder.AddWireMock("wiremock")
    .WithLifetime(ContainerLifetime.Session)
    .WithOpenTelemetry();

builder.AddProject<Projects.SampleApi>("sample-api")
    .WithHttpHealthCheck("/health")
    .WithReference(wiremock)
    .WaitFor(wiremock);

await builder.Build().RunAsync();
