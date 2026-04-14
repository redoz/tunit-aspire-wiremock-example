using RestEase;
using WireMock.Admin.Mappings;
using WireMock.Admin.Requests;
using WireMock.Client;
using WireMock.Types;

namespace IntegrationTests.Stubs;

/// <summary>
/// Domain-specific client for configuring WireMock stubs via the
/// <see cref="IWireMockAdminApi"/> typed REST client.
/// When scoped to an isolation key, every stub automatically gets a
/// <c>baggage</c> header matcher so it only matches requests from
/// the owning test.
/// </summary>
internal sealed class WireMockClient
{
    private readonly IWireMockAdminApi _api;
    private readonly string? _isolationKey;
    private readonly int _defaultPriority;

    public WireMockClient(HttpClient adminClient)
    {
        _api = RestClient.For<IWireMockAdminApi>(adminClient);
        _isolationKey = null;
        _defaultPriority = 100;
    }

    private WireMockClient(IWireMockAdminApi api, string isolationKey)
    {
        _api = api;
        _isolationKey = isolationKey;
        _defaultPriority = 1;
    }

    /// <summary>
    /// Returns a scoped client whose stubs only match requests carrying the
    /// W3C <c>baggage</c> header with <c>test-isolation={isolationKey}</c>.
    /// </summary>
    public WireMockClient ForIsolation(string isolationKey) => new(_api, isolationKey);

    /// <summary>
    /// Registers a mapping model. Isolation tagging and baggage header
    /// matchers are automatically applied when an isolation key is set.
    /// </summary>
    public async Task SetupMappingAsync(MappingModel mapping)
    {
        mapping.Priority ??= _defaultPriority;
        if (_isolationKey != null)
        {
            var tag = $"isolation:{_isolationKey}";
            mapping.Title = mapping.Title != null ? $"{tag} | {mapping.Title}" : tag;

            var baggageHeaders = BuildBaggageHeaderModels();
            if (baggageHeaders != null && mapping.Request != null)
            {
                mapping.Request.Headers = mapping.Request.Headers != null
                    ? [.. mapping.Request.Headers, .. baggageHeaders]
                    : baggageHeaders;
            }
        }

        await _api.PostMappingAsync(mapping);
    }

    /// <summary>
    /// Returns journal entries that carry this isolation's <c>baggage</c> header.
    /// Returns all entries when no isolation key is set.
    /// </summary>
    public async Task<IList<LogEntryModel>> GetIsolationRequestsAsync()
    {
        var allRequests = await _api.GetRequestsAsync();
        if (_isolationKey == null) return allRequests;

        return allRequests
            .Where(r => r.Request?.Headers?.ContainsKey("baggage") == true &&
                r.Request.Headers["baggage"].Any(b => b.Contains($"test-isolation={_isolationKey}", StringComparison.Ordinal)))
            .ToList();
    }

    private IList<HeaderModel>? BuildBaggageHeaderModels()
    {
        if (_isolationKey == null) return null;

        return
        [
            new HeaderModel
            {
                Name = "baggage",
                Matchers =
                [
                    new MatcherModel { Name = "WildcardMatcher", Pattern = $"*test-isolation={_isolationKey}*" }
                ]
            }
        ];
    }
}
