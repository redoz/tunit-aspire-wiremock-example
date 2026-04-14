using TUnit.Core;

namespace IntegrationTests.Hosting;

/// <summary>
/// Base class for integration test scenarios that require per-class test isolation.
/// Lazily creates a <see cref="TestIsolation"/> (once per shared context) and
/// re-establishes baggage before each test method so
/// <see cref="System.Threading.AsyncLocal{T}"/> values flow across
/// <c>[DependsOn]</c> chains.
/// </summary>
internal abstract class IsolatedScenario<TContext>
    where TContext : IIsolatedContext
{
    private static int _step;

    protected AppFixture Fixture { get; }
    protected TContext Context { get; }

    protected TestIsolation Isolation
    {
        get
        {
            if (Context.Isolation is not { } isolation)
                throw new InvalidOperationException("TestIsolation has not been initialized.");

            return isolation;
        }
    }

    protected IsolatedScenario(AppFixture fixture, TContext context)
    {
        Fixture = fixture;
        Context = context;
        context.Isolation ??= fixture.CreateIsolation();
    }

    /// <summary>
    /// Runs before every test method.
    /// <list type="number">
    ///   <item>Numbers the test step for deterministic display ordering.</item>
    ///   <item>Re-establishes OTel baggage (lost between <c>[DependsOn]</c> methods
    ///         because <see cref="OpenTelemetry.Baggage"/> is <c>AsyncLocal</c>).</item>
    ///   <item>Snapshots async-local values into the <see cref="TestContext"/> so
    ///         TUnit can restore them on the correct async context.</item>
    /// </list>
    /// </summary>
    [Before(HookType.Test)]
    public async Task BeforeTest(TestContext testContext)
    {
        var step = Interlocked.Increment(ref _step);
        testContext.Metadata.DisplayName = $"{step:D2}. {testContext.Metadata.DisplayName}";
        Isolation.EnsureBaggage();
        testContext.AddAsyncLocalValues();
        await Task.Yield();
    }
}
