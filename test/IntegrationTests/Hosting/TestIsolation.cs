using System.Diagnostics;
using IntegrationTests.Stubs;
using OpenTelemetry;

namespace IntegrationTests.Hosting;

/// <summary>
/// A self-contained isolation scope for one test (or group of tests).
/// Each instance owns a unique <see cref="IsolationKey"/> that is set as
/// OpenTelemetry <see cref="Baggage"/>. The OTel HTTP instrumentation then
/// propagates it as the W3C <c>baggage</c> header on every outgoing request,
/// giving downstream services (or WireMock stubs) a way to correlate
/// requests back to a specific test.
///
/// <b>Lifetime is controlled by the test writer:</b>
/// <list type="bullet">
///   <item>Class-wide field — share one isolation across a <c>[DependsOn]</c> chain.</item>
///   <item>Per-method local — create a fresh isolation in each test when independence is needed.</item>
/// </list>
/// </summary>
internal sealed class TestIsolation
{
    private const string Alphabet = "23456789abcdefghjkmnpqrstvwxyz";

    public static readonly ActivitySource ActivitySource = new("TestIsolation");

    internal AppFixture Fixture { get; }

    /// <summary>
    /// Short unique key (6 chars) that identifies this isolation scope.
    /// </summary>
    public string IsolationKey { get; }

    /// <summary>
    /// A WireMock client whose stubs are scoped to this isolation's <see cref="IsolationKey"/>.
    /// Stubs accumulate across the test run by design — isolation-based matching ensures
    /// only matching stubs are evaluated.
    /// </summary>
    public WireMockClient WireMock => field ??= new WireMockClient(Fixture.CreateWireMockClient())
        .ForIsolation(IsolationKey);

    internal TestIsolation(AppFixture fixture)
    {
        Fixture = fixture;
        IsolationKey = GenerateIsolationKey();
        EnsureBaggage();
    }

    /// <summary>
    /// Re-establishes the <c>test-isolation</c> baggage entry in the current
    /// async context. <see cref="Baggage"/> uses <see cref="AsyncLocal{T}"/>,
    /// so baggage set in one test method does <b>not</b> automatically flow
    /// to subsequent methods in a <c>[DependsOn]</c> chain — this method
    /// bridges that gap.
    /// </summary>
    public void EnsureBaggage()
    {
        Baggage.SetBaggage("test-isolation", IsolationKey);
    }

    private static string GenerateIsolationKey()
    {
        return string.Create(6, Random.Shared, static (span, random) =>
        {
            ReadOnlySpan<char> alphabet = Alphabet;
            for (int i = 0; i < span.Length; i++)
                span[i] = alphabet[random.Next(alphabet.Length)];
        });
    }
}
