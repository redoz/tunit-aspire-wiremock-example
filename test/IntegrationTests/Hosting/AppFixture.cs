using System.Diagnostics;
using Aspire.Hosting;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using TUnit.Aspire;

namespace IntegrationTests.Hosting;

/// <summary>
/// Shared Aspire fixture that boots the AppHost (SampleApi + WireMock) once per
/// test session. Configures OpenTelemetry so that <see cref="OpenTelemetry.Baggage"/>
/// entries are propagated as the W3C <c>baggage</c> header on every outgoing HTTP request.
/// When the dashboard is enabled, TUnit and test-host traces are exported to the
/// Aspire dashboard via OTLP.
/// </summary>
internal sealed class AppFixture : AspireFixture<Projects.AppHost>
{
    protected override void ConfigureBuilder(IDistributedApplicationTestingBuilder builder)
    {
        if (TUnitTraceSetup.Dashboard == DashboardMode.Persisted)
        {
            var sampleApi = builder.Resources.OfType<ProjectResource>().Single(r => r.Name == "sample-api");
            var sampleApiBuilder = builder.CreateResourceBuilder(sampleApi);

            var wiremockResource = builder.Resources.OfType<ContainerResource>().Single(r => r.Name == "wiremock");
            var wiremockBuilder = builder.CreateResourceBuilder(wiremockResource);

            var dashboard = builder.AddContainer("dashboard", "mcr.microsoft.com/dotnet/aspire-dashboard", "13.2")
                .WithLifetime(ContainerLifetime.Persistent)
                .WithHttpEndpoint(port: TUnitTraceSetup.DashboardUiPort, targetPort: 18888, name: "ui", isProxied: false)
                .WithEndpoint(port: TUnitTraceSetup.DashboardOtlpPort, targetPort: 18889, scheme: "http", name: "otlp", isProxied: false)
                .WithEnvironment("DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS", "true")
                .WithEnvironment("Dashboard__Api__Enabled", "true")
                .WithEnvironment("Dashboard__Api__AuthMode", "Unsecured");

            sampleApiBuilder
                .WaitFor(dashboard)
                .WithEnvironment(context =>
                {
                    context.EnvironmentVariables["OTEL_EXPORTER_OTLP_ENDPOINT"] = dashboard.GetEndpoint("otlp");
                    context.EnvironmentVariables["OTEL_METRIC_EXPORT_INTERVAL"] = "5000";
                });

            // WireMock runs in a container — can't reach the dashboard via host ports
            // (bound to 127.0.0.1). Use container-to-container networking instead:
            // Aspire puts both containers on the same Podman/Docker network, so the
            // dashboard's EndpointReference resolves to its container hostname.
            //
            // WithOpenTelemetry() in the AppHost does call WithOtlpExporter(), but
            // it targets localhost which is unreachable from inside the container.
            // We override with the container-resolvable endpoint here.
            //
            // Dashboard OTLP ports: 18889 = gRPC, 18890 = HTTP/protobuf.
            // Use gRPC (the default .NET OTel protocol) on port 18889.
            wiremockBuilder
                .WaitFor(dashboard)
                .WithLifetime(ContainerLifetime.Persistent)
                .WithEnvironment(context =>
                {
                    context.EnvironmentVariables["OTEL_EXPORTER_OTLP_ENDPOINT"] = dashboard.GetEndpoint("otlp");
                    context.EnvironmentVariables["OTEL_EXPORTER_OTLP_PROTOCOL"] = "grpc";
                })
                // Include admin requests and match details in WireMock traces.
                // These supplement the flags set by WithOpenTelemetry() in the AppHost.
                // See https://wiremock.org/dotnet/opentelemetry-tracing/#cli-arguments
                .WithArgs(
                    "--ActivityTracingExcludeAdminRequests", "false",
                    "--ActivityTracingRecordMatchDetails", "true",
                    "--OpenTelemetryExcludeAdminRequests", "false");

            builder.Services.AddOpenTelemetry()
                .ConfigureResource(r =>
                {
                    r.Clear();
                    r.AddService("IntegrationTests");
                })
                .WithTracing(tracing =>
                {
                    tracing
                        .AddSource(TestIsolation.ActivitySource.Name)
                        .AddHttpClientInstrumentation(opts =>
                            opts.FilterHttpRequestMessage = req =>
                            {
                                if (Activity.Current is null) return false;

                                // Filter out Aspire DCP infrastructure traffic
                                // (orchestration polling, container/executable log streaming).
                                // DCP paths: /admin/execution, /apis/usvc-dev.../v1/...
                                // Test paths: /__admin/* (WireMock), /weatherforecast, /health
                                var path = req.RequestUri?.AbsolutePath;
                                if (path?.StartsWith("/admin/") == true || path?.StartsWith("/apis/") == true)
                                    return false;

                                return true;
                            })
                        .AddOtlpExporter(opts =>
                            opts.Endpoint = new Uri($"http://localhost:{TUnitTraceSetup.DashboardOtlpPort}"));
                });
        }
        else
        {
            // Register OTel tracing in the test host so the HTTP instrumentation
            // propagates both traceparent and baggage headers automatically.
            builder.Services.AddOpenTelemetry()
                .WithTracing(tracing =>
                {
                    tracing
                        .AddSource(TestIsolation.ActivitySource.Name)
                        .AddHttpClientInstrumentation();
                });
        }
    }

    protected override void ConfigureAppHost(
        DistributedApplicationOptions options,
        HostApplicationBuilderSettings settings)
    {
        // Disable the built-in Aspire dashboard when using a standalone container
        // or when no dashboard is needed. Only keep it for DashboardMode.On.
        if (TUnitTraceSetup.Dashboard != DashboardMode.Off)
            options.DisableDashboard = TUnitTraceSetup.Dashboard != DashboardMode.On;

        options.AllowUnsecuredTransport = true;
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        if (TUnitTraceSetup.Dashboard == DashboardMode.Off) return;

        var (resourceName, urlName) = TUnitTraceSetup.Dashboard switch
        {
            DashboardMode.Persisted => ("dashboard", "ui"),
            _ => ("aspire-dashboard", ""),
        };

        var rns = App.Services.GetRequiredService<ResourceNotificationService>();
        var dashboardEvent = await rns.WaitForResourceAsync(
                resourceName,
                e => string.Equals(e.Snapshot.State?.Text, KnownResourceStates.Running, StringComparison.Ordinal))
            .WaitAsync(TimeSpan.FromSeconds(30));

        var uiUrl = string.IsNullOrEmpty(urlName)
            ? dashboardEvent.Snapshot.Urls.FirstOrDefault()?.Url
            : dashboardEvent.Snapshot.Urls
                .FirstOrDefault(u => string.Equals(u.Name, urlName, StringComparison.Ordinal))?.Url;

        if (!string.IsNullOrEmpty(uiUrl))
        {
            Process.Start(new ProcessStartInfo(uiUrl) { UseShellExecute = true });
        }
    }

    protected override bool ShouldWaitForResource(IResource resource)
        => base.ShouldWaitForResource(resource) && !resource.Name.EndsWith("-rebuilder");

    /// <summary>
    /// Creates an <see cref="HttpClient"/> whose base address points at the
    /// SampleApi project managed by the Aspire AppHost.
    /// </summary>
    public HttpClient CreateApiClient() => CreateHttpClient("sample-api");

    /// <summary>
    /// Creates an <see cref="HttpClient"/> whose base address points at the
    /// WireMock container (used for admin API calls like stub setup and journal queries).
    /// </summary>
    public HttpClient CreateWireMockClient() => CreateHttpClient("wiremock");

    /// <summary>
    /// Creates a new <see cref="TestIsolation"/> with a unique isolation key.
    /// </summary>
    public TestIsolation CreateIsolation() => new(this);
}
