using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The programs that start with Windows, which are turned on and off in Windows' own settings.</summary>
    internal sealed class StartupPage : PcPage
    {
        /// <summary>Where the programs come from. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<StartupApp>> Source { get; set; } = StartupApps.Read;

        private readonly TextBlock _none = Note("Str_About_None");
        private readonly StackPanel _all = new();
        private IReadOnlyList<StartupApp> _shown = [];

        internal StartupPage()
        {
            _none.Visibility = Visibility.Collapsed;
            Children.Add(_all);
            Children.Add(_none);
            Children.Add(Note("Str_Pc_StartupNote"));
        }

        internal override string Id => "startup";
        internal override string NameKey => "Str_Pc_StartupApps";
        internal override int Glyph => 0xE768;
        internal override string WindowsPage => "startupapps";

        internal override void Refresh() => Run(() => true, () => Source(), Show);

        private void Show(IReadOnlyList<StartupApp> apps)
        {
            _none.Visibility = Shown(apps.Count == 0);
            if (apps.SequenceEqual(_shown)) return;   // so a command being copied stays selected
            _shown = apps;
            _all.Children.Clear();
            foreach (var group in apps.GroupBy(app => app.Everyone))
            {
                var heading = Heading(group.Key ? "Str_Pc_AllUsers" : "Str_Pc_ThisAccount");
                if (_all.Children.Count == 0) heading.Margin = new Thickness(0, 0, 0, 4);
                _all.Children.Add(heading);
                foreach (var app in group)
                {
                    var command = Value(app.Command);
                    command.FontSize = 11;
                    command.SetResourceReference(Control.ForegroundProperty, "MutedTextBrush");
                    _all.Children.Add(NamedStacked(app.Name, command));
                }
            }
        }
    }
}
