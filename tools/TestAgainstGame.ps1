param([Parameter(Mandatory=$true)][string]$SfdApi)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw '.NET SDK 8 is required for developer tests. The game itself does not need it.' }
$SfdApi = (Resolve-Path -LiteralPath $SfdApi).Path
$projectRoot = Split-Path -Parent $PSScriptRoot
$generated = Join-Path $projectRoot 'tests/generated'
& dotnet run --project (Join-Path $PSScriptRoot 'HarnessGenerator/HarnessGenerator.csproj') -- $SfdApi (Join-Path $projectRoot 'src/Afterlife.cs') $generated
if ($LASTEXITCODE -ne 0) { throw 'Harness generation failed.' }
& dotnet run --project (Join-Path $projectRoot 'tests/Afterlife.Tests.csproj') "-p:SfdApi=$SfdApi" "-p:Generated=$generated"
if ($LASTEXITCODE -ne 0) { throw 'Compilation or behavior tests failed.' }
Write-Host 'Code tests passed. Complete the in-game bot and two-client smoke tests in README.ru.md.'
