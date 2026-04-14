using System.Diagnostics;
using IntegrationTests.Stubs;

namespace IntegrationTests.Hosting;

internal static class TestIsolationStubExtensions
{
    extension(TestIsolation isolation)
    {
        /// <summary>
        /// Builds and registers stateless WireMock stubs.
        /// Use <c>On&lt;TOp&gt;().Respond(r => ...)</c> to define each request/response pair.
        /// </summary>
        public async Task SetupStubsAsync(Action<StubBuilder> configure)
        {
            // No explicit parent — Activity.Current is TUnit's test body span,
            // so this nests naturally inside the TUnit trace.
            using var activity = TestIsolation.ActivitySource.StartActivity("Setup WireMock Stubs");
            activity?.AddTag("test.isolation.key", isolation.IsolationKey);

            var builder = new StubBuilder(isolation.WireMock);
            configure(builder);
            await builder.SetupAsync();
        }
    }
}
