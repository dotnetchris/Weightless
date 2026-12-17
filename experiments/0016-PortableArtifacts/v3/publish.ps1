#requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)] [string] $Output)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$destination = [IO.Path]::GetFullPath($Output, $PWD.Path)
$planPath = [IO.Path]::GetTempFileName()
Push-Location (Join-Path $PSScriptRoot '../../..')
try {
    $lab = 'experiments/0016-PortableArtifacts'
    $plan = Get-Content -Raw -LiteralPath "$lab/v2/all.plan.json" | ConvertFrom-Json
    $arithmetic = Get-Content -Raw -LiteralPath "$lab/v3/arithmetic.plan.json" | ConvertFrom-Json
    $plan.synthesis.coverage = 'All retained numbered experiments 0001–0017, with four arithmetic sequencing versions.'
    $plan.sections = @($plan.sections) + @($arithmetic.sections)
    $plan | ConvertTo-Json -Depth 32 | Set-Content -LiteralPath $planPath -Encoding utf8NoBOM
    dotnet run -c Release --project src/Weightless.Publish -- pack "$lab/v3/all.scope.json" --plan $planPath --output $destination --strict --strict-plan
}
finally {
    Pop-Location
    Remove-Item -LiteralPath $planPath
}
