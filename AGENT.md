# Agent Notes

## Running Tests

```powershell
# No dashboard (CI default)
./test.ps1

# With Aspire's built-in session dashboard (removed after tests)
./test.ps1 on

# With standalone persistent dashboard (survives across runs)
./test.ps1 persisted
```

## Dashboard Telemetry HTTP API

When running with `persisted` mode, the dashboard container (image `13.2+`) exposes
a REST API at `http://localhost:18888/api/telemetry/`. This is enabled via
`Dashboard__Api__Enabled=true` and `Dashboard__Api__AuthMode=Unsecured` environment
variables set in `AppFixture.cs`.

### Endpoints

| Endpoint | Description |
|----------|-------------|
| `GET /api/telemetry/resources` | List resources that have telemetry data |
| `GET /api/telemetry/traces` | List traces (OTLP JSON) |
| `GET /api/telemetry/traces/{traceId}` | Get a specific trace with all its spans |
| `GET /api/telemetry/spans` | List spans (OTLP JSON), supports `?follow=true` for streaming |
| `GET /api/telemetry/logs` | List structured logs (OTLP JSON), supports `?follow=true` for streaming |

### Query Parameters

All list endpoints support:

- `?resource=<name>` — filter by resource/service name (returns 404 if not found)
- `?limit=<n>` — max results (default: 200 for spans/logs, 100 for traces)

Additional filters:

- **spans/traces**: `?hasError=true|false`, `?traceId=<id>`
- **logs**: `?severity=Trace|Debug|Information|Warning|Error|Critical`, `?traceId=<id>`
- **spans/logs**: `?follow=true` — real-time NDJSON streaming

### Example: Query from PowerShell

```powershell
# List resources
Invoke-RestMethod http://localhost:18888/api/telemetry/resources

# Get all traces
Invoke-RestMethod http://localhost:18888/api/telemetry/traces

# Get a specific trace by ID
Invoke-RestMethod http://localhost:18888/api/telemetry/traces/<traceId>

# Get spans for a specific resource
Invoke-RestMethod "http://localhost:18888/api/telemetry/spans?resource=sample-api"

# Get error spans only
Invoke-RestMethod "http://localhost:18888/api/telemetry/spans?hasError=true"

# Get error+ logs
Invoke-RestMethod "http://localhost:18888/api/telemetry/logs?severity=Error"

# Stream spans in real-time (NDJSON)
curl "http://localhost:18888/api/telemetry/spans?follow=true"
```

### Response Format

Responses use standard OTLP JSON wrapped in an envelope:

```json
{
  "data": {
    "resourceSpans": [ ... ]
  },
  "totalCount": 50,
  "returnedCount": 50
}
```

### Important Notes

- The API requires dashboard image tag `13.2` or later (set in `AppFixture.cs`).
- The `latest` tag currently points to 8.x which does **not** have this API.
- The API is only available when running in `persisted` mode (the standalone
  dashboard container). It is not available in `on` mode (Aspire's built-in dashboard).
- No authentication is needed — the container runs with `AuthMode=Unsecured`.
