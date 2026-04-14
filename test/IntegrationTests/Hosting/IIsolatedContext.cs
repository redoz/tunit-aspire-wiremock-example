namespace IntegrationTests.Hosting;

/// <summary>
/// Implemented by per-class context objects that participate in test isolation.
/// The <see cref="IsolatedScenario{TContext}"/> base class assigns the
/// <see cref="Isolation"/> during construction.
/// </summary>
internal interface IIsolatedContext
{
    TestIsolation? Isolation { get; set; }
}
