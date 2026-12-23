param([string]$ReleasePath = (Join-Path $PSScriptRoot '..\..\release.ps1'))
$ErrorActionPreference = 'Stop'
# release.ps1 needs PowerShell 7, so Windows PowerShell hands these checks over to it.
if ($PSVersionTable.PSVersion.Major -lt 7) {
    & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -ReleasePath (Resolve-Path -LiteralPath $ReleasePath)
    if ($LASTEXITCODE -ne 0) { throw 'The package audit checks failed in PowerShell 7.' }
    return
}
$release = [Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath $ReleasePath), [ref]$null, [ref]$null)
$audit = $release.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Assert-NoVulnerablePackages' }, $false)
$used = @($release.EndBlock.Statements | Where-Object { $_.Extent.Text -eq 'Assert-NoVulnerablePackages' })
$build = @($release.EndBlock.Statements | Where-Object { $_.Extent.Text -match '^Step 4\b' })[0]
if (-not $audit -or $used.Count -ne 1 -or -not $build -or $used[0].Extent.StartOffset -gt $build.Extent.StartOffset) {
    throw 'release.ps1 no longer checks its packages with Assert-NoVulnerablePackages before it builds.'
}
. (Join-Path $PSScriptRoot '..\..\build\kit\ReleaseSteps.ps1')
. ([scriptblock]::Create($audit.Extent.Text))

$clean = '{"version":1,"parameters":"--vulnerable --include-transitive","sources":["https://api.nuget.org/v3/index.json"],"projects":[{"path":"KillerShell.csproj"}]}'
$project = '"path":"KillerShell.csproj"'
$vulnerable = $clean -replace $project, ($project + ',"frameworks":[{"framework":"net48","transitivePackages":[{"id":"Unsafe.Package","resolvedVersion":"1.0.0","vulnerabilities":[{"severity":"High","advisoryurl":"https://example.invalid/advisory"}]}]}]')
# Reason is what the check has to say. Without one the report has to pass.
$cases = @(
    @{ Name = 'clean'; Restore = 0; Scan = 0; Output = $clean },
    @{ Name = 'restore-failure'; Restore = 1; Scan = 0; Output = $clean; Reason = 'restore failed' },
    @{ Name = 'unsupported-command'; Restore = 0; Scan = 1; Output = 'Unrecognized option --format'; Reason = 'could not run' },
    @{ Name = 'failed-clean-text'; Restore = 0; Scan = 1; Output = $clean; Reason = 'could not run' },
    @{ Name = 'missing-sources'; Restore = 0; Scan = 0; Output = ($clean -replace '"sources":\[[^\]]+\],', ''); Reason = 'incomplete' },
    @{ Name = 'missing-transitive'; Restore = 0; Scan = 0; Output = ($clean -replace ' --include-transitive', ''); Reason = 'incomplete' },
    @{ Name = 'wrong-project'; Restore = 0; Scan = 0; Output = ($clean -replace 'KillerShell\.csproj', 'KillerShell.Cli.csproj'); Reason = 'wrong project' },
    @{ Name = 'warning'; Restore = 0; Scan = 0; Output = ($clean -replace $project, ($project + ',"logs":[{"level":"warning","message":"audit unavailable"}]')); Reason = 'something else too: logs' },
    @{ Name = 'problem'; Restore = 0; Scan = 0; Output = ($clean -replace '"sources":', '"problems":[{"text":"feed unavailable"}],"sources":'); Reason = 'something else too: problems' },
    @{ Name = 'feed-failure'; Restore = 0; Scan = 1; Output = 'error: feed unavailable'; Reason = 'could not run' },
    @{ Name = 'malformed-output'; Restore = 0; Scan = 0; Output = 'not an audit result'; Reason = 'no valid JSON' },
    @{ Name = 'incomplete-output'; Restore = 0; Scan = 0; Output = '{"version":1}'; Reason = 'incomplete' },
    @{ Name = 'vulnerable'; Restore = 0; Scan = 0; Output = $vulnerable; Reason = 'Vulnerable package Unsafe\.Package' },
    @{ Name = 'vulnerable-top-level'; Restore = 0; Scan = 0; Output = ($vulnerable -replace 'transitivePackages', 'topLevelPackages'); Reason = 'Vulnerable package Unsafe\.Package' }
)
foreach ($case in $cases) {
    $state = @{ ScanCalls = 0 }
    $reason = ''
    try {
        & {
            function Fail { param($Message) throw "AUDIT_REJECTED: $Message" }
            function dotnet {
                if ($args[0] -eq 'restore') { $global:LASTEXITCODE = $case.Restore; return }
                $state.ScanCalls++
                $global:LASTEXITCODE = $case.Scan
                $case.Output
            }
            Assert-NoVulnerablePackages 6> $null
        }
    } catch {
        if ($_.Exception.Message -notlike 'AUDIT_REJECTED:*') { throw }
        $reason = $_.Exception.Message
    }
    if ([bool]$reason -ne [bool]$case.Reason) { throw "$($case.Name): the package check gave the wrong verdict. $reason" }
    if ($case.Reason -and $reason -notmatch $case.Reason) { throw "$($case.Name): the package check stopped for another reason. $reason" }
    if ($state.ScanCalls -ne [int]($case.Restore -eq 0)) { throw "$($case.Name): the scan ran $($state.ScanCalls) times." }
    Write-Host "PASS $($case.Name)"
}
$global:LASTEXITCODE = 0
