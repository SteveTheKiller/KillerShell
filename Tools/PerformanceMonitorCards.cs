using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using KillerFamily.Accessibility;
using KillerShell.Controls;
// Not "Drop": inside a UIElement that name is the drag-and-drop event.
using CardDrop = KillerShell.Services.DashboardLayout.Drop;

// Moving and minimizing the Performance Monitor's cards: the fourth part of
// PerformanceMonitorControl, beside the counters (PerformanceMonitorControl.cs), the dashboard
// (PerformanceMonitorLayout.cs) and the motion between samples (PerformanceMonitorMotion.cs).
//
// Every box of the top strip and every panel below it is a card. A card is picked up by its
// header line (a summary box by any of it) with the family's grab cursors and dropped on another
// card of the same area: on its left half to go before that card's column, on its right half to
// go after it, and into the empty space at the bottom of a column to stack beneath the last card
// there. The cards make room for it as it moves, gliding into their new places the way a card
// menu's tiles do, so the page always shows where it will land; Escape puts them back. The panels take turns down two columns
// that each flow on their own, so a short card leaves no gap under it, and a column is as wide as
// the heaviest card in it, so the CPU's column is still the wider one. Right-click minimizes a card to its header
// line or restores it, sets a panel to one column or across both, and resets the whole dashboard
// to the designed arrangement. All of it is
// saved as one setting (Services/DashboardLayout.cs), so it comes back after a restart.
namespace KillerShell.Tools
{
    internal sealed partial class PerformanceMonitorControl
    {
        private const string LayoutSetting = "PerformanceLayout";

        /// <summary>One card of the dashboard: the frame that moves, the parts it is picked up
        /// by, and what folds away when it is minimized.</summary>
        private sealed class DashboardCard
        {
            internal DashboardCard(string area, string id, Border frame, FrameworkElement[] handles,
                FrameworkElement? details, IReadOnlyList<MetricTile>? rows = null)
            {
                Area = area;
                Id = id;
                Frame = frame;
                Handles = handles;
                Details = details;
                Rows = rows ?? [];
            }

            internal readonly string Area;
            internal readonly string Id;
            internal readonly Border Frame;
            internal readonly FrameworkElement[] Handles;
            internal readonly FrameworkElement? Details;      // null for a device card, whose rows fold instead
            internal readonly IReadOnlyList<MetricTile> Rows;
            internal double Weight = 2;                       // its column's share of the width, the heaviest card's
            internal bool Folded;
        }

        /// <summary>One place in the dashboard's order as shown: its cards, top to bottom, and the
        /// element that holds them (the card itself when it is alone).</summary>
        private sealed class CardSlot
        {
            internal CardSlot(List<DashboardCard> cards, FrameworkElement host)
            {
                Cards = cards;
                Host = host;
            }

            internal readonly List<DashboardCard> Cards;
            internal readonly FrameworkElement Host;
        }

        private Services.DashboardLayout _layout =
            Services.DashboardLayout.Parse(Services.ThemeManager.GetSetting(LayoutSetting));

        // In the designed order, and as shown.
        private readonly List<DashboardCard> _stripCards = [];
        private readonly List<DashboardCard> _panelCards = [];
        private List<CardSlot> _stripSlots = [];
        private List<CardSlot> _panelSlots = [];
        private Dictionary<string, int> _panelColumns = new(StringComparer.Ordinal);   // the column each panel card is in now
        // Each empty panel column: the element filling it, which column it is, and the last card
        // of its band, which a card dropped there follows in the order.
        private readonly List<(FrameworkElement Zone, int Column, DashboardCard After)> _emptyColumns = [];

        private void ClearCards()
        {
            // A page rebuilt under a carry (the hardware scan finishing) calls the carry off first,
            // so no picture of an old card stays drawn over the new ones.
            EndCardDrag(commit: false);
            ClearDragLeftovers();
            DetachSlots(_summaryStrip.Children);
            DetachPanelRows();
            _stripCards.Clear();
            _panelCards.Clear();
            _stripSlots = [];
            _panelSlots = [];
        }

        private void AddStripCard(DashboardCard card)
        {
            _stripCards.Add(card);
            WireCard(card);
        }

        private void AddPanelCard(DashboardCard card)
        {
            _panelCards.Add(card);
            WireCard(card);
            AddHeightGrip(card);
        }

        /// <summary>Takes a card out of the panels; ArrangePanels then closes the gap.</summary>
        private bool RemovePanelCard(DashboardCard card) => _panelCards.Remove(card);

        /// <summary>The id itself, or the id numbered from #2 when a card already has it: two
        /// adapters of the same model are told apart by their order.</summary>
        private string UniquePanelId(string id)
        {
            string unique = id;
            for (int n = 2; _panelCards.Any(card => card.Id == unique); n++) unique = id + "#" + n;
            return unique;
        }

        private void WireCard(DashboardCard card)
        {
            // Its cut goes by its name, so it is the same after every start and wherever the card is moved to.
            CutTab.SetPlace(card.Frame, (card.Area + card.Id).Aggregate(0, (sum, letter) => (sum * 31 + letter) & 0xFFFFFF));
            foreach (var handle in card.Handles)
            {
                handle.Cursor = DragCursors.Open;
                handle.MouseLeftButtonDown += (_, e) =>
                {
                    _pressedCard = card;
                    _pressedAt = e.GetPosition(this);
                };
            }
            // A double-click anywhere on a card minimizes or restores it, as on a window's title bar.
            card.Frame.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount != 2) return;
                _pressedCard = null;   // the second click of a double-click never starts a drag
                e.Handled = true;
                SetCardFolded(card, !card.Folded);
            };
            // The menu opens from the mouse and from the keyboard (Shift+F10, the Menu key), as the
            // other tool tabs' menus do (ProcessListControl). A card takes focus, Enter or Space
            // minimizes or restores it, and a screen reader hears its title.
            card.Frame.Focusable = true;
            card.Frame.ContextMenuOpening += (_, e) =>
            {
                e.Handled = true;
                ShowCardMenu(card);
            };
            card.Frame.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Space) || Keyboard.Modifiers != ModifierKeys.None) return;
                e.Handled = true;
                SetCardFolded(card, !card.Folded);
            };
            card.Frame.Loaded += (_, _) =>
            {
                if (FirstText(card.Handles[0]) is { } title)
                    System.Windows.Automation.AutomationProperties.SetName(card.Frame, title);
            };
        }

        /// <summary>The first non-empty text in a card's header: its name, for a screen reader.</summary>
        private static string? FirstText(DependencyObject root)
        {
            if (root is TextBlock { Text: { Length: > 0 } text }) return text;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                if (FirstText(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
            return null;
        }

        // ═══════════════════════════════════════════════════════════
        //  ARRANGING
        // ═══════════════════════════════════════════════════════════
        private void ArrangeCards()
        {
            ArrangeStrip();
            ArrangePanels();
        }

        private void ArrangeStrip()
        {
            DetachSlots(_summaryStrip.Children);
            _stripSlots = Slots(Services.DashboardLayout.Strip, _stripCards);
            foreach (var slot in _stripSlots) _summaryStrip.Children.Add(slot.Host);
        }

        /// <summary>Two or three columns that each flow on their own, in the user's order, so a short card
        /// leaves no gap under it: the next card in its column moves up to meet it. A card moved,
        /// added or taken away re-forms the bands; the cards themselves are moved into them, never
        /// rebuilt. A card set to two columns spans a band of its own. A column is as wide as the
        /// heaviest card in it, so the CPU's column is still the wider one.</summary>
        private void ArrangePanels()
        {
            DetachPanelRows();
            _panelSlots = Slots(Services.DashboardLayout.Panels, _panelCards);
            _panelColumns = new Dictionary<string, int>(StringComparer.Ordinal);
            _emptyColumns.Clear();
            _splitBands.Clear();
            // A narrow page: one column, every card in the user's order, one band each. A wide
            // page: three columns rather than two (PanelColumnsFor).
            var bands = _panelColumnCount == 1
                ? _panelSlots.Select(slot => new[] { new List<CardSlot> { slot } }).ToList()
                : Services.DashboardLayout.Bands(_panelSlots, IsWide, PanelColumn, _panelColumnCount);
            foreach (var columns in bands)
            {
                for (int c = 0; c < columns.Length; c++)
                    foreach (var card in columns[c].SelectMany(slot => slot.Cards)) _panelColumns[card.Id] = c;
                var band = new Grid();
                if (columns.Length == 1)
                {
                    band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    band.Children.Add(columns[0][0].Host);
                    _panels.Children.Add(band);
                    continue;
                }
                // The columns are as wide as the user dragged the dividers, the same in every band.
                var split = _layout.Split(columns.Length);
                for (int c = 0; c < columns.Length; c++)
                {
                    // An empty column (a lone card, or every card dragged to the other side) is
                    // weighted like any other card, and its whole height takes a drop, so a card
                    // can always be put back in it.
                    double weight = split?[c] ?? (columns[c].Count == 0 ? 2 : columns[c].SelectMany(slot => slot.Cards).Max(card => card.Weight));
                    band.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star), MinWidth = SplitFloor });
                    if (columns[c].Count == 0)
                    {
                        var zone = new Border { Background = Brushes.Transparent, MinHeight = 48 };
                        SetColumn(zone, c);
                        band.Children.Add(zone);
                        _emptyColumns.Add((zone, c, columns.Last(other => other.Count > 0)[^1].Cards[^1]));
                        continue;
                    }
                    // Stretched to the band's height, so the room under its last card belongs to
                    // the column and a card can be dropped into it (FindDropTarget).
                    var column = new StackPanel { Orientation = Orientation.Vertical, Background = Brushes.Transparent };
                    foreach (var slot in columns[c]) column.Children.Add(slot.Host);
                    SetColumn(column, c);
                    band.Children.Add(column);
                }
                for (int c = 0; c < columns.Length - 1; c++) band.Children.Add(SplitGrip(band, c));
                _splitBands.Add(band);
                _panels.Children.Add(band);
            }
            foreach (var card in _panelCards) ApplyHeight(card);
        }

        private bool IsWide(CardSlot slot) => slot.Cards.Any(card => _layout.IsWide(card.Area, card.Id));

        private int? PanelColumn(CardSlot slot) => _layout.Column(Services.DashboardLayout.Panels, slot.Cards[0].Id);

        /// <summary>The panels as they would look with these slots in these columns: two drops that
        /// give the same picture are the same drop, whatever they do to the order between columns.</summary>
        private string PanelPicture(IReadOnlyList<IReadOnlyList<string>> slots, IReadOnlyDictionary<string, int> columns)
            => string.Join("|", Services.DashboardLayout.Bands(slots,
                    slot => slot.Any(id => _layout.IsWide(Services.DashboardLayout.Panels, id)),
                    slot => columns.TryGetValue(slot[0], out int c) ? c : null, _panelColumnCount)
                .Select(band => string.Join("/", band.Select(column => string.Join(",", column.Select(slot => string.Join("+", slot)))))));

        /// <summary>
        /// The user's slots for these cards, each with the element that holds it. A card alone is
        /// its own host. A stack is a grid that gives every card its own height, top to bottom.
        /// </summary>
        private List<CardSlot> Slots(string area, List<DashboardCard> cards)
        {
            var byId = cards.ToDictionary(card => card.Id, StringComparer.Ordinal);
            var slots = new List<CardSlot>();
            var seen = new HashSet<string>(StringComparer.Ordinal);   // a card is shown once, whatever the saved order says
            foreach (var ids in _layout.Slots(area, cards.Select(card => card.Id)))
            {
                var stack = ids.Where(seen.Add).Select(id => byId[id]).ToList();
                if (stack.Count == 0) continue;
                foreach (var card in stack)
                {
                    ApplyFold(card);
                    SetRow(card.Frame, 0);
                    SetColumn(card.Frame, 0);
                }
                if (stack.Count == 1)
                {
                    slots.Add(new CardSlot(stack, stack[0].Frame));
                    continue;
                }

                var host = new Grid();
                for (int i = 0; i < stack.Count; i++)
                {
                    // In the strip the last box of a stack still fills its cell, so the strip
                    // reads as one row; a panel column has no height to fill.
                    bool fills = i == stack.Count - 1 && area == Services.DashboardLayout.Strip;
                    host.RowDefinitions.Add(new RowDefinition { Height = fills ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                    SetRow(stack[i].Frame, i);
                    host.Children.Add(stack[i].Frame);
                }
                slots.Add(new CardSlot(stack, host));
            }
            return slots;
        }

        // A card can belong to one parent at a time, so the old bands, columns and stacks let go
        // of them first. Every Panel under _panels is one of those; a card itself is a Border.
        private void DetachPanelRows() => DetachSlots(_panels.Children);

        private static void DetachSlots(UIElementCollection hosts)
        {
            foreach (var holder in hosts.OfType<Panel>()) DetachSlots(holder.Children);
            hosts.Clear();
        }

        private List<CardSlot> SlotsOf(string area)
            => area == Services.DashboardLayout.Strip ? _stripSlots : _panelSlots;

        private static List<List<string>> Ids(List<CardSlot> slots)
            => slots.Select(slot => slot.Cards.Select(card => card.Id).ToList()).ToList();

        // ═══════════════════════════════════════════════════════════
        //  MINIMIZING
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// A minimized card keeps its header line: the icon, the name and the live number. A panel
        /// keeps its own height either way rather than stretching to the column beside it, and the
        /// next card in its column moves up to meet it. The top strip's open boxes still share one
        /// height, so the strip reads as one row.
        /// </summary>
        private void ApplyFold(DashboardCard card)
        {
            bool folded = _layout.IsFolded(card.Area, card.Id);
            card.Folded = folded;
            card.Frame.VerticalAlignment = folded || card.Area == Services.DashboardLayout.Panels
                ? VerticalAlignment.Top : VerticalAlignment.Stretch;
            card.Details?.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            foreach (var row in card.Rows)
            {
                row.Folded = folded;
                ApplyRowVisibility(row);   // PerformanceMonitorLayout.cs
            }
            if (_heightGrips.TryGetValue(card, out var grip)) grip.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SetCardFolded(DashboardCard card, bool folded)
        {
            ReloadLayout();
            _layout.SetFolded(card.Area, card.Id, folded);
            SaveLayout();
            ApplyFold(card);
        }

        private void SetCardWide(DashboardCard card, bool wide)
        {
            ReloadLayout();
            _layout.SetWide(card.Area, card.Id, wide);
            SaveLayout();
            ArrangePanels();
        }

        private void ResetLayout()
        {
            _layout.Reset();
            SaveLayout();
            ArrangeCards();
        }

        /// <summary>
        /// Each window has its own Performance tab and one saved layout between them: a change
        /// starts from what is saved, so it does not write back an older copy over a change made
        /// in another window since.
        /// </summary>
        private void ReloadLayout() => _layout = Services.DashboardLayout.Parse(Services.ThemeManager.GetSetting(LayoutSetting));

        private void SaveLayout() => Services.ThemeManager.SetSetting(LayoutSetting, _layout.Serialize());

        // Icon glyphs sit in the Private Use Area. Written as numbers, because editors and tools
        // drop or rewrite those characters when they appear literally in source.
        private const char FirstIconGlyph = (char)0xE000;
        private const char LastIconGlyph = (char)0xF8FF;

        private void ShowCardMenu(DashboardCard card)
        {
            var menu = KillerShell.Controls.CardMenus.TileCard();
            menu.PlacementTarget = card.Frame;
            // E921 and E923: the window's own Minimize and Restore glyphs (MainWindow.xaml,
            // Chrome.cs), because these do the same to a card.
            var fold = KillerShell.Controls.CardMenus.Tile("fold", card.Folded ? 0xE923 : 0xE921,
                card.Folded ? "Str_Menu_Restore" : "Str_Menu_Minimize", null, null, () => SetCardFolded(card, !card.Folded));
            // The top strip is always one row and is laid out by dragging alone, so its boxes only
            // minimize: the menu is that one tile, with no heading and no empty columns beside it.
            if (card.Area != Services.DashboardLayout.Panels)
            {
                menu.MinWidth = menu.MaxWidth = KillerShell.Controls.CardMenus.TileWidth / KillerShell.Controls.CardMenus.TileColumns + 44;
                menu.Items.Add(KillerFamily.Controls.CardBuilder.Slot(KillerFamily.Controls.CardBuilder.TileGroups(menu,
                    KillerShell.Controls.CardMenus.Loc("Str_Card_Actions"), new[] { new[] { fold } }, 1), new Thickness(0)));
                KillerShell.Controls.CardMenus.WatchKeyboardStart(menu);
                menu.IsOpen = true;
                return;
            }
            // The card names the dashboard card it acts on with that card's own heading: the
            // first text in its drag handle that is not an icon glyph ("AMD Ryzen 7", "Network 0").
            string title = card.Handles.SelectMany(TextsIn)
                .FirstOrDefault(text => text.Length > 1 && !text.All(ch => ch >= FirstIconGlyph && ch <= LastIconGlyph)) ?? card.Id;
            var head = KillerShell.Controls.CardMenus.Slot();
            head.Tag = "cardhead";
            KillerShell.Controls.CardMenus.SetHeader(head, null, title, string.Empty);
            menu.Items.Add(head);
            KillerShell.Controls.CardMenus.WatchKeyboardStart(menu);
            // The panels below the strip also choose a width and reset the page.
            const bool panel = true;
            bool wide = _layout.IsWide(card.Area, card.Id);
            menu.Items.Add(KillerShell.Controls.CardMenus.Tiles(menu, new[]
            {
                fold,
                KillerShell.Controls.CardMenus.Tile("onecolumn", 0xE739, "Str_Perf_OneColumn", null, null,
                    () => { if (wide) SetCardWide(card, false); }, panel, on: panel && !wide),
                // Across every column the page shows: two, or three on a wide page.
                KillerShell.Controls.CardMenus.Tile("multicolumn", 0xE8A9, "Str_Perf_MultiColumn", null, null,
                    () => { if (!wide) SetCardWide(card, true); }, panel, on: wide),
            }, new[]
            {
                // E777: the app's "start over" glyph, as Processes' Restart uses it.
                KillerShell.Controls.CardMenus.Tile("resetlayout", 0xE777, "Str_Perf_ResetLayout", null, null, ResetLayout, !_layout.IsDefault),
            }));
            menu.IsOpen = true;
        }

        private static IEnumerable<string> TextsIn(DependencyObject root)
        {
            if (root is TextBlock block && !string.IsNullOrWhiteSpace(block.Text)) yield return block.Text.Trim();
            int count = root is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(root) : 0;
            for (int i = 0; i < count; i++)
                foreach (var text in TextsIn(VisualTreeHelper.GetChild(root, i))) yield return text;
        }

        // ═══════════════════════════════════════════════════════════
        //  DRAGGING
        // ═══════════════════════════════════════════════════════════
        private DashboardCard? _pressedCard;   // the button went down on its handle
        private Point _pressedAt;
        private bool _cardDragging;
        private DashboardCard? _carriedCard;   // the card being carried, from pickup to drop
        // While a card is carried, _layout is a copy that every new landing spot is applied to, so
        // the page shows the drop before it happens; _savedLayout is the one a called-off drag
        // goes back to.
        private Services.DashboardLayout? _savedLayout;
        private string? _pickupPicture;     // the page as it was when the card was picked up
        private string? _previousPicture;   // the page before the last move, which a jitter would flip back to
        private Point _lastMoveAt;
        private CardGhost? _ghost;
        private AdornerLayer? _ghostLayer;
        private Point _grab;                // where on the card it was picked up

        /// <summary>A move that would undo the last one waits until the pointer has gone this far
        /// from where that move happened. Cards of different heights otherwise trade places on
        /// every mouse move: the one that slid away puts the other one back under the pointer.</summary>
        private const double FlipBackDistance = 24;

        /// <summary>The same glide a card menu's tiles take (CardBuilder Glide).</summary>
        private static Duration GlideTime => Anim.Length(Anim.TileMs);

        /// <summary>The drag runs on the control rather than the card: a card is moved into
        /// another column or band while it is carried, and a capture held by the card would be lost with it.</summary>
        private void WireCardDrag()
        {
            PreviewMouseMove += CardDrag_Move;
            PreviewMouseLeftButtonUp += CardDrag_Up;
            LostMouseCapture += (_, _) => EndCardDrag(commit: false);
            PreviewKeyDown += (_, e) =>
            {
                if (!_cardDragging || e.Key != Key.Escape) return;
                e.Handled = true;
                EndCardDrag(commit: false);
            };
        }

        private void CardDrag_Move(object sender, MouseEventArgs e)
        {
            var card = _cardDragging ? _carriedCard : _pressedCard;
            if (card == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndCardDrag(commit: false); return; }

            Point at = e.GetPosition(this);
            if (!_cardDragging)
            {
                // A click on a header is not a drag until the pointer has really moved.
                if (Math.Abs(at.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(at.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                if (!CaptureMouse()) { _pressedCard = null; return; }
                PickUp(card, at);
            }
            CarryTo(card, at);
        }

        /// <summary>The card stays in the page, dimmed, as the place it will land, and a picture
        /// of it follows the pointer.</summary>
        private void PickUp(DashboardCard card, Point at)
        {
            ClearDragLeftovers();
            _cardDragging = true;
            _carriedCard = card;
            DragCursors.BeginDrag();
            _savedLayout = _layout;
            _layout = Services.DashboardLayout.Parse(_layout.Serialize());
            _pickupPicture = Picture(card.Area);
            _previousPicture = null;
            _grab = TranslatePoint(at, card.Frame);
            _ghostLayer = AdornerLayer.GetAdornerLayer(this);
            if (_ghostLayer != null && CardGhost.Of(card.Frame) is { } image)
            {
                _ghost = new CardGhost(this, image, card.Frame.RenderSize);
                _ghostLayer.Add(_ghost);
                _ghost.MoveTo(at - (Vector)_grab);
            }
            card.Frame.Opacity = 0.35;
        }

        /// <summary>One step of a carry, in this control's coordinates: the picture follows, the
        /// panels scroll near their ends, and the cards make room where the card would land.</summary>
        private void CarryTo(DashboardCard card, Point at)
        {
            if (card.Area == Services.DashboardLayout.Panels) ScrollWhileDragging(TranslatePoint(at, _panelsScroller));
            _ghost?.MoveTo(at - (Vector)_grab);
            if (FindDropTarget(card, at) is { } spot) Preview(card, spot, at);
        }

        // Test hooks: a panel card's carry replayed through the same steps the mouse takes, in this
        // control's coordinates, without a real pointer to capture.
        internal void TestPickUp(string id, Point at, bool strip = false)
        {
            var card = (strip ? _stripCards : _panelCards).First(c => c.Id == id);
            _pressedCard = card;
            _pressedAt = at;
            PickUp(card, at);
        }

        internal void TestCarryTo(Point at)
        {
            if (_carriedCard is { } card) CarryTo(card, at);
        }

        internal void TestDrop(bool commit) => EndCardDrag(commit);

        /// <summary>The picture of the carried card that follows the pointer, for a test.</summary>
        internal ImageSource? TestCarriedPicture => _ghost?.Image;

        /// <summary>The panels as shown, for a test: each band's columns, each column's card ids.</summary>
        internal string TestPanelPicture() => Picture(Services.DashboardLayout.Panels);

        /// <summary>A panel card's bounds, for a test. The top strip has its own cards of the same names.</summary>
        internal Rect? TestCardBounds(string id)
            => _panelCards.FirstOrDefault(c => c.Id == id) is { } card ? BoundsOf(card.Frame, withMargin: false) : null;

        internal Rect? TestStripBounds(string id)
            => _stripCards.FirstOrDefault(c => c.Id == id) is { } card ? BoundsOf(card.Frame, withMargin: false) : null;

        /// <summary>The top strip as shown, for a test: each box's ids, left to right.</summary>
        internal string TestStripPicture() => Picture(Services.DashboardLayout.Strip);

        /// <summary>What a test sees over the page after a drag: the pictures still drawn on it,
        /// and the cards left dimmed.</summary>
        internal (int Ghosts, int Dimmed) TestDragLeftovers()
            => (AdornerLayer.GetAdornerLayer(this)?.GetAdorners(this)?.OfType<CardGhost>().Count() ?? 0,
                _stripCards.Concat(_panelCards).Count(card => card.Frame.Opacity < 1));

        /// <summary>Puts the carried card where it would land, and slides every card that moved
        /// from where it was to its new place.</summary>
        private void Preview(DashboardCard card, DropSpot spot, Point at)
        {
            if (spot.Picture == _previousPicture && (at - _lastMoveAt).Length < FlipBackDistance) return;
            string before = Picture(card.Area);
            var was = FramePositions();
            if (card.Area == Services.DashboardLayout.Strip)
            {
                _layout.Move(card.Area, Ids(_stripSlots), card.Id, spot.Target.Id, spot.Drop);
                ArrangeStrip();
            }
            else
            {
                _layout.MoveInColumn(card.Area, Ids(_panelSlots), _panelColumns, card.Id, spot.Target.Id, spot.Drop, spot.Column);
                ArrangePanels();
            }
            _previousPicture = before;
            _lastMoveAt = at;
            Glide(was);
        }

        /// <summary>The page as shown, as text: two that match look the same.</summary>
        private string Picture(string area) => area == Services.DashboardLayout.Strip
            ? StripPicture(Ids(_stripSlots))
            : PanelPicture(Ids(_panelSlots), _panelColumns);

        private static string StripPicture(IReadOnlyList<IReadOnlyList<string>> slots)
            => string.Join("|", slots.Select(slot => string.Join("+", slot)));

        /// <summary>Where every card is drawn now, a card still gliding counted where it is.</summary>
        private Dictionary<Border, Point> FramePositions()
        {
            var at = new Dictionary<Border, Point>();
            foreach (var card in _stripCards.Concat(_panelCards))
                if (card.Frame.IsVisible && card.Frame.IsDescendantOf(this)) at[card.Frame] = card.Frame.TranslatePoint(new Point(), this);
            return at;
        }

        /// <summary>Every card that moved slides from where it was drawn to its new place.</summary>
        private void Glide(Dictionary<Border, Point> was)
        {
            foreach (var card in _stripCards.Concat(_panelCards)) card.Frame.RenderTransform = Transform.Identity;
            UpdateLayout();
            if (!KillerShell.Services.Motion.Slides) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            foreach (var card in _stripCards.Concat(_panelCards))
            {
                if (!was.TryGetValue(card.Frame, out var from) || !card.Frame.IsVisible || !card.Frame.IsDescendantOf(this)) continue;
                var now = card.Frame.TranslatePoint(new Point(), this);
                double dx = from.X - now.X, dy = from.Y - now.Y;
                if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5) continue;
                var shift = new TranslateTransform(dx, dy);
                card.Frame.RenderTransform = shift;
                shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, GlideTime) { EasingFunction = ease });
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, GlideTime) { EasingFunction = ease });
            }
        }

        private void CardDrag_Up(object sender, MouseButtonEventArgs e)
        {
            if (!_cardDragging) { _pressedCard = null; return; }
            e.Handled = true;
            EndCardDrag(commit: true);
        }

        /// <summary>Takes every picture of a carried card off the page and puts every card back at
        /// full strength, whatever cut the last drag short.</summary>
        private void ClearDragLeftovers()
        {
            if (AdornerLayer.GetAdornerLayer(this) is { } layer && layer.GetAdorners(this) is { } adorners)
                foreach (var ghost in adorners.OfType<CardGhost>()) layer.Remove(ghost);
            _ghost = null;
            _ghostLayer = null;
            foreach (var each in _stripCards.Concat(_panelCards)) each.Frame.Opacity = 1;
        }

        /// <summary>
        /// A drop keeps the page as it is shown: the order and columns on screen are written over
        /// what is saved now, which another window may have changed since the pickup, so its
        /// minimized and widened cards stay as that window left them. Called off (Escape, the
        /// capture lost, the tab closed), the cards slide back to where they were.
        /// </summary>
        private void EndCardDrag(bool commit)
        {
            // The carried card is kept apart from the pressed one: a double-click's second press
            // clears the pressed card, and the carry still has to end.
            var card = _carriedCard;
            bool dragging = _cardDragging;
            // Cleared first: releasing the capture raises LostMouseCapture, which lands back here.
            _pressedCard = null;
            _carriedCard = null;
            _cardDragging = false;
            if (card == null || !dragging) return;

            ClearDragLeftovers();
            DragCursors.EndDrag();
            if (IsMouseCaptured) ReleaseMouseCapture();

            bool panels = card.Area == Services.DashboardLayout.Panels;
            var shown = Ids(SlotsOf(card.Area));
            var columns = new Dictionary<string, int>(_panelColumns, StringComparer.Ordinal);
            bool moved = Picture(card.Area) != _pickupPicture;
            _layout = _savedLayout ?? _layout;
            _savedLayout = null;
            if (commit && moved)
            {
                ReloadLayout();
                _layout.Adopt(card.Area, shown, panels ? columns : null);
                SaveLayout();
            }
            var was = FramePositions();
            if (panels) ArrangePanels();
            else ArrangeStrip();
            Glide(was);
        }

        /// <summary>
        /// Where the carried card would land. In the top strip, a box's left half drops before it
        /// and its right half after it. In the panels, a card's top half drops above it and its
        /// bottom half below it, in that card's column, and the room under the last card of a
        /// column drops at the bottom of that column. Null where the drop would change nothing,
        /// over the carried card itself included.
        /// </summary>
        private DropSpot? FindDropTarget(DashboardCard card, Point at)
        {
            DashboardCard? target = null;
            var drop = CardDrop.Before;
            var slots = SlotsOf(card.Area);
            bool overCard = false;

            foreach (var other in slots.SelectMany(slot => slot.Cards))
            {
                if (BoundsOf(other.Frame, withMargin: true) is not { } bounds || !bounds.Contains(at)) continue;
                overCard = true;
                if (other != card)
                {
                    target = other;
                    bool later = card.Area == Services.DashboardLayout.Strip
                        ? at.X > bounds.Left + bounds.Width / 2
                        : at.Y > bounds.Top + bounds.Height / 2;
                    drop = later ? CardDrop.After : CardDrop.Before;
                    // A panel lands before or after the whole stack a card is in (a layout saved
                    // before 1.5.2 can still stack panels), so the marker goes on that stack's
                    // top or bottom card, where the card will really land.
                    if (card.Area == Services.DashboardLayout.Panels
                        && slots.FirstOrDefault(slot => slot.Cards.Contains(other)) is { Cards.Count: > 1 } stack)
                        target = later ? stack.Cards[^1] : stack.Cards[0];
                }
                break;
            }

            if (!overCard && card.Area == Services.DashboardLayout.Panels)
            {
                // An empty column has no card to drop on: its whole height takes the drop, and the
                // card follows the band's last card in the order.
                foreach (var (zone, column, after) in _emptyColumns)
                {
                    if (BoundsOf(zone, withMargin: false) is not { } room || !room.Contains(at)) continue;
                    return after == card ? null : Spot(card, after, CardDrop.After, column);
                }
            }

            if (!overCard)
            {
                // From the end: SlotBounds stretches every slot of a panel column down to the
                // column's bottom, so the first one found from the end is the column's last slot.
                for (int i = slots.Count - 1; i >= 0; i--)
                {
                    var slot = slots[i];
                    var last = slot.Cards[^1];
                    if (SlotBounds(slot) is not { } column || !column.Contains(at)) continue;
                    if (BoundsOf(last.Frame, withMargin: true) is { } lastBounds && at.Y > lastBounds.Bottom)
                    {
                        target = last;
                        // A strip box stacks; a panel goes to the bottom of the column, its own slot.
                        drop = card.Area == Services.DashboardLayout.Strip ? CardDrop.Below : CardDrop.After;
                    }
                    break;
                }
            }

            return target == null || target == card ? null : Spot(card, target, drop, null);
        }

        /// <summary>Where a card lands and what the page would look like after it: null when
        /// that is how it looks now.</summary>
        private DropSpot? Spot(DashboardCard card, DashboardCard target, CardDrop drop, int? column)
        {
            var ids = Ids(SlotsOf(card.Area));
            var moved = Services.DashboardLayout.Rearranged(ids, card.Id, target.Id, drop);
            string picture;
            if (card.Area == Services.DashboardLayout.Strip) picture = StripPicture(moved);
            else
            {
                int into = column ?? (_panelColumns.TryGetValue(target.Id, out int c) ? c : 0);
                picture = PanelPicture(moved, Services.DashboardLayout.Placed(_panelColumns, card.Id, into));
            }
            return picture == Picture(card.Area) ? null : new DropSpot(target, drop, column, picture);
        }

        private sealed class DropSpot
        {
            internal DropSpot(DashboardCard target, CardDrop drop, int? column, string picture)
            {
                Target = target;
                Drop = drop;
                Column = column;
                Picture = picture;
            }

            internal readonly DashboardCard Target;
            internal readonly CardDrop Drop;
            internal readonly int? Column;     // an empty panel column, which has no card to drop on
            internal readonly string Picture;  // the page after the drop
        }

        /// <summary>A card's bounds in this control where the layout put it, a card still gliding
        /// counted at its new place, with the gutters around it counted as its own so the spot
        /// does not flicker between two cards.</summary>
        private Rect? BoundsOf(FrameworkElement element, bool withMargin)
        {
            if (!element.IsVisible || !element.IsDescendantOf(this)) return null;
            Rect bounds = element.TransformToAncestor(this).TransformBounds(new Rect(element.RenderSize));
            if (element.RenderTransform is TranslateTransform glide) bounds.Offset(-glide.X, -glide.Y);
            if (!withMargin) return bounds;
            Thickness m = element.Margin;
            return new Rect(bounds.Left - m.Left, bounds.Top - m.Top,
                bounds.Width + m.Left + m.Right, bounds.Height + m.Top + m.Bottom);
        }

        /// <summary>The room a slot was given, in this control. In a panel column that is
        /// everything from the slot's top to the bottom of the column, gap and all.</summary>
        private Rect? SlotBounds(CardSlot slot)
        {
            if (!slot.Host.IsVisible || VisualTreeHelper.GetParent(slot.Host) is not Visual parent || !parent.IsDescendantOf(this))
                return null;
            Rect room = LayoutInformation.GetLayoutSlot(slot.Host);
            if (parent is StackPanel { Orientation: Orientation.Vertical } column)
                room = new Rect(room.Left, room.Top, room.Width, Math.Max(room.Height, column.ActualHeight - room.Top));
            return parent.TransformToAncestor(this).TransformBounds(room);
        }

        // Near the top or bottom of the panels, a carried card scrolls them, so a card can be
        // taken to a place that is out of view.
        private void ScrollWhileDragging(Point inScroller)
        {
            const double edge = 28, step = 14;
            if (inScroller.Y < edge) _panelsScroller.ScrollToVerticalOffset(_panelsScroller.VerticalOffset - step);
            else if (inScroller.Y > _panelsScroller.ActualHeight - edge)
                _panelsScroller.ScrollToVerticalOffset(_panelsScroller.VerticalOffset + step);
        }

        /// <summary>A picture of the carried card, taken when it is picked up, that follows the
        /// pointer over the page. Drawn on the adorner layer, so it never takes the mouse.</summary>
        private sealed class CardGhost : Adorner
        {
            private readonly ImageSource _image;
            private readonly Size _size;
            private Point _at;

            internal ImageSource Image => _image;

            internal CardGhost(UIElement page, ImageSource image, Size size) : base(page)
            {
                _image = image;
                _size = size;
                IsHitTestVisible = false;
            }

            internal void MoveTo(Point at)
            {
                _at = at;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                drawingContext.PushOpacity(0.9);
                drawingContext.DrawImage(_image, new Rect(_at, _size));
                drawingContext.Pop();
            }

            /// <summary>The card as drawn now, at the screen's own scale. Through a VisualBrush, because
            /// RenderTargetBitmap draws an element where it sits in its parent, margin and all. The brush
            /// counts from the parent's corner too, so its box starts at the card's place there.</summary>
            internal static ImageSource? Of(FrameworkElement frame)
            {
                if (frame.ActualWidth < 1 || frame.ActualHeight < 1) return null;
                var dpi = VisualTreeHelper.GetDpi(frame);
                var size = new Size(frame.ActualWidth, frame.ActualHeight);
                var drawn = new DrawingVisual();
                var card = new VisualBrush(frame) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(frame), size) };
                using (var dc = drawn.RenderOpen())
                    dc.DrawRectangle(card, null, new Rect(size));
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                bitmap.Render(drawn);
                bitmap.Freeze();
                return bitmap;
            }
        }
    }
}
