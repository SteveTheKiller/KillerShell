using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using KillerFamily.Windowing;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Tests.Editing;
using Xunit;

namespace KillerShell.Tests;

/// <summary>KillerShell's own dialogs are drawn at the app's size. They are made and measured here, and none is shown.</summary>
public sealed class DialogSizeTests
{
    [Fact]
    public Task EveryDialogIsDrawnAtTheAppsSize() => EditorScenarioProcess.Run(typeof(DialogSizeScenario).FullName!, "each");

    [Fact]
    public Task TheFolderPickerRemembersItsSizeWithoutTheAppsOnTop() => EditorScenarioProcess.Run(typeof(DialogSizeScenario).FullName!, "picker");

    [Fact]
    public Task AnOpenSettingsWindowFollowsTheAppsSizeAndGoesBack() => EditorScenarioProcess.Run(typeof(DialogSizeScenario).FullName!, "settings");
}

public static class DialogSizeScenario
{
    private const double Larger = 1.2;

    public static void Run(string? scope = null)
    {
        var saved = new Dictionary<string, string>();
        ThemeManager.GetSetting = name => saved.TryGetValue(name, out string? value) ? value : null;
        ThemeManager.SetSetting = (name, value) => saved[name] = value;
        Application.ResourceAssembly = typeof(RenameDialog).Assembly;
        DialogChrome.IconUri = new Uri("pack://application:,,,/Resources/ksh-icon.ico");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/" + resource) });
        ThemeManager.Apply(Theme.Dark);
        try
        {
            if (scope == "picker") Picker(saved);
            else if (scope == "settings") Settings();
            else Each();
        }
        finally { app.Shutdown(); }
    }

    private static void Each()
    {
        var faults = new List<string>();
        // Whatever dialog is added later belongs here too. The kit's own two are tested in the kit.
        var kinds = typeof(RenameDialog).Assembly.GetTypes()
            .Where(type => typeof(Window).IsAssignableFrom(type) && type.Name.EndsWith("Dialog", StringComparison.Ordinal))
            .Where(type => type != typeof(ConfirmDialog) && type != typeof(FileDialog) && type != typeof(AppSettingsDialog)).ToList();
        Assert.Equal(11, kinds.Count);
        foreach (var kind in kinds)
        {
            var fit = kind.GetMethod("FitAppSize", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (fit == null) { faults.Add(kind.Name + " doesn't follow the app's size"); continue; }
            var show = kind.GetMethod("ShowDialog", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (show == null) faults.Add(kind.Name + " opens without asking for it");

            var plain = Make(kind);
            DialogScale.SetAppSize(new Window(), 1);
            fit.Invoke(plain, null);
            if (DialogScale.Drawn(plain) != 1 || plain.Content is FrameworkElement { LayoutTransform: ScaleTransform }) faults.Add(kind.Name + " changes at 100%");

            var larger = Make(kind);
            DialogScale.SetAppSize(new Window(), Larger);
            fit.Invoke(larger, null);
            if (Math.Abs(DialogScale.Drawn(larger) - Larger) > .001) faults.Add($"{kind.Name} is drawn at {DialogScale.Drawn(larger)}");
            if (Math.Abs(larger.Width - plain.Width * Larger) > .5) faults.Add($"{kind.Name} is {larger.Width} wide, not {plain.Width * Larger}");
        }
        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    private static Window Make(Type kind) => kind.Name switch
    {
        nameof(RenameDialog) => new RenameDialog("setlist.txt"),
        nameof(RegistryInputDialog) => new RegistryInputDialog("Name", "Example", "Rename"),
        nameof(RegistryValueEditDialog) => new RegistryValueEditDialog("Example", Microsoft.Win32.RegistryValueKind.String, "Value"),
        nameof(RunDialog) => new RunDialog(null),
        nameof(MapDriveDialog) => new MapDriveDialog(@"\\server\share", new[] { "Z:" }),
        nameof(TerminalProfilesDialog) => new TerminalProfilesDialog(),
        nameof(FolderPickerDialog) => new FolderPickerDialog(),
        nameof(ProcessDetailsDialog) => new ProcessDetailsDialog(new[] { new ProcessInfo(42) { Name = "Example" } }, 0),
        nameof(ServiceDetailsDialog) => new ServiceDetailsDialog(new[] { new ServiceInfo("Example") }, 0),
        nameof(EventDetailsDialog) => new EventDetailsDialog(new[] { new EventLogEntryInfo("Application", "Information",
            new DateTime(2026, 1, 1), "Example", 1, "", "Message", "", "", "", "", "", "", "", "", "<Event/>") }, 0),
        nameof(FileOpDialog) => (Window)Activator.CreateInstance(kind, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { "Str_Fo_Copying" }, null)!,
        _ => throw new InvalidOperationException(kind.Name + " is new. Make one here."),
    };

    private static void Picker(Dictionary<string, string> saved)
    {
        (saved["PickerW"], saved["PickerH"]) = ("700", "480");
        DialogScale.SetAppSize(new Window(), Larger);
        for (int opening = 0; opening < 3; opening++)
        {
            var dialog = new FolderPickerDialog();
            dialog.FitAppSize();
            Assert.Equal(700 * Larger, dialog.Width, 3);
            Assert.Equal(480 * Larger, dialog.Height, 3);
            (dialog.Left, dialog.Top) = (10, 10);
            dialog.RememberPlace();
            Assert.Equal(700, double.Parse(saved["PickerW"], CultureInfo.InvariantCulture), 3);
            Assert.Equal(480, double.Parse(saved["PickerH"], CultureInfo.InvariantCulture), 3);
        }
    }

    private static void Settings()
    {
        var dialog = new AppSettingsDialog();
        (dialog.Width, dialog.Height) = (700, 570);
        dialog.FitAppSize(1);
        Assert.Equal((700.0, 570.0, 1.0), (dialog.Width, dialog.Height, DialogScale.Drawn(dialog)));
        dialog.FitAppSize(Larger);
        Assert.Equal((840.0, 684.0), (Math.Round(dialog.Width, 3), Math.Round(dialog.Height, 3)));
        Assert.Equal(Larger, DialogScale.Drawn(dialog));

        // Dragged by its edges there, the new size is the one it keeps.
        (dialog.Width, dialog.Height) = (720 * Larger, 600 * Larger);
        dialog.TakeSize(new Size(dialog.Width, dialog.Height));
        dialog.FitAppSize(1.1);
        Assert.Equal((792.0, 660.0), (Math.Round(dialog.Width, 3), Math.Round(dialog.Height, 3)));
        dialog.FitAppSize(1);
        Assert.Equal((720.0, 600.0, 1.0), (Math.Round(dialog.Width, 3), Math.Round(dialog.Height, 3), DialogScale.Drawn(dialog)));
    }
}
