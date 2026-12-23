param([string]$ReleasePath = (Join-Path $PSScriptRoot '..\..\release.ps1'))
$ErrorActionPreference = 'Stop'
# release.ps1 needs PowerShell 7, so Windows PowerShell hands these checks over to it.
if ($PSVersionTable.PSVersion.Major -lt 7) {
    & pwsh -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -ReleasePath (Resolve-Path -LiteralPath $ReleasePath)
    if ($LASTEXITCODE -ne 0) { throw 'The release safety checks failed in PowerShell 7.' }
    return
}
# Fixed values replace everything between the options and the first line that writes a page. The parameters, the helper
# functions, the option check and every publishing step are release.ps1's own, with the real shared steps behind them.
$release = [Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath $ReleasePath), [ref]$null, [ref]$null)
$statements = $release.EndBlock.Statements
$preparation = @($statements | Where-Object { $_.Extent.Text -match '^\$csproj = ' })[0]
$publication = @($statements | Where-Object { $_.Extent.Text -match '^if \(-not \$DryRun\) \{ Assert-PublishableArtifact \}' })[0]
$options = @($statements | Where-Object { $_.Extent.Text -match '^Assert-ReleaseOptions\b' })[0]
if (-not $preparation -or -not $publication -or -not $options -or $options.Extent.StartOffset -gt $preparation.Extent.StartOffset) { throw 'Release fixture boundaries changed.' }
$source = $release.Extent.Text
$fixture = @'
$Version = '1.4.1'
$Tag = 'v1.4.1'
$repo = [pscustomobject]@{ Branch = 'main'; Commit = 'BASE000' }
$exe = Join-Path $PSScriptRoot 'fixture.exe'
$exeHash = 'ABC123'
$assets = @($exe)
$notesFile = 'fixture-notes.md'
$pages = [ordered]@{ 'README.md' = 'release metadata' }
$storeScript = Join-Path $PSScriptRoot 'store.ps1'
$storeArgs = @{ ProductId = 'FIXTURE'; PackageUrl = 'https://example.invalid/fixture.exe' }
'@
$scriptText = $source.Substring(0, $preparation.Extent.StartOffset) + $fixture + "`n" + $source.Substring($publication.Extent.StartOffset)
# Everything a release would call only writes its name down. Change names the call after which the exe is no longer valid.
$driver = @'
param([string[]]$Switches, [string]$ChocoApiKey, [string]$Change)
$global:changed = $Change -eq 'at once'
$global:committed = $false
function Write-Call([string]$Call) {
    Add-Content -LiteralPath (Join-Path $PSScriptRoot 'calls.txt') $Call
    if ($Change -and $Call.StartsWith($Change)) { $global:changed = $true }
    $global:LASTEXITCODE = 0
}
function Get-AuthenticodeSignature { [pscustomobject]@{ Status = $(if ($global:changed) { 'NotSigned' } else { 'Valid' }) } }
function Get-FileHash { [pscustomobject]@{ Hash = 'ABC123' } }
function git {
    $global:LASTEXITCODE = 0
    switch ($args[0]) {
        'rev-parse' { if ($args[1] -like '*^') { 'BASE000' } elseif ($global:committed) { 'FACTS00' } else { 'BASE000' } }
        'diff' { 'README.md' }
        'commit' { $global:committed = $true }
        { $_ -in 'tag', 'push' } { Write-Call "git $_" }
    }
}
function gh { Write-Call "gh $($args[0]) $($args[1])" }
function choco { Write-Call 'choco' }
$options = @{}
foreach ($name in $Switches) { $options[$name] = $true }
if ($ChocoApiKey) { $options.ChocoApiKey = $ChocoApiKey }
& (Join-Path $PSScriptRoot 'fixture.ps1') @options
exit ($? ? 0 : 1)
'@
$store = "param(`$ProductId, `$PackageUrl)`nWrite-Call 'store'"
$cases = @(
    @{ Name = 'unsigned'; Switches = 'SkipSign'; Expected = 1; Calls = ''; Says = '-SkipSign needs -DryRun' },
    @{ Name = 'dry'; Switches = 'DryRun'; Expected = 0; Calls = ''; Says = 'Rehearsal finished' },
    @{ Name = 'unsigned-dry'; Switches = 'SkipSign,DryRun,Choco'; Expected = 0; Calls = ''; Says = 'Rehearsal finished' },
    @{ Name = 'invalid-signature'; Expected = 1; Calls = ''; Change = 'at once'; Says = 'no valid trusted signature' },
    @{ Name = 'signed'; Switches = 'Choco'; ChocoApiKey = 'fixture'; Expected = 0; Calls = 'git tag, git push, gh release create, gh workflow run, store'; Says = '(?s)chocolatey-release\.yml again with the tag v1\.4\.1.*API key given here is not used' },
    @{ Name = 'changed-after-push'; Expected = 1; Calls = 'git tag, git push'; Change = 'git push'; Says = 'no valid trusted signature' },
    @{ Name = 'changed-after-release'; Expected = 1; Calls = 'git tag, git push, gh release create'; Change = 'gh release'; Says = 'no valid trusted signature' }
)
foreach ($case in $cases) {
    $root = Join-Path ([IO.Path]::GetTempPath()) ('ks-release-safety-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory((Join-Path $root 'build\kit')) | Out-Null
    try {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\..\build\kit\ReleaseSteps.ps1') -Destination (Join-Path $root 'build\kit')
        foreach ($file in @{ 'fixture.ps1' = $scriptText; 'driver.ps1' = $driver; 'store.ps1' = $store; 'fixture.exe' = 'fixture'; 'README.md' = 'old metadata' }.GetEnumerator()) {
            [IO.File]::WriteAllText((Join-Path $root $file.Key), $file.Value)
        }
        $command = "& '$root\driver.ps1' -Switches @($(($case.Switches -split ',' | Where-Object { $_ } | ForEach-Object { "'$_'" }) -join ', ')) -ChocoApiKey '$($case.ChocoApiKey)' -Change '$($case.Change)'; exit `$LASTEXITCODE"
        $output = & pwsh -NoProfile -NonInteractive -Command $command 2>&1 | Out-String
        $exit = $LASTEXITCODE
        if ($exit -ne $case.Expected) { throw "$($case.Name): expected exit $($case.Expected), got $exit`n$output" }
        if ($output -notmatch $case.Says) { throw "$($case.Name): the release never said '$($case.Says)'`n$output" }
        $log = Join-Path $root 'calls.txt'
        $calls = $(if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log }) -join ', '
        if ($calls -cne $case.Calls) { throw "$($case.Name): expected these publication calls: $($case.Calls)`ngot: $calls" }
        Write-Host "PASS $($case.Name): $(@($calls -split ', ' | Where-Object { $_ }).Count) publication calls"
    }
    finally { Remove-Item -LiteralPath $root -Recurse -Force }
}
$global:LASTEXITCODE = 0
