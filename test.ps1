#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Runs the integration tests with an optional Aspire dashboard.

.PARAMETER Dashboard
    Controls the Aspire dashboard mode:
      off       — No dashboard, no trace export. (default)
      on        — Aspire's built-in session dashboard (removed after tests).
      persisted — Standalone dashboard container that survives across runs.
                  Opens http://localhost:18888 in your browser.

.EXAMPLE
    ./test.ps1
    ./test.ps1 -Dashboard persisted
    ./test.ps1 persisted
#>
param(
    [ValidateSet('off', 'on', 'persisted')]
    [string]$Dashboard = 'off'
)

$env:TEST_DASHBOARD = $Dashboard
dotnet test --project test/IntegrationTests
