using WireMock.Admin.Mappings;

#pragma warning disable CA1822 // Instance methods on operation structs scope responses to the matching operation type

namespace IntegrationTests.Stubs;

/// <summary>
/// Defines a WireMock-stubbable operation. Each implementation is a lightweight
/// struct that describes the request shape and provides canned responses.
/// </summary>
internal interface IStubOperation<TSelf> where TSelf : struct, IStubOperation<TSelf>
{
    static abstract RequestModel CreateRequest();
    static abstract string OperationName { get; }
}

/// <summary>
/// Matches <c>GET /api/weather</c> — the downstream weather endpoint that
/// SampleApi calls through its <c>downstream</c> HttpClient.
/// </summary>
internal readonly struct GetWeather : IStubOperation<GetWeather>
{
    public static string OperationName => "GetWeather";

    public static RequestModel CreateRequest() => new()
    {
        Methods = ["GET"],
        Path = new { Matchers = new[] { new MatcherModel { Name = "WildcardMatcher", Pattern = "/api/weather" } } },
    };

    public ResponseModel Sunny(string isolationKey) => new()
    {
        StatusCode = 200,
        Headers = new Dictionary<string, object> { ["Content-Type"] = "application/json" },
        BodyAsJson = new { temperature = 72, condition = "Sunny", isolation = isolationKey },
    };

    public ResponseModel Rainy(string isolationKey) => new()
    {
        StatusCode = 200,
        Headers = new Dictionary<string, object> { ["Content-Type"] = "application/json" },
        BodyAsJson = new { temperature = 55, condition = "Rainy", isolation = isolationKey },
    };

    public ResponseModel ServiceUnavailable() => new()
    {
        StatusCode = 503,
        Headers = new Dictionary<string, object> { ["Content-Type"] = "application/json" },
        BodyAsJson = new { error = "Service temporarily unavailable" },
    };
}
