# Writes the tiny versions of Trash Polka's ink from brand\tp-tiny.json into landing-paper.css, so they are there with the first
# paint. They stand between two comments, and nothing else in the file is touched. -Check only says whether they are current.
# The other sites get the file from here with Sync-KitFile.py --landing.
param([switch]$Check)

$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot 'landing-paper.css'
$tiny = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'brand\tp-tiny.json') -Raw | ConvertFrom-Json
$accents = [ordered]@{ red = '#D7263D'; orange = '#EE7B22'; yellow = '#EED500'; green = '#7A9A3A'; teal = '#1E9A96'; blue = '#3A6FD0'; purple = '#8A4CC2'; magenta = '#E4588E' }

$rules = foreach ($name in $accents.Keys) {
    # Red is the one before anything is picked.
    $where = if ($name -eq 'red') { 'html[data-theme="trashpolka"]' } else { "html[data-theme=""trashpolka""][style*=""$($accents[$name])"" i]" }
    foreach ($piece in 'page', 'chrome', 'card') { if (!$tiny.$piece.$name) { throw "tp-tiny.json has no $piece for $name" } }
    "$where { --tp-page: url(""$($tiny.page.$name)""); --tp-chrome: url(""$($tiny.chrome.$name)""); --tp-card: url(""$($tiny.card.$name)""); }"
}

$text = [IO.File]::ReadAllText($file)
$block = [regex]'(?s)(/\* tiny ink, from generate-trash-polka\.ps1 \*/\r?\n).*?(/\* end of the tiny ink \*/)'
if (!$block.IsMatch($text)) { throw 'landing-paper.css has no place for the tiny ink.' }
$new = $block.Replace($text, { param($m) $m.Groups[1].Value + (($rules -join "`n") + "`n") + $m.Groups[2].Value }, 1)

if ($Check) {
    if ($new -cne $text) { throw 'The tiny ink in landing-paper.css is out of date. Run generate-trash-polka.ps1.' }
    'The tiny ink is current.'
    return
}
[IO.File]::WriteAllText($file, $new, (New-Object Text.UTF8Encoding($false)))
"Wrote the tiny ink of $($accents.Count) accents."
