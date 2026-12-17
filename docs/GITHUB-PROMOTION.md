# Promote Weightless to GitHub Pages

Use PowerShell 7.4 or later from the repository root. The example targets `dotnetchris/Weightless` on GitHub.com. **Keep the original commits.** The corpus checks read Git objects at `621914a2b0f8060546b2f2ca3e133debf56214a4` and `f9a46e728410d55c018e0fdd41c68883685b0de0`. Use a full clone and a merge commit for this first PR. Squashing or rebasing it can leave a fresh clone without the required history.

## What runs

| Event | Work | Publication |
| --- | --- | --- |
| PR or merge group | [Verification](../.github/workflows/verify.yml) and [CodeQL](../.github/workflows/codeql.yml) | None |
| Push to upstream `main`, including a merged PR | Run both workflows against that commit, then [stage and attest](../.github/workflows/experiment-pages.yml) | Deploy the two verified editions to Pages |
| Manual run of the Pages workflow on upstream `main` | Same checks and release path | Redeploy |
| Monday 05:23 UTC or manual CodeQL run | Analyze C#, JavaScript/TypeScript and GitHub Actions | None |

Verification runs the Release build, core suite and 12 wire comparisons, lab routes 0006–0014 and 0017, exact Product Settlement and arithmetic evidence comparisons, milestone accounting, and the recovery and publication checks. Browser tests cover Chromium and Firefox offline and over loopback. Windows checks the original pilot and loads both editions in WebView2. A refuted hypothesis passes when its counterexample is reproduced. The CodeQL gate requires successful analyses. Review alerts separately. A successful analysis does not mean zero findings.

The release uses the retained files at the triggering commit. The checks rebuild and compare both the historical editions and the current 0001–0017 collection. A new experiment appears online once its edition has been updated, reviewed and deployed. The build uses the retained plans. Keep earlier editions as controls, update the corresponding staging and verification paths, and review embedded files for redistribution rights and secrets. [Publication guide](EXPERIMENT-PUBLICATION.md) · [Collection verification](../experiments/0016-PortableArtifacts/evidence-v3/report.md)

## 1. Local checks and read-only audit

The offline configuration test shadows `gh` with a fake API. The replay needs Git history and the .NET 10 SDK. The default audit below **reads GitHub**. It requires an authenticated repository administrator. The configuration script always targets the upstream repository, even when run from a fork.

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = 'dotnetchris/Weightless'
$branch = 'codex/experiment-artifact-handoff'
git status --short --branch
git remote get-url origin
git merge-base --is-ancestor 621914a2b0f8060546b2f2ca3e133debf56214a4 HEAD
./.github/test-configuration.ps1
./.github/verify.ps1
gh auth status --hostname github.com
./.github/configure-repository.ps1 -Audit | Format-List
```

Confirm the branch and `origin` before pushing. Keep the private attachment and local outputs untracked. The CLI account needs repository contents, workflow push and PR permissions, Actions and check reads, code scanning configuration access, and administration and Pages write access for setup. For a classic GitHub CLI login missing workflow scope, use `gh auth refresh -h github.com -s repo,workflow`. Never place an admin token in CI.

Resolve blockers before continuing. These conditional changes are **operator actions**. Run only the applicable command after reviewing the existing policy.

- **CodeQL default setup** conflicts with this advanced workflow. Coordinate the switch before opening the PR. Use `gh api --method PATCH "repos/$repo/code-scanning/default-setup" -f state=not-configured` if currently configured. Wait for the audit to report `not-configured`. Confirm advanced scans upload successfully after the change.
- **Actions disabled or restricted** requires an administrator to permit Actions and the referenced GitHub-owned actions. Review `gh api "repos/$repo/actions/permissions"`. If disabled, `gh api --method PUT "repos/$repo/actions/permissions" -F enabled=true` enables Actions. Keep existing allowlists where possible. Check that repository or organization policies permit the workflow token permissions shown in YAML.
- **Merge commits disabled** can be addressed with `gh api --method PATCH "repos/$repo" -F allow_merge_commit=true`. Check existing rules separately for mandatory linear history, review requirements and merge queues. Resolve conflicts with the owner before proceeding.
- **An existing Pages site** will be replaced on deployment. Review its content and custom domain before proceeding. The script refuses to take over branch publishing. To migrate intentionally use `gh api --method PUT "repos/$repo/pages" -f build_type=workflow`. Review the `github-pages` environment for deployment branch restrictions or required approvals. Permit `main` and keep existing approval policies unless explicitly changed.

## 2. Publish the branch and let the checks run

These commands start the remote rollout. Review the staged changes and embedded archives first. If the PR is already open, reuse it.

```powershell
git push -u origin $branch
gh pr create --repo $repo --base main --head $branch --title 'Verify and publish portable Weightless experiments' --body 'Preserve the pinned corpus commits by merging with a merge commit. See docs/GITHUB-PROMOTION.md for checks and release behavior.'
$pr = gh pr view $branch --repo $repo --json number --jq .number
gh pr checks $pr --repo $repo --watch
$head = gh pr view $pr --repo $repo --json headRefOid --jq .headRefOid
```

Wait for GitHub to register checks before using `--watch`. Approve a first-time contributor run if GitHub requires it. Inspect the diff, the two aggregate checks **Weightless verification** and **Weightless CodeQL**, and any security alerts. If the base advanced, merge the latest `origin/main` into the branch, push, wait for checks again and refresh `$head`.

## 3. Enable the repository settings before the first merge

```powershell
./.github/configure-repository.ps1 -Apply -CheckSha $head -WhatIf
./.github/configure-repository.ps1 -Apply -CheckSha $head
./.github/configure-repository.ps1 -Audit | Format-List
```

The [configuration script](../.github/configure-repository.ps1) creates workflow-backed Pages and manages one repository ruleset named **Weightless main verification**. Before creating or repairing rules it requires two successful check runs from the GitHub Actions app on the supplied commit. It blocks deletion and force pushes to `main`, requires a PR, resolved conversations and an up-to-date branch with both checks. New rules require zero additional human approvals so a solo owner can merge. The managed ruleset has no bypass actors. Repair clears its bypass list and preserves additional checks, stricter review settings and unrelated rules. Other rulesets and classic branch protections remain in effect.

Expect `Pages = workflow`, `Ruleset = ready` and empty Changes and Blockers. The script reads back changes. The API operations are separate, so after an interrupted apply, audit and rerun. A matching configuration needs no writes. If the named checks are missing, inspect `gh api "repos/$repo/commits/$head/check-runs" --jq '.check_runs[] | [.name,.app.slug,.conclusion,.head_sha]'`. Resolve the cause before enforcing rules. If a future PR renames a required job, keep the old check until the replacement passes and the rules have migrated.

## 4. Merge and watch the deployment

```powershell
gh pr merge $pr --repo $repo --merge --match-head-commit $head
$merge = gh pr view $pr --repo $repo --json mergeCommit --jq .mergeCommit.oid
gh run list --repo $repo --workflow experiment-pages.yml --commit $merge
```

Once the push run appears, watch that specific run. A protected environment may require approval.

```powershell
$run = gh run list --repo $repo --workflow experiment-pages.yml --commit $merge --event push --json databaseId --jq '.[0].databaseId'
gh run watch $run --repo $repo --exit-status
$site = gh api "repos/$repo/pages" --jq .html_url
$site
```

If a job fails, inspect `gh run view $run --repo $repo --log-failed`. Resolve settings failures and rerun, or submit a corrective PR for code failures. To republish the current main commit use `gh workflow run experiment-pages.yml --repo $repo --ref main`. For a content rollback, restore the prior reviewed pair and matching tests through a PR. The last successful deployment remains available if verification fails.

## 5. Verify what readers receive

Open the reported URL, its `#experiment-0013` and `#experiment-0017` fragments, and `initial-experiments.html`. Check the history difference in the append-delta control and the ordered versus regrouped returns at 5. Save both hosted files to a new directory and verify the actual served bytes against the merge and signing workflow. Use the commit from the deployed run if a newer merge has since deployed.

```powershell
$download = New-Item -ItemType Directory -Path "artifacts/site-$merge"
foreach ($name in 'index.html','initial-experiments.html') {
    $file = Join-Path $download.FullName $name
    Invoke-WebRequest -Uri "$($site.TrimEnd('/'))/$name" -OutFile $file
    dotnet run -c Release --project src/Weightless.Publish -- verify $file --json
    gh attestation verify $file --repo $repo --signer-workflow "$repo/.github/workflows/experiment-pages.yml" --source-ref refs/heads/main --source-digest $merge
}
```

The [attestations](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) identify the release workflow and commit for those bytes. The publication records the historical experiment revision separately. Once the URL is confirmed, link the live site from the README in a follow-up PR. No checkout or local tool is required for ordinary browser viewing.
