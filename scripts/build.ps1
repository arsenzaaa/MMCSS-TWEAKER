param([ValidateSet('Debug','Release')]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    dotnet build MmcssTweaker.slnx -c $Configuration -warnaserror
    if ($LASTEXITCODE) { throw 'Build failed' }
    dotnet test MmcssTweaker.slnx -c $Configuration --no-build
    if ($LASTEXITCODE) { throw 'Tests failed' }
    dotnet run --project tests/MmcssTweaker.Smoke -c $Configuration --no-build
    if ($LASTEXITCODE) { throw 'WPF smoke failed' }
}
finally { Pop-Location }
