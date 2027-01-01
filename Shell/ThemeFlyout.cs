using KillerShell.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KillerShell.Services;

// KillerUI / Grunge - title-bar theme + accent pickers. Partial of MainWindow.
// Ported verbatim from KillerPDF's RailFlyouts.cs/SettingsPanel.cs pattern: ThemeFlyout is a
// Button.ContextMenu with FlyoutCard/FlyoutGrain chrome (MainWindow.xaml), opened the same way
// LangMenu already was - which is what proved the positioning actually works, since the
// language picker landed in the right place while the old Popup-based ThemeFlyout did not.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>The themes as every list of them shows them: the ones with colors first. It isn't the order they are
        /// numbered in, and the theme menu (MainWindow.xaml) and the reports (StorageHtmlExporter) have it too.</summary>
        internal static readonly Theme[] ThemesInMenuOrder =
        [
            Theme.Dark, Theme.Light, Theme.Black, Theme.SE98, Theme.TrashPolka, Theme.Exposure, Theme.Bruised, Theme.Mourning,
            Theme.Delirium, Theme.Sepulchre, Theme.Decay,
        ];

        private void ThemeDarkRadio_Checked(object sender, RoutedEventArgs e)      => SelectTheme(Theme.Dark);
        private void ThemeLightRadio_Checked(object sender, RoutedEventArgs e)     => SelectTheme(Theme.Light);
        private void ThemeHCRadio_Checked(object sender, RoutedEventArgs e)        => SelectTheme(Theme.Black);
        private void Theme98SERadio_Checked(object sender, RoutedEventArgs e)      => SelectTheme(Theme.SE98);
        private void ThemeTrashPolkaRadio_Checked(object sender, RoutedEventArgs e) => SelectTheme(Theme.TrashPolka);
        private void ThemeExposureRadio_Checked(object sender, RoutedEventArgs e)  => SelectTheme(Theme.Exposure);
        private void ThemeBruisedRadio_Checked(object sender, RoutedEventArgs e)   => SelectTheme(Theme.Bruised);
        private void ThemeDecayRadio_Checked(object sender, RoutedEventArgs e)     => SelectTheme(Theme.Decay);
        private void ThemeMourningRadio_Checked(object sender, RoutedEventArgs e)  => SelectTheme(Theme.Mourning);
        private void ThemeSepulchreRadio_Checked(object sender, RoutedEventArgs e) => SelectTheme(Theme.Sepulchre);
        private void ThemeDeliriumRadio_Checked(object sender, RoutedEventArgs e)  => SelectTheme(Theme.Delirium);

        /// <summary>
        /// Crossfade a theme/accent swap: snapshot the window as it looks NOW, run the swap
        /// under the frozen picture, then fade the picture out over the repainted UI, so a
        /// slow theme change reads as one smooth transition. The same snapshot-and-fade shape
        /// TabFadeGhost uses for tab switches. Best-effort: if the snapshot fails for any
        /// reason the swap just runs bare, exactly as before.
        /// The optional HEAVY work (terminal/editor recolor) runs under the fully opaque
        /// ghost, and the fade only starts once it has run AND painted (the fade was
        /// starting at Loaded priority while the heavy refreshes sat queued at Background,
        /// which runs LATER, so they snapped in mid-fade).
        /// The optional FRAME work is anything that repaints the window's OUTER edge. It is
        /// held back and run on the fade's own clock rather than inline with the swap - see
        /// the comment on the parameter below for why a ghost cannot solve this one.
        /// </summary>
        /// <param name="frame">
        /// Work that recolors the window FRAME, run at the instant the fade starts.
        ///
        /// The window ghost covers RootGrid, and the theme flyout gets a second ghost of its own
        /// (below) because a ContextMenu is a separate top-level HWND that the window snapshot can
        /// neither include nor cover. The frame is a THIRD surface with the same problem and no
        /// ghost can fix it: on the twelve rounded themes the DWM window border is painted by the
        /// compositor in the NON-CLIENT area from DWMWA_BORDER_COLOR (Chrome.cs ApplyThemeBorder).
        /// Nothing added to the WPF visual tree is over it, because it is not inside the window's
        /// client area at all. (The in-tree WindowFrame edge, 1px on every theme but 98SE, IS in
        /// the client area: the window ghost reaches out over it, so it turns with the fade.)
        ///
        /// So the frame is held to the OLD color instead of being covered, and switched on the
        /// same clock as the fade. Before this, ApplyThemeBorder was called inline right after
        /// CrossfadeSwap returned - which is immediately, since all CrossfadeSwap does is queue -
        /// so the border snapped to the new accent while every pixel inside it sat frozen on the
        /// stale snapshot. That mismatch is what made the wait before the fade read as a hang
        /// rather than as a transition: the window had visibly already changed, and then stopped.
        /// </param>
        private void CrossfadeSwap(Action swap, Action? heavy = null, Action? frame = null)
        {
            System.Windows.Controls.Image? ghost = null;
            try
            {
                if (ActualWidth > 0 && ActualHeight > 0)
                {
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        (int)Math.Ceiling(ActualWidth), (int)Math.Ceiling(ActualHeight),
                        96, 96, PixelFormats.Pbgra32);
                    rtb.Render(this);
                    rtb.Freeze();
                    // The snapshot is the whole window, edge included, and RootGrid sits inside the
                    // 1px edge and 98SE's frame padding. Reaching back out by both lays it over the
                    // window pixel for pixel, so it is not squeezed and the edge waits for the fade.
                    var edge = WindowFrame.BorderThickness;
                    var inset = RootGrid.Margin;
                    ghost = new System.Windows.Controls.Image
                    {
                        Source = rtb, Stretch = Stretch.Fill, IsHitTestVisible = false,
                        Margin = new Thickness(-(edge.Left + inset.Left), -(edge.Top + inset.Top),
                                               -(edge.Right + inset.Right), -(edge.Bottom + inset.Bottom)),
                    };
                    Grid.SetRowSpan(ghost, 3);
                    System.Windows.Controls.Panel.SetZIndex(ghost, 9500);
                    RootGrid.Children.Add(ghost);
                }
            }
            catch { ghost = null; }

            // The theme flyout is a ContextMenu - a Popup with its own top-level HWND, so the
            // window ghost neither INCLUDES it (rtb.Render(this) renders only the window's
            // tree) nor COVERS it (the popup floats above everything in RootGrid). Left alone
            // it recolored the instant the dictionaries swapped while the rest of the window
            // sat frozen under the ghost. So the open flyout gets its OWN ghost,
            // injected into its template root Grid and faded on the same clock as the
            // window's. Explicit size + top-left alignment, not Stretch: the accent-row
            // slide can change the menu's height under the ghost, and a stretched Image
            // would distort with it. Same best-effort rule as the window snapshot.
            Grid? menuRoot = null;
            System.Windows.Controls.Image? menuGhost = null;
            try
            {
                if (ThemeFlyout is { IsOpen: true }
                    && System.Windows.Media.VisualTreeHelper.GetChildrenCount(ThemeFlyout) > 0
                    && System.Windows.Media.VisualTreeHelper.GetChild(ThemeFlyout, 0) is Grid mroot
                    && mroot.ActualWidth > 0 && mroot.ActualHeight > 0)
                {
                    var mrtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                        (int)Math.Ceiling(mroot.ActualWidth), (int)Math.Ceiling(mroot.ActualHeight),
                        96, 96, PixelFormats.Pbgra32);
                    mrtb.Render(mroot);
                    mrtb.Freeze();
                    menuGhost = new System.Windows.Controls.Image
                    {
                        Source = mrtb, Stretch = Stretch.None, IsHitTestVisible = false,
                        Width = mroot.ActualWidth, Height = mroot.ActualHeight,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                    };
                    System.Windows.Controls.Panel.SetZIndex(menuGhost, 9500);
                    mroot.Children.Add(menuGhost);
                    menuRoot = mroot;
                }
            }
            catch { menuRoot = null; menuGhost = null; }

            swap();
            // Trash Polka composes a new accent's ink on worker threads (Controls/ThemeMotif.cs). Wait
            // for those pieces here, under the ghost, so the fade never reveals the old ink or none.
            Controls.ThemeMotif.FinishComposes();

            if (ghost == null)
            {
                // The ghost's parent, not menuRoot: a theme swap rebuilds the card template and
                // moves the ghost into the new root (RebuildFlyoutCards).
                if (menuGhost?.Parent is System.Windows.Controls.Panel ghostHost) ghostHost.Children.Remove(menuGhost);
                TimedStep("heavy", heavy);
                // No ghost means no fade and so no clock to hold the frame back to: the swap is
                // already visible, and delaying the border by a dispatcher turn here would create
                // the very mismatch the deferral exists to remove.
                frame?.Invoke();
                return;
            }
            var fade = new DoubleAnimation(1, 0, Anim.Length(Anim.ThemeMs))
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            var g = ghost;
            fade.Completed += (_, _) => RootGrid.Children.Remove(g);
            var mg = menuGhost; var mr = menuRoot;
            // Ordering is the whole trick. This outer callback is queued at Background so it
            // lands BEHIND every Background-deferred refresh the swap itself queued (the
            // ThemeChanged handler's RepaintIcons - dispatcher order is FIFO within one
            // priority). The heavy work then runs here, still under the opaque ghost. The
            // fade is queued LAST, at Loaded - Render priority sits above Loaded, so the
            // recolored frame is guaranteed to have painted under the ghost before it starts
            // to lift. Fading over a half-repainted frame is the flicker this exists to hide.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                (Action)(() =>
                {
                    TimedStep("heavy", heavy);
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                        (Action)(() =>
                        {
                            // The frame goes FIRST and in this same dispatcher slot, so the
                            // window's edge and its interior start changing on one clock. Fade
                            // START rather than fade completion: the start is the instant the
                            // whole window visibly begins to turn over, so the border joining it
                            // there reads as part of the same transition. Held to the end it
                            // would just move the mismatch to the other side of the fade.
                            frame?.Invoke();
                            g.BeginAnimation(OpacityProperty, fade);
                            if (mg != null && mr != null)
                            {
                                // Its own animation instance, same parameters: an Animation
                                // already started on one target cannot be reused on another.
                                var mfade = new DoubleAnimation(1, 0, Anim.Length(Anim.ThemeMs))
                                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                                mfade.Completed += (_, _) => (mg.Parent as System.Windows.Controls.Panel)?.Children.Remove(mg);
                                mg.BeginAnimation(OpacityProperty, mfade);
                            }
                        }));
                }));
        }

        /// <summary>
        /// Run <paramref name="work"/>, and in a DEBUG build print how long it took as
        /// "[theme] &lt;label&gt;: N.N ms" in the debug output. Null work is a no-op and prints
        /// nothing.
        /// </summary>
        /// <remarks>
        /// A theme switch shows the ghost, pauses, then fades. The pause is whatever runs between
        /// the swap and the fade, and there are two candidates sitting in that gap: the
        /// terminal/editor recolor handed to CrossfadeSwap as its heavy work, and the RepaintIcons
        /// the ThemeChanged handler defers to Background priority (MainWindow.xaml.cs). Which of
        /// them dominates is not obvious from reading either one, and guessing is how the wrong
        /// half gets optimized - so both are timed through here and a single theme click prints
        /// the two numbers next to each other.
        ///
        /// Note that neither number accounts for the whole pause. Swapping the palette invalidates
        /// ~150 resource keys across the entire visual tree, and the measure/arrange/render pass
        /// that follows runs at Render priority, ABOVE the Background slot these two occupy, so it
        /// is already spent before either stopwatch starts. If both print near zero, that layout
        /// pass is the remainder and nothing in this file can shorten it.
        ///
        /// The Stopwatch is unconditional while the REPORT is [Conditional("DEBUG")], not the
        /// other way round: a conditional call has its argument expressions compiled out along
        /// with it, so a release build carries no string formatting and no Debug.WriteLine - only
        /// one Stopwatch whose result is never read, which is cheaper than maintaining two code
        /// paths for the same call site.
        /// </remarks>
        private static void TimedStep(string label, Action? work)
        {
            if (work == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            work();
            sw.Stop();
            ReportStep(label, sw.Elapsed.TotalMilliseconds);
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private static void ReportStep(string label, double ms)
            => System.Diagnostics.Debug.WriteLine("[theme] " + label + ": "
                + ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms");

        /// <summary>
        /// Film Grain on or off for every surface (Services/FilmGrain.cs), crossfaded like a theme
        /// switch. Terminals and editors bake their grain into the palette they build, so they are
        /// rebuilt as the heavy work, the same as on a theme change.
        /// </summary>
        private void FilmGrainCheck_Click(object sender, RoutedEventArgs e)
        {
            bool enabled = FilmGrainCheck.IsChecked == true;
            if (enabled == FilmGrain.Enabled) return;
            bool wasOpen = ThemeFlyout is not null && ThemeFlyout.IsOpen;
            CrossfadeSwap(() => FilmGrain.Set(enabled),
                          () => { RefreshTerminalThemes(); RefreshEditorThemes(); },
                          () => ApplyThemeBorder(this));
            ShareTheme();   // SharedTheme.cs
            if (wasOpen)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    (Action)(() => { if (ThemeFlyout is not null && !ThemeFlyout.IsOpen) ThemeFlyout.IsOpen = true; }));
        }

        /// <summary>
        /// Rebuilds the theme and language flyouts' card templates after a theme switch. A
        /// ContextMenu hangs off its button rather than sitting in the window's tree, so a theme
        /// swap reaches its rows but never the card, grain and bevel its template draws: those
        /// kept the first theme the menu was opened under, which put Dark's white text on
        /// 98SE's gray card. Re-applying the template resolves every part against the new theme.
        /// A crossfade ghost riding in the old template root moves over to the new one, so the
        /// open menu still fades rather than snapping.
        /// </summary>
        private void RebuildFlyoutCards()
        {
            foreach (var menu in new[] { ThemeFlyout, LangMenu })
            {
                if (menu?.Template is not { } template) continue;
                Grid? oldRoot = VisualTreeHelper.GetChildrenCount(menu) > 0 ? VisualTreeHelper.GetChild(menu, 0) as Grid : null;
                var ghosts = new List<UIElement>();
                if (oldRoot is not null)
                    foreach (UIElement child in oldRoot.Children)
                        if (child is System.Windows.Controls.Image && System.Windows.Controls.Panel.GetZIndex(child) == 9500) ghosts.Add(child);
                foreach (var ghost in ghosts) oldRoot!.Children.Remove(ghost);
                double at = FindDescendant<ScrollViewer>(menu)?.VerticalOffset ?? 0;
                menu.Template = null;
                menu.Template = template;
                menu.ApplyTemplate();
                if (at > 0) FindDescendant<ScrollViewer>(menu)?.ScrollToVerticalOffset(at);   // where the row just picked is
                if (ghosts.Count > 0 && VisualTreeHelper.GetChildrenCount(menu) > 0 && VisualTreeHelper.GetChild(menu, 0) is Grid newRoot)
                    foreach (var ghost in ghosts) newRoot.Children.Add(ghost);
            }
        }

        private void SelectTheme(Theme theme)
        {
            // Opening the menu checks the current theme's radio, which lands here. That is not a
            // pick, and saving it would write this window's theme over another one's.
            if (theme == ThemeManager.Current) return;
            bool wasOpen = ThemeFlyout is not null && ThemeFlyout.IsOpen;
            // A shell resolves its colors ONCE, when its palette is built - it has to, since
            // it paints thousands of cells a frame and cannot carry a DynamicResource per
            // cell. So a theme switch has to tell it to rebuild, or every open terminal
            // keeps the colors of the theme it was opened under (TerminalTabs.cs). Passed as
            // CrossfadeSwap's HEAVY work so it runs under the opaque ghost and the fade only
            // starts after it has painted - deferring it at Background priority on its own
            // put it AFTER the fade's start and it snapped in mid-fade.
            //
            // ApplyThemeBorder retints the DWM frame border to the new palette. It is passed as
            // CrossfadeSwap's FRAME work rather than called here, because "here" is the moment
            // CrossfadeSwap returns and CrossfadeSwap only QUEUES - so calling it inline flipped
            // the window's outline to the new accent while the whole interior was still frozen on
            // the ghost, a second before the fade started. The border is non-client, painted by
            // DWM outside the WPF tree, so no ghost can cover it; holding it to the fade's clock
            // is the only way it changes with everything else.
            CrossfadeSwap(() => ThemeManager.Apply(theme),
                          () => { RefreshTerminalThemes(); RefreshEditorThemes(); },
                          () => ApplyThemeBorder(this));
            // Corner preference is owned here too: 98SE squares even a floating window, so
            // switching INTO or OUT OF a flat theme has to re-evaluate it, not just a state
            // change. Same call KillerNotes makes from its own theme switch.
            // Deliberately NOT deferred alongside the border above: this changes the window's
            // SHAPE, not a color, and only ever moves on a switch into or out of a flat theme -
            // and the shape has to be settled before the ghost is faded over it, or the corner
            // the DWM clips away changes underneath a picture that already has it drawn in.
            ApplyWindowCorners(this, rounded: WindowState == WindowState.Normal);
            // Radios are already synced by WPF's GroupName. The right-side accent strip is the
            // only secondary picker and owns both its family repaint and slide animation.
            UpdateAccentStrip(animate: true);
            ShareTheme();   // SharedTheme.cs

            // Intentionally leave the flyout open so the user can try another theme right away,
            // same as PDF - a theme swap's side effects can knock the popup closed behind our
            // back, so check once layout settles and quietly reopen it in place if that happened.
            if (wasOpen)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    (Action)(() => { if (ThemeFlyout is not null && !ThemeFlyout.IsOpen) ThemeFlyout.IsOpen = true; }));
        }

        private void AccentStripDot_Click(object sender, MouseButtonEventArgs e) => HandleAccentDot(sender, _stripFamily);

        private void HandleAccentDot(object sender, Theme family)
        {
            if (sender is not FrameworkElement fe || fe.Tag is not string tag) return;
            if (!Enum.TryParse<Accent>(tag, out var accent)) return;
            // The frame too: in Bruised, Exposure and Sepulchre the accent colors the whole window.
            CrossfadeSwap(() => ThemeManager.ApplyAccent(family, accent),
                          () => { RefreshTerminalThemes(); RefreshEditorThemes(); },
                          () => ApplyThemeBorder(this));
            RingAccentStrip();
            ShareTheme();   // SharedTheme.cs
        }

        private void ThemeButton_Click(object sender, RoutedEventArgs e)
        {
            UpdateThemeSwatchSelection();               // radios + accent dots to live state
            UpdateAccentStrip(animate: false);           // snap to state, no slide on open
            ToggleRailFlyout(ThemeFlyout);
        }

        private void UpdateThemeSwatchSelection()
        {
            var cur = ThemeManager.Current;
            ThemeDarkRadio.IsChecked      = cur == Theme.Dark;
            ThemeLightRadio.IsChecked     = cur == Theme.Light;
            ThemeHCRadio.IsChecked        = cur == Theme.Black;
            Theme98SERadio.IsChecked      = cur == Theme.SE98;
            ThemeTrashPolkaRadio.IsChecked = cur == Theme.TrashPolka;
            ThemeExposureRadio.IsChecked  = cur == Theme.Exposure;
            ThemeBruisedRadio.IsChecked   = cur == Theme.Bruised;
            ThemeDecayRadio.IsChecked     = cur == Theme.Decay;
            ThemeMourningRadio.IsChecked  = cur == Theme.Mourning;
            ThemeSepulchreRadio.IsChecked = cur == Theme.Sepulchre;
            ThemeDeliriumRadio.IsChecked  = cur == Theme.Delirium;
            FilmGrainCheck.IsChecked      = FilmGrain.Enabled;
            FilmGrainCheck.ToolTip        = KillerFamily.Layout.ShortcutHints.WithHint(Loc("Str_Theme_FilmGrain"),
                Loc("Str_Key_Alt") + "+" + Loc("Str_Key_Shift") + "+G");   // German reads Alt+Umschalt+G
            SyncSharedThemeCheck();   // SharedTheme.cs
            if (ThemeFlyout.IsOpen) RingAccentStrip();
        }

        private static readonly (Accent Accent, string Hex)[] DarkStripColors =
            [(Accent.Red, "#DD504B"), (Accent.Orange, "#E8962C"), (Accent.Yellow, "#EAD900"), (Accent.Green, "#1EA54C"),
             (Accent.Teal, "#1FB8A8"), (Accent.Blue, "#4580D9"), (Accent.Purple, "#B982E3"), (Accent.Magenta, "#FF52C9")];
        private static readonly (Accent Accent, string Hex)[] LightStripColors =
            [(Accent.Red, "#FF6F61"), (Accent.Orange, "#FF9F33"), (Accent.Yellow, "#FFE81A"), (Accent.Green, "#6BE45C"),
             (Accent.Teal, "#38DCCB"), (Accent.Blue, "#5CC4FF"), (Accent.Purple, "#BB80FF"), (Accent.Magenta, "#FF7AD0")];
        private static readonly (Accent Accent, string Hex)[] BlackStripColors =
            [(Accent.Red, "#FF2929"), (Accent.Orange, "#FF910A"), (Accent.Yellow, "#FFEB00"), (Accent.Green, "#00FF66"),
             (Accent.Teal, "#0AFFE7"), (Accent.Blue, "#298DFF"), (Accent.Purple, "#B829FF"), (Accent.Magenta, "#FF2BBD")];
        // 98SE order differs from the other three families on purpose: blue first because navy
        // is the default 98SE accent, then the rest in KillerNotes' SE98Accents order - the
        // family reference for the Win98 swatch row.
        private static readonly (Accent Accent, string Hex)[] SE98StripColors =
            [(Accent.Blue, "#000080"), (Accent.Teal, "#008080"), (Accent.Green, "#006000"),
             (Accent.Orange, "#A05000"), (Accent.Yellow, "#EAD900"), (Accent.Red, "#800000"), (Accent.Purple, "#5A376E"), (Accent.Magenta, "#750052")];
        // Blood, Ember, Yellow, Moss, Teal, Cobalt, Violet, Rose.
        private static readonly (Accent Accent, string Hex)[] TrashPolkaStripColors =
            [(Accent.Red, "#D7263D"), (Accent.Orange, "#EE7B22"), (Accent.Yellow, "#EED500"), (Accent.Green, "#7A9A3A"),
             (Accent.Teal, "#1E9A96"), (Accent.Blue, "#3A6FD0"), (Accent.Purple, "#8A4CC2"), (Accent.Magenta, "#E4588E")];
        private static readonly (Accent Accent, string Hex)[] ExposureStripColors =
            [(Accent.Red, "#E64843"), (Accent.Orange, "#F26727"), (Accent.Yellow, "#F2A218"), (Accent.Green, "#46B855"),
             (Accent.Teal, "#39BDB8"), (Accent.Blue, "#50A2EB"), (Accent.Purple, "#B770E0"), (Accent.Magenta, "#EB50A2")];

        private static readonly (Accent Accent, string Hex)[] BruisedStripColors =
            [(Accent.Red, "#CC1A2B"), (Accent.Orange, "#E3701D"), (Accent.Yellow, "#EDD22E"), (Accent.Green, "#138A42"),
             (Accent.Teal, "#1A8888"), (Accent.Blue, "#1A7DB0"), (Accent.Purple, "#991FE8"), (Accent.Magenta, "#C63288")];

        internal static (Accent Accent, string Hex)[] StripColorsFor(Theme family) => family switch
        {
            Theme.Light => LightStripColors,
            Theme.Black => BlackStripColors,
            Theme.SE98 => SE98StripColors,
            Theme.TrashPolka => TrashPolkaStripColors,
            Theme.Exposure => ExposureStripColors,
            Theme.Bruised => BruisedStripColors,
            _ => DarkStripColors,
        };

        private Theme _stripFamily = Theme.Dark;
        private bool _stripOpen;
        // 7 gap from the divider, the 26px pill and its 2px right margin, with no slack, so the
        // pill's right edge lands 8px inside the card.
        private const double AccentStripWidth = 35;
        private Controls.CutFace[] StripDots =>
            [AccentStripDot0, AccentStripDot1, AccentStripDot2, AccentStripDot3, AccentStripDot4, AccentStripDot5, AccentStripDot6, AccentStripDot7];

        // Each pill shows its accent the way a selection does: the palette's own SelectionBg
        // gradient, read from that accent's theme file. 98SE keeps its flat Win98 swatches.
        private static readonly Dictionary<(Theme, Accent), Brush> AccentStripBrushes = [];

        internal static Brush AccentStripBrush(Theme family, Accent accent, string flatHex)
        {
            if (AccentStripBrushes.TryGetValue((family, accent), out var cached)) return cached;
            Brush brush;
            if (family == Theme.SE98)
                brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(flatHex));
            else
            {
                // The accent a family bakes into its base palette has no overlay of its own.
                string path = accent.ToString() == ThemeAccentRules.BakedAccent(family.ToString())
                    ? $"Themes/{family}.xaml"
                    : $"Themes/Accents/{family}/{accent}.xaml";
                var palette = new ResourceDictionary
                {
                    Source = new Uri($"/KillerShell;component/{path}", UriKind.Relative)
                };
                // Bruised selects in a cream that is the same in most of its colors, and Mourning in a second color. So there a pill shows the color itself,
                // shaded as a selection is (KillerUI's Controls/ThemePicker.cs).
                if ((family == Theme.Bruised ? palette["SelectionAccent"] : family == Theme.Mourning ? palette["TableHeadPaperBrush"] : null) is SolidColorBrush { Color: var own })
                    brush = new LinearGradientBrush(own, Color.FromRgb((byte)(own.R * 0.84), (byte)(own.G * 0.84), (byte)(own.B * 0.84)), new Point(0, 0), new Point(0, 1));
                // Delirium selects in a second color too, and its windows go from one color to another. A pill shows both, from top to bottom.
                else if (family == Theme.Delirium && palette["BackgroundBrush"] is LinearGradientBrush ground)
                    brush = new LinearGradientBrush(new GradientStopCollection(ground.GradientStops.Select(stop => new GradientStop(stop.Color, stop.Offset))), new Point(0, 0), new Point(0, 1));
                else brush = ((Brush)palette["SelectionBg"]).CloneCurrentValue();
            }
            brush.Freeze();
            AccentStripBrushes[(family, accent)] = brush;
            return brush;
        }

        private bool _stripHoverWired;

        // The pills lift a little under the mouse (KillerNotes). The dots are declared in
        // MainWindow.xaml, so the transform and the hover hooks are attached once, here.
        private void WireAccentStripHover()
        {
            if (_stripHoverWired) return;
            _stripHoverWired = true;
            foreach (var dot in StripDots)
            {
                dot.Stands = true;
                dot.RenderTransformOrigin = new Point(0.5, 0.5);
                dot.RenderTransform = new ScaleTransform();
                dot.MouseEnter += (_, _) => RingAccentStrip();
                dot.MouseLeave += (_, _) => RingAccentStrip();
            }
        }

        private void PopulateAccentStrip(Theme family)
        {
            WireAccentStripHover();
            var colors = StripColorsFor(family);
            var dots = StripDots;
            for (int i = 0; i < dots.Length; i++)
            {
                dots[i].Background = AccentStripBrush(family, colors[i].Accent, colors[i].Hex);
                dots[i].Tag = colors[i].Accent.ToString();
            }
            _stripFamily = family;
            RingAccentStrip();
        }

        private void RingAccentStrip()
        {
            if (AccentStrip is null) return;
            var ring = TryFindResource("TextBrush") as Brush ?? Brushes.White;
            var chosen = ThemeManager.AccentChoiceFor(_stripFamily);
            foreach (var dot in StripDots)
            {
                bool selected = dot.Tag is string tag && Enum.TryParse<Accent>(tag, out var accent) && accent == chosen;
                dot.BorderBrush = dot.IsMouseOver || selected ? ring : Brushes.Transparent;
                bool pop = dot.IsMouseOver && _stripFamily != Theme.SE98;
                if (dot.RenderTransform is ScaleTransform scale)
                {
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                        new DoubleAnimation(pop ? 1.06 : 1, Anim.Length(Anim.HoverMs)));
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                        new DoubleAnimation(pop ? 1.03 : 1, Anim.Length(Anim.HoverMs)));
                }
            }
        }

        private void UpdateAccentStrip(bool animate)
        {
            var current = ThemeManager.Current;
            bool show = ThemeManager.SupportsAccents(current);
            if (show)
            {
                if (animate && _stripOpen && _stripFamily != current)
                {
                    var target = current;
                    var fadeOut = new DoubleAnimation(1, 0, Anim.Length(Anim.FadeMs / 2));
                    fadeOut.Completed += (_, _) =>
                    {
                        PopulateAccentStrip(target);
                        AccentStrip.BeginAnimation(OpacityProperty,
                            new DoubleAnimation(0, 1, Anim.Length(Anim.FadeMs / 2)));
                    };
                    AccentStrip.BeginAnimation(OpacityProperty, fadeOut);
                }
                else PopulateAccentStrip(current);
            }
            SlideAccentStrip(show, animate);
        }

        private void SlideAccentStrip(bool show, bool animate)
        {
            if (show == _stripOpen && animate) return;
            _stripOpen = show;
            AccentStripHost.BeginAnimation(WidthProperty, null);
            if (!animate || !Motion.Slides)
            {
                AccentStripHost.Width = show ? AccentStripWidth : 0;
                return;
            }
            double from = double.IsNaN(AccentStripHost.Width) ? AccentStripHost.ActualWidth : AccentStripHost.Width;
            var animation = new DoubleAnimation(from, show ? AccentStripWidth : 0,
                Anim.Length(Anim.TileMs))
            {
                EasingFunction = Anim.SlideEase
            };
            animation.Completed += (_, _) =>
            {
                AccentStripHost.BeginAnimation(WidthProperty, null);
                AccentStripHost.Width = _stripOpen ? AccentStripWidth : 0;
            };
            AccentStripHost.BeginAnimation(WidthProperty, animation);
        }

        /// <summary>
        /// Shared open/close for the rail's ContextMenu flyouts (Theme, Language) - PDF's
        /// RailFlyouts.cs ToggleRailFlyout, verbatim. The content pane bounds the window, the
        /// footer and the rail at once, so its bottom-left corner is the one spot a flyout can
        /// hug without covering any of them.
        /// </summary>
        /// <summary>Opens a rail flyout in the pane beside the rail. A menu rises with the button
        /// that opened it; only the big theme and language menus pass no button and take the
        /// pane corner.</summary>
        private void ToggleRailFlyout(ContextMenu menu, UIElement? anchor = null)
        {
            if (menu.IsOpen) { menu.IsOpen = false; return; }

            FlyoutPlacement.UsePane(PaneHost, _treeRight ? SidebarSide.Right : SidebarSide.Left);
            FlyoutPlacement.Attach(menu, anchor);

            menu.IsOpen = true;
            menu.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, Anim.Length())
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
            // Where the window is too low for all of it, it opens at the top, or further down if the language or theme in use would
            // be out of sight.
            FindDescendant<ScrollViewer>(menu)?.ScrollToTop();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, (Action)(() => PickedRow(menu)?.BringIntoView()));
        }

        private static RadioButton? PickedRow(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if ((child is RadioButton { IsChecked: true } row ? row : PickedRow(child)) is { } found) return found;
            }
            return null;
        }
    }
}
