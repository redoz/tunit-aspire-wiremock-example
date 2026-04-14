using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// OTel: export traces & logs to the Aspire dashboard and propagate
// the W3C baggage header on outgoing HTTP requests.
builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
});

builder.Services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing
            .AddSource("SampleApi")
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();
    })
    .UseOtlpExporter();

// Service discovery resolves http://wiremock to the actual container endpoint.
builder.Services.AddServiceDiscovery();
builder.Services.AddHttpClient("downstream", client =>
{
    client.BaseAddress = new Uri("http://wiremock");
}).AddServiceDiscovery();

var app = builder.Build();

var source = new ActivitySource("SampleApi");

app.MapGet("/weatherforecast", async (IHttpClientFactory factory, ILogger<Program> logger) =>
{
    using var activity = source.StartActivity("FetchWeather");

    try
    {
        logger.LogInformation("Fetching weather forecast from downstream service");

        using var client = factory.CreateClient("downstream");
        var response = await client.GetAsync("/api/weather");

        activity?.SetTag("downstream.status_code", (int)response.StatusCode);
        logger.LogInformation("Downstream responded with {StatusCode}", response.StatusCode);

        if (!response.IsSuccessStatusCode)
        {
            activity?.SetStatus(ActivityStatusCode.Error, $"Downstream returned {(int)response.StatusCode}");
            return Results.StatusCode((int)response.StatusCode);
        }

        var body = await response.Content.ReadAsStringAsync();
        activity?.SetStatus(ActivityStatusCode.Ok);
        return Results.Content(body, "application/json");
    }
    catch (Exception ex)
    {
        activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
        throw;
    }
});

app.MapGet("/health", () => Results.Ok());

app.Run();
