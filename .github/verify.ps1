#requires -Version 7.4
[CmdletBinding()]
param([string] $Output = "artifacts/ci-$([guid]::NewGuid().ToString('N'))")

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Join-Path $PSScriptRoot '..')
try {
    if (Test-Path -LiteralPath $Output) { throw 'Choose a new verification directory under artifacts/.' }
    $outputRoot = [IO.Path]::GetFullPath($Output, $PWD.Path)
    $relative = [IO.Path]::GetRelativePath($PWD.Path, $outputRoot).Replace('\','/')
    if (!$relative.StartsWith('artifacts/', [StringComparison]::Ordinal)) { throw 'Use a directory below artifacts/.' }
    $lab = 'experiments/0016-PortableArtifacts'
    git cat-file -e '621914a2b0f8060546b2f2ca3e133debf56214a4^{commit}'
    dotnet build Weightless.slnx -c Release
    dotnet run -c Release --no-build --project src/Weightless -- suite "$relative/core"
    foreach ($wire in Get-ChildItem experiments/0004-TypedContext/evidence-v1/encodings -File) {
        if ((Get-FileHash $wire.FullName).Hash -ne (Get-FileHash "$relative/core/encodings/$($wire.Name)").Hash) {
            throw "Core encoding changed: $($wire.Name)"
        }
    }
    # Refutations are successful research outcomes. LabRun exits nonzero on a broken check.
    $routes = Get-ChildItem 'experiments/000[6-9]-*/v*','experiments/001[0-4]-*/v*' -Directory |
        Where-Object Name -Match '^v[0-9]+$' | Sort-Object FullName
    if ($routes.Count -lt 16) { throw 'Missing retained lab routes.' }
    foreach ($route in $routes) {
        dotnet run -c Release --project $route.FullName -- "$relative/labs"
    }
    $result = "$relative/labs/0006-v1/product-settlement/v1/result.json"
    if ((Get-FileHash $result).Hash -ne (Get-FileHash experiments/0013-ProductSettlement/evidence-v1/result.json).Hash) {
        throw 'Product settlement differs from the retained evidence.'
    }
    dotnet run -c Release --project experiments/0015-MilestoneAccounting/regression-v1
    dotnet run -c Release --no-build --project "$lab/v2" -- "$relative/publications"
    foreach ($edition in 'all-experiments','initial-experiments') {
        dotnet run -c Release --no-build --project src/Weightless.Publish -- verify "$lab/evidence-v2/$edition.html" --json
    }
    Write-Host "Verified $($routes.Count) routes and both editions. Replay outputs are in $relative."
}
finally { Pop-Location }
