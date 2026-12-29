$ErrorActionPreference='Stop'
$project=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
& node (Join-Path $PSScriptRoot 'tests\telemetry_state.test.js')
if($LASTEXITCODE -ne 0){throw 'JavaScript feature regressions failed.'}
& node (Join-Path $PSScriptRoot 'tests\motion_clock.test.js')
if($LASTEXITCODE -ne 0){throw 'The animation clock starts before the page scripts are loaded or stays stuck after a failed frame.'}
& node (Join-Path $PSScriptRoot 'tests\i18n.test.js')
if($LASTEXITCODE -ne 0){throw 'Interface texts are missing in a language.'}
& node (Join-Path $PSScriptRoot 'tests\benchmark.test.js')
if($LASTEXITCODE -ne 0){throw 'The benchmark does not count the errors of its own run only.'}
& node (Join-Path $PSScriptRoot 'tests\release_checks.test.js')
if($LASTEXITCODE -ne 0){throw 'A release would not wait for the checks of its commit as expected.'}
# C# tests on xUnit v3 (tests\NexusWpp.Tests): sensor, telemetry and alert rules, monitor coverage behind the pause, then
# the host, settings window, mouse hook, runtime pause and responsive layout harnesses (off screen, never activated).
# Explicit tests (real desktop, exhaustive layout) are left out unless asked for (README "Tests").
Push-Location $project
try { & dotnet test --project (Join-Path $project 'tests\NexusWpp.Tests\NexusWpp.Tests.csproj') --results-directory (Join-Path $project 'work\tests\results') }
finally { Pop-Location }
if($LASTEXITCODE -ne 0){throw 'C# tests (xUnit) failed.'}
