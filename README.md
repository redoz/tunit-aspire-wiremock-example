# TUnit + Aspire + WireMock: Integration Test Isolation

A sample showing how to achieve **parallel-safe test isolation** in integration tests using [TUnit](https://github.com/thomhurst/TUnit), [.NET Aspire](https://learn.microsoft.com/dotnet/aspire/), [WireMock](https://wiremock.org/), and [OpenTelemetry Baggage](https://opentelemetry.io/docs/concepts/signals/baggage/).

## The Problem

Parallel integration tests share infrastructure — HTTP endpoints, downstream stubs, databases. Requests from different tests can interfere with each other unless each test's traffic is **isolated**.

## The Solution

Each test gets a unique **isolation key**, set as OTel baggage:

```csharp
Baggage.SetBaggage("test-isolation", isolationKey);
```

The OTel HTTP instrumentation propagates it as the W3C `baggage` header on every outgoing request — through every hop:

```
Test ──(baggage)──▶ SUT ──(baggage)──▶ WireMock
                                        ▲
                                stub matches on header
```

WireMock stubs use a `ContainsMatcher` on the `baggage` header so they **only match requests from the correct test**.

## How Trace Correlation Works

OpenTelemetry uses the W3C `traceparent` header to correlate spans across process boundaries. When the test calls the SUT, the OTel HTTP instrumentation injects a `traceparent` header containing the current trace ID and span ID. The SUT's OTel SDK reads it and creates child spans in the **same trace**. When the SUT calls WireMock, the same thing happens — so a single trace in the Aspire dashboard shows the full request chain from test → SUT → WireMock.

The `baggage` header travels alongside `traceparent` but serves a different purpose: it carries the isolation key for stub matching, not trace correlation.

## Key Components

| File | Purpose |
|------|---------|
| `src/SampleApi/Program.cs` | Minimal API SUT — creates spans, logs, calls WireMock |
| `src/AppHost/Program.cs` | Aspire AppHost — orchestrates SampleApi + WireMock |
| `test/.../Hosting/AppFixture.cs` | Shared fixture — boots the AppHost, configures OTel export |
| `test/.../Hosting/TestIsolation.cs` | Creates isolation keys, sets baggage, owns the scoped WireMock client |
| `test/.../Hosting/IsolatedScenario.cs` | Base test class — re-establishes baggage before each `[DependsOn]` step |
| `test/.../Stubs/WireMockClient.cs` | WireMock admin client — auto-tags stubs with isolation matchers |
| `test/.../Tests/BaggagePropagationTest.cs` | Scenario test — stub setup → call SUT → assert |

## The AsyncLocal Problem

`Baggage` uses `AsyncLocal<T>`. In TUnit, each `[DependsOn]` method runs in a new async context, so baggage set in step 1 is lost by step 2. `IsolatedScenario` solves this with a `[Before(HookType.Test)]` hook that re-establishes baggage before every step.

## Observability

Four trace sources feed into the Aspire dashboard:

| Source | Service | Captures |
|--------|---------|----------|
| TUnit framework | `TUnit` | Test session, suites, cases, hooks |
| Test host | `IntegrationTests` | HTTP calls from tests, stub setup spans |
| SampleApi | `SampleApi` | Inbound requests, downstream calls, logs |
| WireMock | `WireMock.Net` | Stub matches, admin API calls |

### `TEST_DASHBOARD` environment variable

| Value | Behaviour |
|-------|-----------|
| *(unset)* | No dashboard, no trace export. Default for CI. |
| `on` | Aspire's built-in dashboard (session lifetime). |
| `persisted` | Standalone dashboard container at `http://localhost:18888` — survives across test runs. |

## Running

```powershell
./test.ps1                       # no dashboard (CI)
./test.ps1 -Dashboard on         # session dashboard
./test.ps1 -Dashboard persisted  # persistent dashboard at http://localhost:18888
```

> Requires .NET 10 SDK and a container runtime (Docker or Podman).
