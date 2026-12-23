param([string]$ReleasePath = (Join-Path $PSScriptRoot '..\..\release.ps1'))
$ErrorActionPreference = 'Stop'
# release.ps1 needs PowerShell 7, so Windows PowerShell hands these checks over to it.
if ($PSVersionTable.PSVersion.Major -lt 7) {
    & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -ReleasePath (Resolve-Path -LiteralPath $ReleasePath)
    if ($LASTEXITCODE -ne 0) { throw 'The release Git checks failed in PowerShell 7.' }
    return
}
# Runs release.ps1's own lines that commit the release facts, look at the source again and push. The shared steps behind
# them are real, and so is Git, except that nothing is pushed.
$release = [Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath $ReleasePath), [ref]$null, [ref]$null)
$guard = $release.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Assert-ReleaseSource' }, $false)
$facts = @($release.EndBlock.Statements | Where-Object { $_.Extent.Text -match '^\$(commit = Save-ReleaseFacts|factFiles =)' })
$push = @($release.EndBlock.Statements | Where-Object { $_.Extent.Text -match '^(Assert-ReleaseSource|Publish-Commits)\b' })
if (-not $guard -or $facts.Count -ne 2 -or $push.Count -ne 2 -or $push[0].Extent.Text -ne 'Assert-ReleaseSource' -or $push[0].Extent.StartOffset -lt $facts[1].Extent.StartOffset) {
    throw 'release.ps1 no longer commits its facts, looks at the source again and pushes in that order.'
}
. (Join-Path $PSScriptRoot '..\..\build\kit\ReleaseSteps.ps1')
. ([scriptblock]::Create($guard.Extent.Text))
$publication = (@($facts) + @($push) | ForEach-Object { $_.Extent.Text }) -join "`n"

$gitExe = (Get-Command git.exe).Source
# Reason is what the release has to say. Without one it has to push.
$cases = @(
    @{ Name = 'rejected-commit'; Reason = 'Could not commit' },
    @{ Name = 'stage-failure'; Reason = 'Could not stage' },
    @{ Name = 'tag-failure'; Reason = 'Could not create the tag' },
    @{ Name = 'concurrent-source'; Reason = 'files changed during the release:\s+\?\? concurrent\.cs' },
    @{ Name = 'concurrent-staged-source'; Reason = 'files changed during the release:\s+A  concurrent\.cs' },
    @{ Name = 'concurrent-commit'; Reason = 'on top of another commit' },
    @{ Name = 'source-in-the-facts'; Reason = 'holds other files too: hook\.cs' },
    @{ Name = 'success' },
    @{ Name = 'push-failure'; Reason = 'GitHub did not take the push' }
)
foreach ($case in $cases) {
    $fault = $case.Name    # Not $name: the shared steps have a parameter called that, and git below would see theirs.
    $root = Join-Path ([IO.Path]::GetTempPath()) ('ks-release-git-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($root) | Out-Null
    $state = @{ Pushes = 0; Tags = 0; Reason = '' }
    Push-Location $root
    try {
        & $gitExe init --quiet
        & $gitExe config user.name 'Steve the Killer'
        & $gitExe config user.email 'steve@thekiller.net'
        [IO.File]::WriteAllText((Join-Path $root 'README.md'), 'old metadata')
        [IO.Directory]::CreateDirectory((Join-Path $root 'shell-landing')) | Out-Null
        [IO.File]::WriteAllText((Join-Path $root 'shell-landing\index.html'), 'old page')
        & $gitExe add .
        & $gitExe commit --quiet -m 'fixture baseline'
        if ($LASTEXITCODE) { throw 'Cannot prepare disposable Git fixture.' }
        if ($fault -eq 'concurrent-source') { [IO.File]::WriteAllText((Join-Path $root 'concurrent.cs'), 'unreviewed source') }
        if ($fault -eq 'concurrent-staged-source') {
            [IO.File]::WriteAllText((Join-Path $root 'concurrent.cs'), 'unreviewed staged source')
            & $gitExe add concurrent.cs
        }
        if ($fault -eq 'rejected-commit') {
            [IO.File]::WriteAllText((Join-Path $root '.git\hooks\pre-commit'), "#!/bin/sh`nexit 1`n")
        }
        & {
            $DryRun = $false
            $Version = '1.4.1'
            $repo = [pscustomobject]@{ Branch = 'main'; Commit = (& $gitExe rev-parse HEAD).Trim() }
            $pages = [ordered]@{ 'README.md' = 'release metadata'; 'shell-landing/index.html' = 'old page' }
            function Fail { param($Message) throw "GIT_REJECTED: $Message" }
            function git {
                if ($args[0] -eq 'tag' -and $args[1] -eq '-a') { $state.Tags++ }
                if (($fault -eq 'stage-failure' -and $args[0] -eq 'add') -or
                    ($fault -eq 'tag-failure' -and $args[0] -eq 'tag')) { $global:LASTEXITCODE = 1; return }
                if ($args[0] -eq 'push') { $state.Pushes++; $global:LASTEXITCODE = $(if ($fault -eq 'push-failure') { 1 } else { 0 }); return }
                if ($args[0] -eq 'ls-remote') { $global:LASTEXITCODE = 0; return }
                & $gitExe @args
                if ($args[0] -ne 'commit' -or $LASTEXITCODE) { return }
                # Another thread commits right behind the release facts, or its file ends up inside them.
                if ($fault -eq 'concurrent-commit') { & $gitExe commit --quiet --allow-empty -m 'someone else' }
                if ($fault -eq 'source-in-the-facts') {
                    [IO.File]::WriteAllText((Join-Path $root 'hook.cs'), 'unreviewed source')
                    & $gitExe add hook.cs
                    & $gitExe commit --quiet --amend --no-edit
                }
            }
            try { & ([scriptblock]::Create($publication)) 6> $null }
            catch {
                if ($_.Exception.Message -notlike 'GIT_REJECTED:*') { throw }
                $state.Reason = $_.Exception.Message
            }
        }
        if ([bool]$state.Reason -ne [bool]$case.Reason) { throw "${fault}: the release gave the wrong verdict. $($state.Reason)" }
        if ($case.Reason -and $state.Reason -notmatch $case.Reason) { throw "${fault}: the release stopped for another reason. $($state.Reason)" }
        $expectedPushes = $(if ($fault -in 'success', 'push-failure') { 1 } else { 0 })
        if ($state.Pushes -ne $expectedPushes) { throw "${fault}: $($state.Pushes) pushes instead of $expectedPushes." }
        if ($fault -eq 'tag-failure' -and $state.Tags -ne 1) { throw 'The tag failure fixture did not reach tag creation.' }
        if ($fault -eq 'success' -and (& $gitExe rev-parse 'v1.4.1^{commit}') -ne (& $gitExe rev-parse HEAD)) { throw 'The tag is not on the commit with the release facts.' }
        Write-Host "PASS $fault"
    } finally {
        Pop-Location
        $owned = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        if (-not [IO.Path]::GetFullPath($root).StartsWith($owned, [StringComparison]::OrdinalIgnoreCase)) { throw 'Fixture escaped its temporary root.' }
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
$global:LASTEXITCODE = 0
