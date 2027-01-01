using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>In a window too low for the whole language or theme menu, every row of it can be reached.</summary>
[Trait("Category", "Window")]
public sealed class ShortWindowMenuTests
{
    [Fact]
    public Task EveryLanguageAndThemeCanBeReached() => RuntimeComponentProcess.Run(nameof(ShortWindowMenuScenario), 240000);
}

public static class ShortWindowMenuScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Height = window.MinHeight;
        window.Width = 900;
        foreach (var (locale, theme, scale) in new[]
        {
            (Locale.EnUS, Theme.Dark, 1.0), (Locale.ZhTW, Theme.Mourning, 1.0), (Locale.Ar, Theme.Dark, 1.0), (Locale.HeIL, Theme.Mourning, 1.0),
            (Locale.ZhTW, Theme.SE98, 1.0), (Locale.ZhTW, Theme.Mourning, 1.25),
        })
        {
            LocaleManager.Apply(locale);
            window.RelocalizeDynamicUi();
            ThemeManager.Apply(theme);
            window.ApplyAppScale(scale);
            Views.Pump(200);
            foreach (var (menu, key) in new[] { (window.LangMenu, Key.J), (window.ThemeFlyout, Key.K) })
            {
                string where = $"{locale}, {theme}, {scale:P0}, {menu.Name}";
                Open(window, menu, key);
                var rows = MenuBarTabBlendScenario.Descendants<ButtonBase>(menu).Where(row => row is RadioButton or CheckBox || row.Name == "FontsRowBtn").ToArray();
                Assert.True(rows.Length > 15, where);
                var used = rows.OfType<RadioButton>().Single(row => row.IsChecked == true);
                var card = MenuBarTabBlendScenario.Descendants<Border>(menu).First();
                Views.Save(menu, "short-" + menu.Name + "-" + locale + "-" + theme + "-" + scale * 100);
                Assert.True(card.ActualHeight < 500, $"{where}: the window has room for the whole menu.");
                InSight(used, "the one in use");

                // The bar is on the side the language ends on. The languages are in columns, and three of them fit as they are.
                var view = MenuBarTabBlendScenario.Descendants<ScrollViewer>(menu).First();
                Assert.True(view.ScrollableHeight > 0 || menu == window.LangMenu, where + ": nothing scrolls.");
                if (view.ScrollableHeight > 0)
                {
                    var bar = MenuBarTabBlendScenario.Descendants<ScrollBar>(menu).Single(one => one.Orientation == Orientation.Vertical && one.IsVisible);
                    Assert.True(bar.TransformToAncestor(card).Transform(new Point()).X > card.ActualWidth / 2, $"{where}: the bar isn't at the end.");
                }
                Assert.Equal((where, locale is Locale.Ar or Locale.HeIL), (where, menu.FlowDirection == FlowDirection.RightToLeft));

                // Both ends can be scrolled to.
                view.ScrollToTop();
                menu.UpdateLayout();
                InSight(rows[0], "the first row");
                view.ScrollToBottom();
                menu.UpdateLayout();
                InSight(rows[rows.Length - 1], "the last row");

                // Every row comes into sight when it asks to, as WPF has it do when the keyboard reaches it. A menu takes no keyboard
                // on a hidden desktop, so the keys themselves can't be pressed here.
                foreach (var row in rows.Concat(rows.Reverse()))
                {
                    Assert.True(row.Focusable && row.IsEnabled, where);
                    row.BringIntoView();
                    menu.UpdateLayout();
                    InSight(row, "a row that asks for it");
                }

                // A theme that is picked while the menu is open leaves the list where it was.
                if (menu == window.ThemeFlyout && theme == Theme.Mourning)
                {
                    var other = rows.OfType<RadioButton>().Single(row => row.Name == "ThemeDeliriumRadio");
                    view.ScrollToBottom();
                    menu.UpdateLayout();
                    InSight(other, "a theme near the end");
                    other.IsChecked = true;
                    Views.Pump(1500);
                    InSight(other, "the theme just picked");
                    ThemeManager.Apply(theme);
                    Views.Pump(300);
                }
                menu.IsOpen = false;
                ShellWindowFixture.PumpUntil(() => !menu.IsOpen);

                void InSight(FrameworkElement row, string what)
                {
                    var now = MenuBarTabBlendScenario.Descendants<Border>(menu).First();
                    Rect at = row.TransformToAncestor(now).TransformBounds(new Rect(row.RenderSize));
                    Assert.True(at.Top >= -1 && at.Bottom <= now.ActualHeight + 1, $"{where}: {what} is at {at.Top:0} to {at.Bottom:0} of {now.ActualHeight:0}.");
                }
            }
        }

        // With room for all of it nothing scrolls, and the menu is as wide as before.
        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();
        window.ApplyAppScale(1);
        window.Height = 900;
        Views.Pump(200);
        Open(window, window.LangMenu, Key.J);
        Assert.DoesNotContain(MenuBarTabBlendScenario.Descendants<ScrollBar>(window.LangMenu), bar => bar.IsVisible);
    }

    private static void Open(MainWindow window, ContextMenu menu, Key key)
    {
        Assert.True(PaneKeyboardScenario.Raise(window, key, ModifierKeys.Alt | ModifierKeys.Shift).Handled, menu.Name);
        ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
        Views.Pump(400);
    }
}
