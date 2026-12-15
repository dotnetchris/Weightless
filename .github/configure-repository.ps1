#requires -Version 7.4
<#
.SYNOPSIS
Audit Weightless on GitHub.com. Only -Apply can change repository settings.
.DESCRIPTION
Use -CheckSha with a commit that passed both gates before installing or repairing
the managed ruleset. Never changes credentials, merges, pushes or starts a workflow.
See docs/GITHUB-PROMOTION.md for bootstrap order and conflict handling.
#>
[CmdletBinding(DefaultParameterSetName='Audit', SupportsShouldProcess)]
param(
    [Parameter(ParameterSetName='Audit')][switch] $Audit,
    [Parameter(Mandatory, ParameterSetName='Apply')][switch] $Apply,
    [Parameter(ParameterSetName='Apply')][ValidatePattern('^[0-9a-fA-F]{40}$')][string] $CheckSha
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repository = 'dotnetchris/Weightless'
$rulesetName = 'Weightless main verification'
$contexts = @('Weightless verification', 'Weightless CodeQL')
$actionsApp = 15368 # GitHub.com GitHub Actions App. Confirmed against check runs before publishing rules.

function Invoke-RepositoryApi {
    param([string] $Path, [string] $Method = 'GET', [hashtable] $Body)
    $endpoint = "repos/$repository$Path"
    $arguments = @('api','--hostname','github.com','--method',$Method,$endpoint)
    if ($Method -eq 'GET') {
        $response = gh @arguments
    } else {
        if (!$Apply) { throw 'Audit cannot write to GitHub.' }
        $response = $Body | ConvertTo-Json -Compress -Depth 20 | gh @arguments --input -
    }
    if ($LASTEXITCODE -ne 0) { throw "GitHub rejected $Method $endpoint" }
    if ($response) { ($response -join "`n") | ConvertFrom-Json -AsHashtable -Depth 50 }
}

function Get-ManagedRuleset {
    $found = @()
    for ($page = 1; ; $page++) {
        $items = @(Invoke-RepositoryApi "/rulesets?includes_parents=false&per_page=100&page=$page")
        $found += @($items | Where-Object { $_.name -eq $rulesetName })
        if ($items.Count -lt 100) { break }
    }
    if ($found.Count -gt 1) { throw "Ambiguous ruleset name: $rulesetName" }
    if ($found.Count -eq 1) {
        $rule = Invoke-RepositoryApi "/rulesets/$($found[0].id)"
        if ($rule.source_type -ne 'Repository' -or $rule.source -ne $repository -or
            $rule.target -ne 'branch' -or $rule.name -cne $rulesetName -or !$rule.Contains('bypass_actors')) {
            throw 'Cannot verify ownership or bypass settings of the named ruleset. Check admin access.'
        }
        return $rule
    }
}

$pr = @{
    required_approving_review_count = 0
    dismiss_stale_reviews_on_push = $false
    require_code_owner_review = $false
    require_last_push_approval = $false
    required_review_thread_resolution = $true
}
$checks = @{
    strict_required_status_checks_policy = $true
    required_status_checks = @($contexts | ForEach-Object { @{ context = $_; integration_id = $actionsApp } })
}
$desired = @{
    name = $rulesetName
    target = 'branch'
    enforcement = 'active'
    bypass_actors = @()
    conditions = @{ ref_name = @{ include = @('refs/heads/main'); exclude = @() } }
    rules = @(
        @{ type = 'deletion' }
        @{ type = 'non_fast_forward' }
        @{ type = 'pull_request'; parameters = $pr }
        @{ type = 'required_status_checks'; parameters = $checks }
    )
}

function Test-ManagedRuleset($Current) {
    if (!$Current) { return $false }
    $byType = @{}
    foreach ($rule in $Current.rules) { $byType[$rule.type] = $rule }
    $refs = $Current.conditions.ref_name
    if ($refs.include.Count -ne 1 -or $refs.include[0] -cne 'refs/heads/main' -or $refs.exclude.Count -ne 0) {
        throw "The named ruleset has a different target. Review it before applying."
    }
    $status = $byType['required_status_checks'].parameters
    return $Current.enforcement -eq 'active' -and $Current.bypass_actors.Count -eq 0 -and
        $byType.Contains('deletion') -and $byType.Contains('non_fast_forward') -and
        $byType['pull_request'].parameters.required_review_thread_resolution -and
        $status.strict_required_status_checks_policy -and
        @($contexts | Where-Object {
            $name = $_
            !($status.required_status_checks | Where-Object { $_.context -ceq $name -and $_.integration_id -eq $actionsApp })
        }).Count -eq 0
}

function Merge-ManagedRules($Current) {
    # Keep any unrelated rules and stronger approval requirements on repair.
    $byType = @{}
    foreach ($rule in $Current.rules) {
        if ($rule.type -eq 'pull_request') {
            $rule.parameters.required_review_thread_resolution = $true
        }
        if ($rule.type -eq 'required_status_checks') {
            $rule.parameters.strict_required_status_checks_policy = $true
            $other = @($rule.parameters.required_status_checks | Where-Object { $_.context -cnotin $contexts })
            $rule.parameters.required_status_checks = $other + $checks.required_status_checks
        }
        $byType[$rule.type] = $rule
    }
    foreach ($rule in $desired.rules) {
        if (!$byType.Contains($rule.type)) { $byType[$rule.type] = $rule }
    }
    $desired.rules = @($byType.Values)
}

function Confirm-CheckSources {
    if (!$CheckSha) { throw 'Pass -CheckSha with the full SHA that passed both PR gates.' }
    $runs = @()
    for ($page = 1; ; $page++) {
        $batch = (Invoke-RepositoryApi "/commits/$CheckSha/check-runs?filter=latest&per_page=100&page=$page").check_runs
        $runs += $batch
        if ($batch.Count -lt 100) { break }
    }
    foreach ($name in $contexts) {
        $match = @($runs | Where-Object { $_.name -ceq $name -and $_.app.slug -eq 'github-actions' -and
            $_.app.id -eq $actionsApp -and $_.head_sha -eq $CheckSha })
        if ($match.Count -ne 1 -or $match[0].conclusion -ne 'success') {
            throw "Expected one successful GitHub Actions check named '$name' at $CheckSha. No settings changed."
        }
    }
}

$repo = Invoke-RepositoryApi ''
if ($repo.full_name -ne $repository -or $repo.visibility -ne 'public' -or $repo.default_branch -cne 'main' -or
    !$repo.permissions.admin -or $repo.archived) {
    throw 'Expected admin access to the public, active dotnetchris/Weightless repository with main as default.'
}
$actions = Invoke-RepositoryApi '/actions/permissions'
$codeql = Invoke-RepositoryApi '/code-scanning/default-setup'
$pages = if ($repo.has_pages) { Invoke-RepositoryApi '/pages' }
$current = Get-ManagedRuleset
$rulesDrift = !(Test-ManagedRuleset $current)
$blockers = @()
if (!$actions.enabled -or $actions.allowed_actions -eq 'local_only') {
    $blockers += 'Review Actions permissions. The workflows need GitHub-owned actions.'
} elseif ($actions.allowed_actions -ne 'all') {
    Write-Warning 'Check the Actions allowlist for all referenced actions, including Pages and attestations.'
}
if ($codeql.state -ne 'not-configured') {
    $blockers += 'Resolve the CodeQL default setup conflict before using the advanced workflow.'
}
if (!$repo.allow_merge_commit) { $blockers += 'Enable merge commits to retain the pinned corpus history.' }
if ($repo.has_pages -and $pages.build_type -ne 'workflow') {
    $blockers += 'Existing branch-based Pages site. Review and migrate it explicitly before applying.'
}
$changes = @()
if (!$repo.has_pages) { $changes += 'Enable GitHub Pages with workflow publishing' }
if ($rulesDrift) { $changes += "Reconcile '$rulesetName' on main (no bypass actors)" }
[pscustomobject]@{
    Repository = $repository
    Pages = $(if ($repo.has_pages) { $pages.build_type } else { 'disabled' })
    Actions = $(if ($actions.enabled) { $actions.allowed_actions } else { 'disabled' })
    CodeQLDefaultSetup = $codeql.state
    Ruleset = $(if ($rulesDrift) { 'drift' } else { 'ready' })
    Changes = $changes
    Blockers = $blockers
}
if (!$Apply) { return }
if ($blockers.Count) { throw ($blockers -join ' ') }
if (!$changes.Count) { return }
if ($rulesDrift) { Confirm-CheckSources }
if (!$PSCmdlet.ShouldProcess($repository, ($changes -join ', '))) { return }

if (!$repo.has_pages) {
    $null = Invoke-RepositoryApi '/pages' POST @{ build_type = 'workflow' }
    if ((Invoke-RepositoryApi '/pages').build_type -ne 'workflow') { throw 'Could not confirm Pages source. Re-audit.' }
}
if ($rulesDrift) {
    if ($current) {
        Merge-ManagedRules $current
        $null = Invoke-RepositoryApi "/rulesets/$($current.id)" PUT $desired
    } else {
        $null = Invoke-RepositoryApi '/rulesets' POST $desired
    }
    if (!(Test-ManagedRuleset (Get-ManagedRuleset))) { throw 'Could not confirm branch rules. Re-audit.' }
}
Write-Host 'Changes verified. Run -Audit again for the current settings.'
