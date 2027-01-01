# Pane layout regression

From the repository root, build the current app and run the isolated WPF fixture:

```powershell
dotnet build KillerShell.csproj --no-restore
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File tests\PaneLayout\Run.ps1 -AssemblyPath "$PWD\bin\Debug\net48\KillerShell.exe"
```

The fixture uses demo state without showing a native window or launching a terminal process. It checks surface separation in Delirium's teal, the divider pushed to both ends, sidebar widths, accessibility scale, frame and host margins, focus switching, single and stacked minima, queued resize callbacks, unchanged-layout scheduling, and interrupted splits and closes through the WPF dispatcher. Splits into three or more panes, drops and restoring a layout are covered by `KillerShell.Tests`.

The second pane's demo tab strip is bound exactly as it is when opened by the app. Pixel and child-clip checks cover rounded terminal corners with one pane and no tab strip, and the rounded terminal tab beside another pane. Isolated pixel checks temporarily exclude the shadow so they measure the corner silhouette.

This verifies compiled layout and animation state. Native mouse resizing, monitor transitions, and the reported intermittent divider pixels still require visual confirmation.
