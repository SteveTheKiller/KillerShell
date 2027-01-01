param([Parameter(Mandatory = $true)][string]$AssemblyPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$assembly = [Reflection.Assembly]::LoadFrom($AssemblyPath)
[Windows.Application].GetField('_resourceAssembly', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $assembly)
# A plain Application with App.xaml's dictionaries, not KillerShell.App: App queues OnStartup,
# which builds and shows a real main window and reads and writes the user's saved settings.
$app = New-Object System.Windows.Application
$appXaml = [xml](Get-Content -Raw (Join-Path $PSScriptRoot '..\..\App.xaml'))
$appNs = New-Object System.Xml.XmlNamespaceManager($appXaml.NameTable)
$appNs.AddNamespace('p', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
$appResources = New-Object System.Windows.ResourceDictionary
foreach ($source in $appXaml.SelectNodes('//p:ResourceDictionary.MergedDictionaries/p:ResourceDictionary/@Source', $appNs)) {
    $appResources.MergedDictionaries.Add([Windows.Application]::LoadComponent([Uri]::new('/KillerShell;component/' + $source.Value, [UriKind]::Relative)))
}
$app.Resources = $appResources
$app.ShutdownMode = [Windows.ShutdownMode]::OnExplicitShutdown
$manager = $assembly.GetType('KillerShell.Services.ThemeManager')
$themeType = $assembly.GetType('KillerShell.Services.Theme')
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
$manager.GetMethod('LoadDict', $static).Invoke($null, @([Enum]::Parse($themeType, 'Delirium'), [Enum]::Parse($assembly.GetType('KillerShell.Services.Accent'), 'Teal'))) | Out-Null
foreach ($pair in @(@('ListPaneBrush', '#FF303638'), @('TerminalBackgroundBrush', '#FF303638'), @('MenuBackgroundBrush', '#FF171C1D'), @('TabActiveBrush', '#FF171C1D'))) {
    if ($app.FindResource($pair[0]).Color.ToString() -ne $pair[1]) { throw "Delirium's teal surface changed: $($pair[0])" }
}
$type = $assembly.GetType('KillerShell.Shell.MainWindow')
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$type.GetProperty('DemoMode', $static).SetValue($null, $true, $null)
$window = [Activator]::CreateInstance($type)
$root = $window.Content
function Field($name) { $type.GetField($name, $flags).GetValue($window) }
function Set-Field($name, $value) { $type.GetField($name, $flags).SetValue($window, $value) }
function Call($name, $values = @()) { $type.GetMethod($name, $flags).Invoke($window, $values) }
function Check($condition, $message) { if (-not $condition) { throw $message } }
function Layout($width, [bool]$drain = $true) {
    $root.Measure([Windows.Size]::new($width, 640))
    $root.Arrange([Windows.Rect]::new(0, 0, $width, 640))
    $root.UpdateLayout()
    if ($drain) {
        $root.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::ApplicationIdle)
        $root.UpdateLayout()
    }
}
$tiles = Field 'PaneHost'
$treeType = $tiles.GetType().GetProperty('Tree', $flags).PropertyType
function Set-Panes($first, $second = $null, $side = 'Right') {
    $tree = [Activator]::CreateInstance($treeType, $flags, $null, [object[]]@($first), $null)
    if ($second) {
        $place = [Enum]::Parse($assembly.GetType('KillerShell.Services.PaneSide'), $side)
        $treeType.GetMethod('Split', $flags).Invoke($tree, [object[]]@($first, $place, $second)) | Out-Null
    }
    $tiles.GetType().GetMethod('Show', $flags).Invoke($tiles, [object[]]@($tree)) | Out-Null
    Call 'TilesChanged' | Out-Null
}
function Set-Dual($dual, $columns = $true) {
    if ($dual) { Set-Panes (Field 'LeftPane') (Field 'RightPane') $(if ($columns) { 'Right' } else { 'Bottom' }) }
    else { Set-Panes (Field 'LeftPane') }
}
# Takes the divider as far as it goes: to the left pane's minimum, or to the right pane's.
function Push-Divider($toLeft) {
    $divider = $tiles.GetType().GetProperty('Dividers', $flags).GetValue($tiles, $null)[0]
    $distance = [double]$(if ($toLeft) { -8000 } else { 8000 })
    $tiles.GetType().GetMethod('Move', $flags).Invoke($tiles, [object[]]@($divider, $distance, [double]0)) | Out-Null
}
function Check-Bounds {
    $pane = Field 'RightPane'
    $right = $pane.TranslatePoint([Windows.Point]::new($pane.ActualWidth, 0), $root).X
    $margin = (Field 'RootGrid').Margin.Right + (Field 'WindowFrame').BorderThickness.Right
    Check ($right -le $root.ActualWidth - $margin + 1) "Pane B escaped the viewport: $right"
    Check ((Field 'LeftPane').ActualWidth -ge 299) 'Pane A lost its minimum'
    Check ($pane.ActualWidth -ge 299) 'Pane B lost its minimum'
}
Set-Dual $true
foreach ($scale in @(0.7, 1.0, 1.5, 2.5)) {
    Call 'ApplyAppScale' @([double]$scale, $false)
    foreach ($tree in @(0, 240, 420)) {
        (Field 'TreeCol').MinWidth = 0
        (Field 'TreeCol').Width = [Windows.GridLength]::new($tree)
        (Field 'TreeGapCol').Width = [Windows.GridLength]::new($(if ($tree -eq 0) { 0 } else { 6 }))
        foreach ($search in @(0, 265)) {
            (Field 'SearchCol').MinWidth = 0
            (Field 'SearchCol').Width = [Windows.GridLength]::new($search)
            foreach ($toLeft in @($true, $false)) {
                Layout 4000
                Push-Divider $toLeft
                Layout $window.MinWidth
                Check-Bounds
            }
        }
    }
}
Call 'ApplyAppScale' @([double]1.5, $false)
(Field 'PaneHost').Margin = [Windows.Thickness]::new(7, 0, 11, 0)
(Field 'RootGrid').Margin = [Windows.Thickness]::new(5, 0, 9, 0)
(Field 'WindowFrame').BorderThickness = [Windows.Thickness]::new(2, 0, 3, 0)
Layout 4000
Layout $window.MinWidth
Check-Bounds
Check ([Math]::Abs((Field 'PaneHost').ActualWidth - 608) -le 1) 'Frame or host margins were counted twice'
(Field 'PaneHost').Margin = [Windows.Thickness]::new(0)
(Field 'RootGrid').Margin = [Windows.Thickness]::new(0)
(Field 'WindowFrame').BorderThickness = [Windows.Thickness]::new(0)
Call 'ApplyAppScale' @([double]1.0, $false)
(Field 'TreeCol').Width = [Windows.GridLength]::new(0)
(Field 'TreeGapCol').Width = [Windows.GridLength]::new(0)
(Field 'SearchCol').Width = [Windows.GridLength]::new(0)
Set-Dual $true $false
Layout 1000
Check ($window.MinWidth -eq 600) 'Stacked mode retained the side-by-side minimum'
Set-Dual $true
Layout 900 $false
Set-Dual $false
Layout 1000
Check ($window.MinWidth -eq 600) 'A queued resize changed the single-pane minimum'
Set-Dual $true
foreach ($toLeft in @($true, $false)) {
    Layout 1200
    Push-Divider $toLeft
    Layout 1200
    Check-Bounds
    Layout 1000
    Check-Bounds
}
Set-Dual $true
Layout 1000
foreach ($side in @('RightPane', 'LeftPane')) {
    Call 'FocusPane' @((Field $side))
    foreach ($name in @('LeftPane', 'RightPane')) {
        $pane = Field $name
        $frame = $pane.GetType().GetField('ResultsPane', $flags).GetValue($pane)
        $lit = [object]::ReferenceEquals($frame.BorderBrush, $pane.FindResource('TabActiveRingBrush'))
        Check ($lit -eq ($name -eq $side)) "Focus ring mismatch: requested=$side pane=$name lit=$lit focused=$((Field '_focus').Name)"
    }
}
$script:posted = 0
$hook = [Windows.Threading.DispatcherHookEventHandler]{ param($sender, $e) if ($e.Operation.Priority -eq [Windows.Threading.DispatcherPriority]::Background) { $script:posted++ } }
$root.Dispatcher.Hooks.add_OperationPosted($hook)
try { for ($i = 0; $i -lt 25; $i++) { Layout 1000 } }
finally { $root.Dispatcher.Hooks.remove_OperationPosted($hook) }
Check ($posted -eq 0) "Unchanged layouts posted $posted resize callbacks"
Set-Dual $false
Call 'FocusPaneQuiet' @((Field 'RightPane'))
$terminalTab = Call 'CreateDemoTerminalTab' @('C:\Users\Demo', "Pane regression fixture`r`n")
$right = Field 'RightPane'
$strip = $right.GetType().GetField('TabStrip', $flags).GetValue($right)
$strip.ItemsSource = $right.GetType().GetProperty('Tabs', $flags).GetValue($right, $null)
Call 'ActivateTab' @($terminalTab, $true)
# A lone tab has no strip only while its pane is the only one.
Set-Panes $right
Layout 1000
$page = $right.GetType().GetField('ResultsPane', $flags).GetValue($right)
Check ($page.CornerRadius.TopLeft -eq 6) 'A hidden tab strip left the terminal corner square'
Check (-not $page.Child.Clip.FillContains([Windows.Point]::new(0.25, 0.25))) 'Terminal content escaped the rounded corner'
function Check-RoundedPixels($element) {
    $effect = $element.Effect
    $element.Effect = $null
    try {
        $width = [int][Math]::Ceiling($element.ActualWidth)
        $height = [int][Math]::Ceiling($element.ActualHeight)
        $visual = [Windows.Media.DrawingVisual]::new()
        $drawing = $visual.RenderOpen()
        $drawing.DrawRectangle([Windows.Media.VisualBrush]::new($element), $null, [Windows.Rect]::new(0, 0, $width, $height))
        $drawing.Close()
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($width, $height, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($visual)
        $pixels = [byte[]]::new($width * $height * 4)
        $bitmap.CopyPixels($pixels, $width * 4, 0)
        Check ($pixels[3] -lt 64) 'The rendered top-left corner was filled square'
        Check ($pixels[(10 * $width + 10) * 4 + 3] -gt 192) 'The corner render was empty'
    } finally { $element.Effect = $effect }
}
Check-RoundedPixels $page
Set-Dual $true
Call 'FocusPane' @((Field 'LeftPane'))
Layout 1000
$band = $right.GetType().GetField('TabBar', $flags).GetValue($right)
Check ($strip.Items.Count -eq 1 -and $band.ActualHeight -gt 0) 'A lone tab has no strip beside another pane'
$container = $strip.ItemContainerGenerator.ContainerFromIndex(0)
$tabBorder = $strip.ItemTemplate.FindName('tabBd', $container)
Check ($tabBorder.CornerRadius.TopLeft -gt 0) 'The visible terminal tab lost its rounded top-left corner'
Check-RoundedPixels $tabBorder
Set-Dual $false
Call 'UpdateTabBar'
$window.Width = 1000
Layout 1000
function Pump($milliseconds) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $until = [DateTime]::UtcNow.AddMilliseconds($milliseconds)
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(10)
    $timer.add_Tick({ Layout $window.Width; if ([DateTime]::UtcNow -ge $until) { $frame.Continue = $false } }.GetNewClosure())
    $timer.Start()
    try { [Windows.Threading.Dispatcher]::PushFrame($frame) } finally { $timer.Stop() }
}
for ($i = 0; $i -lt 8; $i++) {
    $tree = $tiles.GetType().GetProperty('Tree', $flags).GetValue($tiles, $null)
    if ($i % 2) { Call 'ClosePane' ([object[]]@(@($treeType.GetProperty('Panes', $flags).GetValue($tree, $null))[1], $true)) }
    else { Call 'SplitPane' }
    Pump 20
}
Pump 250
Layout $window.Width
Check (-not $type.GetProperty('Tiled', $flags).GetValue($window, $null)) 'Interrupted splits left a second pane'
Check ((Field 'RightPane').Visibility -eq [Windows.Visibility]::Collapsed) 'Interrupted close left pane B visible'
Check ($null -eq (Field 'RightPane').Clip) 'Interrupted close left pane B clipped'
Check ($null -eq $tiles.GetType().GetField('_from', $flags).GetValue($tiles)) 'Interrupted close never settled'
Check ($window.MinWidth -eq 600) 'Interrupted close retained the two-pane minimum'
Call 'DisposeShellEnv'
Write-Output 'PASS: Teal Delirium surfaces, 48 sizing cases, dividers at both ends, focus, scale and margin bounds, stacked/single restoration, queued callbacks, unchanged-layout scheduling, rounded terminal pixels with hidden/visible tabs, and eight interrupted splits and closes.'
[Environment]::Exit(0)
