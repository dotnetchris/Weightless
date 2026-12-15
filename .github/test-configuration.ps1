#requires -Version 7.4
# No credentials, network or external gh executable. Simulate the wire JSON, including
# the GH CLI stdin used for nested ruleset bodies.
$ErrorActionPreference = 'Stop'
$configure = Join-Path $PSScriptRoot 'configure-repository.ps1'
$sha = 'a' * 40
$fixtureRepo = @{
    full_name = 'dotnetchris/Weightless'; visibility = 'public'; default_branch = 'main'
    permissions = @{ admin = $true }; has_pages = $false; allow_merge_commit = $true
}
$api = @{
    writes = [Collections.Generic.List[string]]::new()
    actions = @{ enabled = $true; allowed_actions = 'all' }
    codeql = @{ state = 'not-configured' }
    checks = @('Weightless verification','Weightless CodeQL') | ForEach-Object {
        @{ name = $_; head_sha = $sha; conclusion = 'success'; app = @{ slug = 'github-actions'; id = 15368 } }
    }
}
function gh {
    if (($args[0..3] -join ' ') -ne 'api --hostname github.com --method' -or
        !$args[5].StartsWith('repos/dotnetchris/Weightless')) { throw "Unexpected gh invocation: $args" }
    $method = $args[4]
    $path = $args[5].Substring('repos/dotnetchris/Weightless'.Length)
    if ($method -ne 'GET') {
        if (($args[6..7] -join ' ') -ne '--input -') { throw 'Missing JSON stdin' }
        $body = ($input -join '') | ConvertFrom-Json -AsHashtable
        $api.writes.Add("$method $path")
    }
    switch -Exact ("$method $path") {
        'GET ' { $fixtureRepo | ConvertTo-Json -Compress }
        'GET /actions/permissions' { $api.actions | ConvertTo-Json -Compress }
        'GET /code-scanning/default-setup' { $api.codeql | ConvertTo-Json -Compress }
        'GET /pages' { $api.pages | ConvertTo-Json -Compress }
        'GET /rulesets?includes_parents=false&per_page=100&page=1' {
            $list = @(@{ id = 7; name = 'Unrelated' })
            if ($api.rule) { $list += $api.rule }
            ConvertTo-Json -InputObject $list -Depth 20 -Compress
        }
        'GET /rulesets/8' { $api.rule | ConvertTo-Json -Depth 20 -Compress }
        "GET /commits/$sha/check-runs?filter=latest&per_page=100&page=1" {
            @{ check_runs = $api.checks } | ConvertTo-Json -Depth 8 -Compress
        }
        'POST /pages' {
            $fixtureRepo.has_pages = $true
            $api.pages = $body
        }
        { $_ -in 'POST /rulesets','PUT /rulesets/8' } {
            $body.id = 8
            $body.source_type = 'Repository'
            $body.source = $fixtureRepo.full_name
            $api.rule = $body
        }
        default { throw "Unexpected mock request: $method $path" }
    }
}
function Assert-Condition([bool] $Condition, [string] $Label) {
    if (!$Condition) { throw "Test failed: $Label" }
    Write-Host "PASS $Label"
}
function Assert-Blocked([string] $Pattern) {
    $count = $api.writes.Count
    $reason = ''
    try { $null = & $configure -Apply -CheckSha $sha } catch { $reason = $_.Exception.Message }
    Assert-Condition ($reason -match $Pattern -and $count -eq $api.writes.Count) "No writes on $Pattern"
}

$LASTEXITCODE = 0
$originalPath = $env:PATH
try {
    $env:PATH = '' # Fail closed even if the CLI shim is accidentally removed.
    $audit = & $configure
    Assert-Condition ($audit.Changes.Count -eq 2 -and !$api.writes.Count) 'Audit is the default and read-only'
    $null = & $configure -Apply -CheckSha $sha -WhatIf
    Assert-Condition (!$api.writes.Count) 'WhatIf stays read-only'
    $fixtureRepo.permissions.admin = $false
    Assert-Blocked 'admin access'
    $fixtureRepo.permissions.admin = $true
    $api.actions.allowed_actions = 'local_only'
    Assert-Blocked 'Actions permissions'
    $api.actions.allowed_actions = 'all'
    $api.codeql.state = 'configured'
    Assert-Blocked 'CodeQL default setup'
    $api.codeql.state = 'not-configured'
    $api.checks[0].conclusion = 'failure'
    Assert-Blocked 'successful GitHub Actions'
    $api.checks[0].conclusion = 'success'
    $api.checks[1].app.id = 99
    Assert-Blocked 'successful GitHub Actions'
    $api.checks[1].app.id = 15368
    $api.checks[1].head_sha = 'b' * 40
    Assert-Blocked 'successful GitHub Actions'
    $api.checks[1].head_sha = $sha
    $null = & $configure -Apply -CheckSha $sha
    Assert-Condition (($api.writes -join ',') -eq 'POST /pages,POST /rulesets') 'Create only the desired resources'
    Assert-Condition ($api.pages.build_type -eq 'workflow' -and $api.rule.rules.Count -eq 4 -and
        $api.rule.conditions.ref_name.include[0] -eq 'refs/heads/main') 'Pages uses Actions and the rules protect main'
    $audit = & $configure -Audit
    $null = & $configure -Apply
    Assert-Condition (!$audit.Changes.Count -and !$audit.Blockers.Count -and $api.writes.Count -eq 2) 'Idempotent re-apply'
    $api.pages.build_type = 'legacy'
    Assert-Blocked 'branch-based Pages'
    $api.pages.build_type = 'workflow'
    $api.rule.conditions.ref_name.include = @('refs/heads/another-branch')
    Assert-Blocked 'different target'
    $api.rule.conditions.ref_name.include = @('refs/heads/main')
    $api.rule.rules += @{ type = 'required_signatures' }
    $api.rule.rules[2].parameters.required_approving_review_count = 2
    $api.rule.rules[3].parameters.required_status_checks += @{ context = 'External tests' }
    $api.rule.enforcement = 'disabled'
    $null = & $configure -Apply -CheckSha $sha
    Assert-Condition ($api.writes.Count -eq 3 -and $api.writes[2] -eq 'PUT /rulesets/8' -and
        $api.rule.enforcement -eq 'active' -and $api.rule.rules.type -contains 'required_signatures' -and
        ($api.rule.rules | Where-Object type -eq 'pull_request').parameters.required_approving_review_count -eq 2 -and
        ($api.rule.rules | Where-Object type -eq 'required_status_checks').parameters.required_status_checks.context -contains 'External tests'
    ) 'Repair retains stricter approvals, extra checks and independent rules'
}
finally { $env:PATH = $originalPath }
