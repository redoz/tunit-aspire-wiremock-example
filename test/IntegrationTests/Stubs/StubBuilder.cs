using WireMock.Admin.Mappings;

namespace IntegrationTests.Stubs;

/// <summary>
/// Fluent builder for composing stateless WireMock stubs.
/// Each <see cref="On{TOp}"/> call registers a single request/response pair.
/// </summary>
/// <example>
/// <code>
/// await isolation.SetupStubsAsync(stubs =>
/// {
///     stubs.On&lt;GetWeather&gt;().Respond(r => r.Sunny(isolation.IsolationKey));
/// });
/// </code>
/// </example>
internal sealed class StubBuilder
{
    private readonly WireMockClient _stubs;
    private readonly List<MappingEntry> _mappings = [];

    internal StubBuilder(WireMockClient stubs)
    {
        _stubs = stubs;
    }

    public ResponseBuilder<TOp> On<TOp>()
        where TOp : struct, IStubOperation<TOp>
        => new(this, TOp.CreateRequest());

    public ResponseBuilder<TOp> On<TOp>(Func<TOp, RequestModel> match)
        where TOp : struct, IStubOperation<TOp>
        => new(this, match(new TOp()));

    internal async Task SetupAsync()
    {
        foreach (var mapping in _mappings)
        {
            await _stubs.SetupMappingAsync(new MappingModel
            {
                Title = mapping.OperationName,
                Request = mapping.Request,
                Response = mapping.Response,
            });
        }
    }

    private sealed class MappingEntry
    {
        public required string OperationName { get; init; }
        public required RequestModel Request { get; init; }
        public required ResponseModel Response { get; init; }
    }

    /// <summary>
    /// Chains after <see cref="StubBuilder.On{TOp}"/>. Call <see cref="Respond"/>
    /// to select the canned response.
    /// </summary>
    internal readonly struct ResponseBuilder<TOp>(StubBuilder builder, RequestModel request)
        where TOp : struct, IStubOperation<TOp>
    {
        public StubBuilder Respond(Func<TOp, ResponseModel> respond)
        {
            builder._mappings.Add(new MappingEntry
            {
                OperationName = TOp.OperationName,
                Request = request,
                Response = respond(new TOp()),
            });
            return builder;
        }
    }
}
