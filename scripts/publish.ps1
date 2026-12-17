param(
    [ValidateSet("win-x64","win-arm64")][string[]]$Runtime = @("win-x64","win-arm64"),
    [ValidateSet("release","optimized")][string]$Output = "release"
)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $out = New-Item -ItemType Directory -Force "artifacts/$Output"
    $work = "src/MmcssTweaker.App/obj/release-stage"
    foreach ($rid in $Runtime) {
        foreach ($standalone in $false,$true) {
            $arch = $rid.Substring(4)
            $name = if ($standalone) { "MmcssTweaker-$arch-Standalone.exe" } else { "MmcssTweaker-$arch.exe" }
            dotnet publish src/MmcssTweaker.App -c Release -r $rid -o $work "-p:SelfContained=$standalone" `
                -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -warnaserror
            if ($LASTEXITCODE) { throw "Publish failed for $name" }
            $runtimeConfig = Get-Content "src/MmcssTweaker.App/bin/Release/net10.0-windows/$rid/MmcssTweaker.App.runtimeconfig.json" -Raw | ConvertFrom-Json
            if ([bool]$runtimeConfig.runtimeOptions.includedFrameworks -ne $standalone) { throw "Incorrect runtime for $name" }
            $config = $runtimeConfig.runtimeOptions.configProperties
            if (!$config.'System.Runtime.TieredCompilation' -or !$config.'System.Runtime.TieredPGO') {
                throw "Tiered compilation or PGO disabled for $name"
            }
            $target = Join-Path $out.FullName $name
            [IO.File]::Move((Resolve-Path "$work/MmcssTweaker.App.exe").Path, $target, $true)
        }
    }
    $checksums = Get-ChildItem -LiteralPath $out.FullName -Filter 'MmcssTweaker-*.exe' -File |
        Sort-Object Name | ForEach-Object { "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)  $($_.Name)" }
    $checksums | Set-Content (Join-Path $out.FullName SHA256SUMS.txt) -Encoding ascii
}
finally { Pop-Location }
