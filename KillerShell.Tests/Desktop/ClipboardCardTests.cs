using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The clipboard card. It is built and never shown, its history is made up and in a folder of its own, and stand-ins take the
// place of the clipboard and of the window it pastes into.
public sealed class ClipboardCardTests
{
    [Fact]
    public Task TheCardFindsPastesAndPins() => RuntimeComponentProcess.Run(nameof(ClipboardCardScenario), 120000);

    /// <summary>The card with a few and with many entries, for a look such as "Dark EnUS".</summary>
    [EvidenceFact]
    public Task PicturesOfTheCard() => RuntimeComponentProcess.Run(nameof(ClipboardCardPictureScenario), 120000);
}

public static class ClipboardCardScenario
{
    private static readonly DateTime Noon = DateTime.Today.AddHours(12);

    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        var app = RuntimeComponentProcess.StartApplication();
        var failures = new List<string>();
        // As in a key's or the mouse's own turn, so what follows a wait comes back to this thread.
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            Action[] cases =
            [
                TheNewestIsFirstAndChosen, TypingSearches, ALongTextIsSearchedToItsEnd, EnterPastesAndShiftEnterPastesPlainText,
                AClickPastes, ABusyClipboardSaysSo, AnAdministratorsWindowOnlyGetsItOnTheClipboard, CtrlPPins, APinThatDoesNotFitSaysSo,
                TheirButtonShowsOnlyPins, DeleteRemovesTheEntryButNotInsideTheWords, ClearKeepsThePins, TheFirstTimeItSaysThatItIsOn,
                NothingToShowSaysSo, TheRightClickCardHasTheSameActions, ACopyWhileItIsOpenKeepsTheChoice, EscapeEmptiesTheBoxFirst,
                ItIsAsHighAsItsEntries, ALanguageChangeReachesIt,
            ];
            foreach (var one in cases)
            {
                using var made = new Made();
                try { one.Method.Invoke(null, null); }
                catch (System.Reflection.TargetInvocationException error) { failures.Add(one.Method.Name + ": " + error.InnerException); }
            }
        }
        finally { app.Shutdown(); }
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    private static Made It => Made.Now;

    private static void TheNewestIsFirstAndChosen()
    {
        It.Copy("one", "two", "three");
        It.Open();
        Assert.Equal(["Today", "three", "two", "one"], It.Names);
        Assert.Equal("three", It.Chosen);
        It.Press(Key.Down);
        It.Press(Key.Down);
        Assert.Equal("one", It.Chosen);
        It.Press(Key.Down);
        Assert.Equal("one", It.Chosen);
        It.Press(Key.PageUp);
        Assert.Equal("three", It.Chosen);
    }

    private static void TypingSearches()
    {
        It.Copy("blue shell", "red wine", "Blue sky");
        It.Open();
        It.Box.Text = "blue";
        Assert.Equal(["Today", "Blue sky", "blue shell"], It.Names);
        Assert.Equal("Blue sky", It.Chosen);
        It.Box.Text = "";
        Assert.Equal(4, It.Names.Count);
        Assert.Equal("Blue sky", It.Chosen);
    }

    private static void ALongTextIsSearchedToItsEnd()
    {
        It.Copy(new string('x', 9000) + " the end", "short");
        It.Open();
        It.Box.Text = "the end";
        Assert.Empty(It.Names);
        Views.Pump(900);   // read from the disk in the meantime
        Assert.Equal(2, It.Names.Count);
        Assert.StartsWith("xxx", It.Chosen);
        It.Box.Text = "the ends";
        Views.Pump(500);
        Assert.Empty(It.Names);
    }

    private static void EnterPastesAndShiftEnterPastesPlainText()
    {
        It.Copy("one");
        It.History.Add(new ClipContent("two", Rich: [1, 2, 3]));
        It.Open();
        It.Press(Key.Enter);
        Assert.Equal([ClipFormats.Text, ClipFormats.Rich, ClipFormats.Own], It.Written.Select(part => part.Format));
        Assert.Equal([new IntPtr(42)], It.Pasted);
        It.Open();
        It.Press(Key.Enter, ModifierKeys.Shift);
        Assert.Equal([ClipFormats.Text, ClipFormats.Own], It.Written.Select(part => part.Format));
        It.Open();
        It.Press(Key.Down);
        It.Press(Key.Enter);
        Assert.Equal("one\0", Encoding.Unicode.GetString(It.Written[0].Data));
        Assert.Equal(3, It.Pasted.Count);
        // Another key with it means something else, or nothing.
        Assert.False(It.Card.Press(Key.Enter, ModifierKeys.Control));
    }

    private static void AClickPastes()
    {
        It.Copy("one", "two");
        It.Open();
        It.Click("one");
        Assert.Equal("one\0", Encoding.Unicode.GetString(It.Written[0].Data));
        Assert.Single(It.Pasted);
    }

    private static void ABusyClipboardSaysSo()
    {
        It.Copy("one");
        It.Busy = true;
        It.Open();
        It.Press(Key.Enter);
        Assert.Empty(It.Pasted);
        Assert.Contains("Could not reach the clipboard", It.Notes.Last());
        It.Press(Key.Down);
        Assert.DoesNotContain(It.Notes, note => note.Contains("Could not reach"));
    }

    private static void AnAdministratorsWindowOnlyGetsItOnTheClipboard()
    {
        It.Copy("one");
        It.OutOfReach = true;
        It.Open();
        Assert.Contains(It.Notes, note => note.Contains("Ctrl+V"));
        It.Press(Key.Enter);
        Assert.Equal("one\0", Encoding.Unicode.GetString(It.Written[0].Data));
        Assert.Empty(It.Pasted);
        Assert.Equal("Copy", It.Actions()[0].Name);
        It.OutOfReach = false;
        It.Open();
        Assert.DoesNotContain(It.Notes, note => note.Contains("Ctrl+V"));
        Assert.Equal("Paste", It.Actions()[0].Name);
    }

    private static void CtrlPPins()
    {
        It.Copy("one", "two");
        It.Open();
        It.Press(Key.Down);
        It.Press(Key.P, ModifierKeys.Control);
        Assert.True(It.History.Entries[1].Pinned);
        Assert.Equal("one, Pinned", It.Chosen);
        It.Press(Key.P, ModifierKeys.Control);
        Assert.False(It.History.Entries[1].Pinned);
        Assert.Equal("one", It.Chosen);
    }

    private static void APinThatDoesNotFitSaysSo()
    {
        It.Limits = new ClipLimits(10, 100, 60, 1000);   // so 40 bytes for pins
        It.Copy(new string('a', 15), new string('b', 15));
        It.Open();
        It.Press(Key.P, ModifierKeys.Control);
        It.Press(Key.Down);
        It.Press(Key.P, ModifierKeys.Control);
        Assert.Equal([true, false], It.History.Entries.Select(entry => entry.Pinned));
        Assert.Contains("no room", It.Notes.Last());
    }

    private static void TheirButtonShowsOnlyPins()
    {
        It.Copy("one", "two", "three");
        It.History.Pin(It.History.Entries[1].Id, true);
        It.Open();
        It.Button("ClipboardPins").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(["Today", "two, Pinned"], It.Names);
        It.Button("ClipboardPins").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(4, It.Names.Count);
        It.Button("ClipboardPins").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        It.Open();   // the next time it starts with all of them
        Assert.Equal(4, It.Names.Count);
    }

    private static void DeleteRemovesTheEntryButNotInsideTheWords()
    {
        It.Copy("one", "two", "three");
        It.Open();
        It.Press(Key.Down);
        It.Press(Key.Delete);
        Assert.Equal(["Today", "three", "one"], It.Names);
        Assert.Equal("one", It.Chosen);
        Assert.Equal(["three", "one"], It.History.Entries.Select(entry => entry.Start));
        It.Press(Key.Delete);
        Assert.Equal("three", It.Chosen);

        It.Box.Text = "thr";
        It.Box.CaretIndex = 1;
        Assert.False(It.Card.Press(Key.Delete, ModifierKeys.None));   // the box deletes a letter
        It.Box.CaretIndex = 3;
        It.Press(Key.Delete);
        Assert.Empty(It.History.Entries);
    }

    private static void ClearKeepsThePins()
    {
        It.Copy("one", "two", "three");
        It.History.Pin(It.History.Entries[1].Id, true);
        It.Open();
        It.Button("ClipboardClear").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Views.Pump(50);
        Assert.Equal(["Today", "two, Pinned"], It.Names);
        Assert.Equal("Clear everything except pins", It.Button("ClipboardClear").ToolTip);
    }

    private static void TheFirstTimeItSaysThatItIsOn()
    {
        It.Settings.Clear();
        It.Copy("one");
        It.Open();
        string note = Assert.Single(It.Notes);
        Assert.Contains("How long: 7 days.", note);
        Assert.Contains("Settings", note);
        Assert.False(It.Settings.ContainsKey(ClipboardCard.SeenSetting));
        It.Card.Seen();   // as when it goes out of sight
        It.Settings[ClipSettings.KeepSetting] = "restart";
        It.Open();
        Assert.Empty(It.Notes);
        It.Button("ClipboardSettings").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(It.SettingsOpened);
    }

    private static void NothingToShowSaysSo()
    {
        It.Open();
        Assert.Equal("Nothing copied yet", It.Empty);
        It.Press(Key.Enter);
        It.Press(Key.Delete);
        It.Press(Key.P, ModifierKeys.Control);
        It.Copy("one");
        Views.Pump(50);
        Assert.Equal("", It.Empty);
        It.Box.Text = "zzz";
        Assert.Equal("No matching copies", It.Empty);
    }

    private static void TheRightClickCardHasTheSameActions()
    {
        It.Copy("one", "two");
        It.Open();
        Assert.Equal([("Paste", "Enter"), ("Paste as plain text", "Shift+Enter"), ("Pin", "Ctrl+P"), ("Delete", "Del")], It.Actions());
        It.Do("Pin");
        Assert.True(It.History.Entries[0].Pinned);
        Assert.Contains(("Unpin", "Ctrl+P"), It.Actions());
        It.Do("Paste as plain text");
        Assert.Single(It.Pasted);
        It.Open();
        It.Do("Delete");
        Assert.Equal(["one"], It.History.Entries.Select(entry => entry.Start));
    }

    private static void ACopyWhileItIsOpenKeepsTheChoice()
    {
        It.Copy("one", "two");
        It.Open();
        It.Press(Key.Down);
        It.Copy("three");
        Views.Pump(50);
        Assert.Equal(["Today", "three", "two", "one"], It.Names);
        Assert.Equal("one", It.Chosen);
    }

    private static void EscapeEmptiesTheBoxFirst()
    {
        It.Copy("one");
        It.Open();
        It.Box.Text = "x";
        It.Press(Key.Escape);
        Assert.Equal("", It.Box.Text);
        It.Box.Text = "left over";
        It.Open();
        Assert.Equal("", It.Box.Text);
    }

    private static void ItIsAsHighAsItsEntries()
    {
        It.Copy("one", "two", "three");
        var few = It.Open();
        for (int i = 0; i < 200; i++) It.Copy("entry " + i);
        var many = It.Open();
        Assert.Equal((560, 560), (few.Width, many.Width));
        Assert.InRange(few.Height, 200, 330);
        Assert.InRange(many.Height, few.Height + 100, 1080 * 3 / 5);
        // Of 203 entries, only the ones in view are laid out.
        Assert.InRange(MenuBarTabBlendScenario.Descendants<ListBoxItem>((FrameworkElement)It.Card.Content).Count(), 5, 40);
        var small = It.Open(new DesktopNative.Rect { Right = 1024, Bottom = 600 });
        Assert.InRange(small.Height, 200, 360);
    }

    private static void ALanguageChangeReachesIt()
    {
        It.Copy("one");
        It.Open();
        try
        {
            LocaleManager.Apply(Locale.De);
            It.Open();
            Assert.Equal("Heute", It.Names[0]);
        }
        finally { LocaleManager.Apply(Locale.EnUS); }
    }

    /// <summary>A card with a history of its own.</summary>
    internal sealed class Made : IDisposable
    {
        private static readonly DesktopNative.Rect Screen = new() { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        private static Made? _now;
        internal static Made Now => _now ?? throw new InvalidOperationException("There is no card yet.");

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "clip-" + Guid.NewGuid().ToString("N"));
        private readonly Lazy<ClipboardHistory> _history;
        private readonly Lazy<ClipboardCard> _card;

        internal readonly Dictionary<string, string> Settings = new() { [ClipboardCard.SeenSetting] = "1" };
        internal IReadOnlyList<(string Format, byte[] Data)> Written = [];
        internal readonly List<IntPtr> Pasted = [];
        internal bool Busy, OutOfReach, SettingsOpened;
        internal ClipLimits? Limits;
        internal DateTime Time = Noon;

        internal Made()
        {
            _now = this;
            string? Saved(string key) => Settings.TryGetValue(key, out string value) ? value : null;
            var settings = new ClipSettings(Saved, () => true);
            _history = new(() => new ClipboardHistory(_folder, settings, () => Time.ToUniversalTime(), Limits));
            _card = new(() => new ClipboardCard(History, settings, Saved, (key, value) => Settings[key] = value, new ClipWays(
                _ => OutOfReach,
                (_, parts) => { if (!Busy) Written = parts; return !Busy; },
                window => { Pasted.Add(window); return Task.FromResult(true); },
                () => SettingsOpened = true,
                () => Time)));
        }

        internal ClipboardHistory History => _history.Value;
        internal ClipboardCard Card => _card.Value;

        internal void Copy(params string[] texts)
        {
            foreach (string text in texts)
            {
                Time = Time.AddSeconds(1);
                Assert.NotNull(History.Add(new ClipContent(text)));
            }
        }

        /// <summary>Opens it as far as that goes without showing it, and says how big it is.</summary>
        internal Size Open(DesktopNative.Rect? screen = null)
        {
            Card.Fill(screen ?? Screen, new IntPtr(42));
            var place = Card.AroundRows();
            _size = new Size(place.Width, place.Height);
            Lay();
            Card.ChooseFirst();
            return _size;
        }

        private Size _size;

        /// <summary>Lays it out at the size it opened with, which its window would keep.</summary>
        internal void Lay()
        {
            var content = (FrameworkElement)Card.Content;
            content.Measure(_size);
            content.Arrange(new Rect(_size));
            content.UpdateLayout();
        }

        internal TextBox Box => Part<TextBox>("ClipboardSearch");
        internal ListBox List => Part<ListBox>("ClipboardList");
        internal Button Button(string id) => Part<Button>(id);

        private T Part<T>(string id) where T : FrameworkElement
            => MenuBarTabBlendScenario.Descendants<T>((FrameworkElement)Card.Content).Single(part => AutomationProperties.GetAutomationId(part) == id);

        internal IReadOnlyList<string> Names => [.. List.Items.Cast<ClipRow>().Select(row => row.Name)];
        internal string Chosen => (List.SelectedItem as ClipRow)?.Name ?? "";
        internal IReadOnlyList<string> Notes => Card.Notes;
        internal string Empty => Part<TextBlock>("ClipboardEmpty") is { Visibility: Visibility.Visible } text ? text.Text : "";

        internal void Press(Key key, ModifierKeys held = ModifierKeys.None)
        {
            Assert.True(Card.Press(key, held), key + " wasn't taken.");
            Views.Pump(60);   // reading an entry is done off the window's thread
        }

        internal void Click(string name)
        {
            var row = List.Items.Cast<ClipRow>().Single(row => row.Name == name);
            var item = (UIElement)List.ItemContainerGenerator.ContainerFromItem(row);
            item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseUpEvent });
            Views.Pump(60);
        }

        internal ContextMenu Menu() => MenuConnectionsScenario.Lay(Card.CardOf(((ClipRow)List.SelectedItem).Entry!));

        internal (string Name, string Keys)[] Actions()
            => [.. MenuBarTabBlendScenario.Descendants<ButtonBase>(Menu()).Select(tile => (AutomationProperties.GetName(tile), AutomationProperties.GetAcceleratorKey(tile)))];

        internal void Do(string action)
        {
            MenuBarTabBlendScenario.Descendants<ButtonBase>(Menu()).Single(tile => AutomationProperties.GetName(tile) == action).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Views.Pump(150);
        }

        public void Dispose()
        {
            if (_card.IsValueCreated) Card.Leave();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }
    }
}

public static class ClipboardCardPictureScenario
{
    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string[] look = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS").Split(' ');
        string ending = "-" + string.Join("-", look).ToLowerInvariant();
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), look[1]));
            ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), look[0]), Accent.Blue);
            using var made = new ClipboardCardScenario.Made();
            made.Settings.Clear();
            Take("empty");
            made.Card.Seen();
            made.Time = DateTime.Today.AddDays(-3).AddHours(16).AddMinutes(12);
            made.Copy("Fairview Dental, 214 Harbor Street, Suite 3", "winget upgrade --all --include-unknown");
            made.Time = DateTime.Today.AddDays(-1).AddHours(10).AddMinutes(5);
            made.Copy(@"\\fileserver\projects\2026\Fairview", "Dear Ms. Alvarez,\r\n\r\nthe new printer arrives on Monday. Someone from our office brings it over between 9 and 11 and sets it up.\r\n\r\nKind regards");
            made.Time = DateTime.Today.AddHours(9).AddMinutes(41);
            made.Copy("Get-ChildItem -Recurse -Filter *.log |\r\n    Where-Object Length -gt 10MB |\r\n    Sort-Object Length -Descending |\r\n    Select-Object -First 20",
                "\u0633\u0644\u0627\u0645\u060C \u062C\u0644\u0633\u0647 \u0641\u0631\u062F\u0627 \u0633\u0627\u0639\u062A \u06F9 \u0635\u0628\u062D \u0627\u0633\u062A.",
                "https://killertools.net/shell",
                "The quote for the four switches and the access points is ready. It includes the cabling for the second floor, and the installer has time in the first two weeks of January, so the office can stay open the whole time except for one Friday afternoon when the main switch is replaced.",
                "ssh deploy@web.fairview.example");
            made.History.Pin(made.History.Entries[4].Id, true);
            made.History.Pin(made.History.Entries[7].Id, true);
            Take("few");
            made.Box.Text = "fairview";
            Lay();
            Views.Save((FrameworkElement)made.Card.Content, "clip-found" + ending);
            made.OutOfReach = true;
            Take("admin");
            made.OutOfReach = false;
            made.Settings.Remove(ClipboardCard.SeenSetting);
            Take("first");
            made.Card.Seen();

            var card = made.Menu();
            card.FlowDirection = LayoutDirection.Current;
            MenuConnectionsScenario.Lay(card);
            foreach (var root in MenuBarTabBlendScenario.Descendants<Grid>(card).Where(part => part.Name == "MenuRoot")) { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; }
            Views.Save(card, "clip-card" + ending);

            // What the taskbar opens while a KillerShell in demo mode runs.
            var demo = new ClipboardCard(DemoBar.Clipboard(), DemoBar.ClipboardSettings, _ => "1", (_, _) => { });
            demo.Fill(new() { Right = 1920, Bottom = 1080 }, IntPtr.Zero);
            var place = demo.AroundRows();
            var content = (FrameworkElement)demo.Content;
            content.FlowDirection = LayoutDirection.Current;
            Views.Pump(300);
            content.Measure(new Size(place.Width, place.Height));
            content.Arrange(new Rect(0, 0, place.Width, place.Height));
            content.UpdateLayout();
            demo.ChooseFirst();
            Views.Save(content, "clip-demo" + ending);
            demo.Leave();

            void Take(string name)
            {
                ((FrameworkElement)made.Card.Content).FlowDirection = LayoutDirection.Current;   // which its window has from Windows' side
                made.Open();
                Lay();
                Views.Save((FrameworkElement)made.Card.Content, "clip-" + name + ending);
            }

            void Lay()
            {
                Views.Pump(300);
                made.Lay();
            }
        }
        finally { app.Shutdown(); }
    }
}
