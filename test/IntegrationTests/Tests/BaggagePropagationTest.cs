using IntegrationTests.Hosting;
using IntegrationTests.Stubs;

namespace IntegrationTests.Tests;

/// <summary>
/// Shared context for the baggage propagation scenario.
/// Lives for the lifetime of the test class, so state set in one
/// <c>[DependsOn]</c> step is visible in later steps.
/// </summary>
internal sealed class BaggagePropagationContext : IIsolatedContext
{
    public TestIsolation? Isolation { get; set; }
    public HttpResponseMessage? Response { get; set; }
}

/// <summary>
/// Demonstrates end-to-end baggage propagation:
/// <list type="number">
///   <item>The test sets OTel baggage with a unique isolation key.</item>
///   <item>The test calls the SUT — OTel HTTP instrumentation adds the
///         W3C <c>baggage</c> header automatically.</item>
///   <item>The SUT creates a span and logs, then calls WireMock downstream —
///         the baggage header is forwarded by the SUT's own OTel instrumentation.</item>
///   <item>WireMock's stub <b>only matches</b> when the <c>baggage</c> header
///         contains the correct isolation key, proving the full chain works.</item>
/// </list>
/// </summary>
[ClassDataSource<AppFixture, BaggagePropagationContext>(Shared = [SharedType.PerTestSession, SharedType.PerClass])]
[DisplayName("Baggage propagation: test → SUT → WireMock")]
internal sealed class BaggagePropagationTest(AppFixture fixture, BaggagePropagationContext context)
    : IsolatedScenario<BaggagePropagationContext>(fixture, context)
{
    [Test]
    [DisplayName("Given a WireMock stub scoped to this test's isolation key")]
    public async Task GivenIsolationScopedStub()
    {
        // The stub ONLY matches requests whose `baggage` header contains
        // our unique isolation key. If the header isn't propagated through
        // the SUT, the stub won't match → WireMock returns 404 → test fails.
        await Isolation.SetupStubsAsync(stubs =>
        {
            stubs.On<GetWeather>().Respond(r => r.Sunny(Isolation.IsolationKey));
        });
    }

    [Test]
    [DisplayName("When the SUT is called, it forwards the baggage to the downstream")]
    [DependsOn(nameof(GivenIsolationScopedStub))]
    public async Task WhenSutIsCalled()
    {
        // Test → SUT: OTel HTTP instrumentation adds the `baggage` header.
        // SUT → WireMock: the SUT's own OTel HTTP instrumentation forwards it.
        using var client = Fixture.CreateApiClient();
        Context.Response = await client.GetAsync("/weatherforecast");
    }

    [Test]
    [DisplayName("Then the response proves the isolation-scoped stub matched")]
    [DependsOn(nameof(WhenSutIsCalled))]
    public async Task ThenIsolationScopedStubMatched()
    {
        // If baggage propagation failed at any hop, WireMock wouldn't match
        // the stub and would return 404, causing the SUT to return a non-200.
        // A 200 with our isolation key in the body proves the full chain worked:
        //   test →(baggage)→ SUT →(baggage)→ WireMock → stub matched ✓
        await Assert.That(Context.Response!.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var body = await Context.Response.Content.ReadAsStringAsync();
        await Assert.That(body)
            .Contains(Isolation.IsolationKey, StringComparison.Ordinal);
    }
}
