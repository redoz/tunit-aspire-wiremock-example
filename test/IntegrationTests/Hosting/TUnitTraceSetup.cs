using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using TUnit.Core;

namespace IntegrationTests.Hosting;

/// <summary>
/// Controls whether the Aspire dashboard container is started during tests.
/// Set via the <c>TEST_DASHBOARD</c> environment variable.
/// </summary>
internal enum DashboardMode
{
    /// <summary>No dashboard container; no trace/metric export. Default (CI).</summary>
    Off,

    /// <summary>Dashboard container with <see cref="ContainerLifetime.Session"/> lifetime; removed after tests.</summary>
    On,

    /// <summary>Dashboard container with <see cref="ContainerLifetime.Persistent"/> lifetime; survives across runs.</summary>
    Persisted,
}

/// <summary>
/// Subscribes to TUnit's <c>ActivitySource</c> at the very start of the test session
/// so that framework-level traces (discovery, execution, etc.) are captured and
/// exported to the Aspire dashboard. This must happen before any fixture
/// initialisation; a fixture-scoped provider would be too late.
/// </summary>
internal static class TUnitTraceSetup
{
    internal const int DashboardUiPort = 18888;
    internal const int DashboardOtlpPort = 18889;

    /// <summary>
    /// Set <c>TEST_DASHBOARD</c> to <c>on</c> (session-scoped) or <c>persisted</c>
    /// (survives across runs) to start the Aspire dashboard and export telemetry.
    /// Any other value (or unset) means <see cref="DashboardMode.Off"/>.
    /// </summary>
    internal static DashboardMode Dashboard { get; } = ParseDashboardMode();

    private static TracerProvider? _tracerProvider;

    [Before(HookType.TestSession)]
    public static void SetupTracing()
    {
        if (Dashboard != DashboardMode.Persisted) return;

        _tracerProvider = Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(ResourceBuilder.CreateEmpty()
                .AddService("TUnit"))
            .AddSource("TUnit")
            .AddOtlpExporter(opts =>
                opts.Endpoint = new Uri($"http://localhost:{DashboardOtlpPort}"))
            .Build();
    }

    [After(HookType.TestSession)]
    public static void TeardownTracing()
    {
        _tracerProvider?.Dispose();
    }

    private static DashboardMode ParseDashboardMode()
    {
        var value = Environment.GetEnvironmentVariable("TEST_DASHBOARD");
        if (string.IsNullOrEmpty(value))
            return DashboardMode.Off;

        return Enum.TryParse<DashboardMode>(value, ignoreCase: true, out var mode)
            ? mode
            : DashboardMode.Off;
    }
}
