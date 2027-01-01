using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Shell
{
    // Results pane view modes: 0 list (the expandable cards), 1 icons (tile grid), 2 details
    // (flat rows under sortable column headers). Partial of MainWindow.
    //
    // Sorting and filtering are untouched by any of this. Both live on the collection view
    // (Results.cs ApplySort / ApplyFilter), so they keep working across every layout for free -
    // switching view swaps the panel and the template and nothing else.

    /// <summary>
    /// Bindable tile/row/column geometry for ONE pane (FilePane.ViewState). The wrap panel binds
    /// its ItemWidth/ItemHeight here and every tile binds its icon size here, so one property
    /// change resizes the whole grid.
    /// </summary>
    /// <remarks>
    /// Used to be a single app-wide instance, so zooming in one pane zoomed the other
    /// too: every binding in FilePane.xaml pointed at the same
    /// static <c>Current</c>, so tile size, row icon size, density and every dragged column width
    /// were shared by both panes whether you wanted that or not. Each pane now owns its own.
    /// </remarks>
    public sealed class ResultsViewState : INotifyPropertyChanged
    {
        // The sizes the shell can actually serve well. 32 and 48 map to real shell icon sizes;
        // above that comes from the jumbo list (see Services/IconCache.cs).
        public static readonly int[] Steps = [32, 48, 64, 96, 128, 192, 256];

        private int _tileSize = 96;

        public int TileSize
        {
            get => _tileSize;
            set
            {
                int v = Math.Max(Steps[0], Math.Min(Steps[^1], value));
                if (v == _tileSize) return;
                _tileSize = v;
                Notify();
                Notify(nameof(TileWidth));
                Notify(nameof(TileHeight));
            }
        }

        // Room for the art plus two wrapped lines of filename. The width floor keeps small
        // icon sizes from squeezing names down to three characters and an ellipsis.
        //
        // The added number is the horizontal gap between tiles: at 96px art and the Comfortable
        // +16 that is a 112px cell, so icons sit 16px apart. It used to be a flat +44, which
        // spread the grid out with far more air between columns than Explorer uses. Longer
        // names trim sooner as a result - that is the trade, and the tooltip still carries the
        // full path. Density drives it now, so tightening pulls the columns together instead of
        // leaving the same gaps around smaller tiles.
        public double TileWidth  => Math.Max(96, _tileSize + TileExtraW[_density]);

        // The trailing number is everything under the art: the tile's own vertical padding, the
        // gap above the name, and two lines of it. Those three shrink with density, so the cell
        // has to shrink by the same amount or the space just moves from inside the tile to
        // between the rows and nothing looks any tighter.
        public double TileHeight => _tileSize + TileExtraH[_density];

        // ═══════════════════════════════════════════════════════════
        //  ROW ICONS
        // ═══════════════════════════════════════════════════════════
        // Ctrl+wheel is the same gesture in all three views, but a row is a line of text with a
        // picture on it, so it gets its own much shorter ladder: past 64px the icon stops being
        // a marker and starts setting the row height, which is what the tile grid is for. One
        // value drives both row layouts, so a size picked in the cards is still there in
        // details - the way TileSize carries across tabs.
        public static readonly int[] RowIconSteps = [16, 20, 24, 32, 40, 48, 64];

        private int _rowIconSize = 16;

        public int RowIconSize
        {
            get => _rowIconSize;
            set
            {
                int v = Math.Max(RowIconSteps[0],
                                 Math.Min(RowIconSteps[^1], value));
                if (v == _rowIconSize) return;
                _rowIconSize = v;
                Notify();
                Notify(nameof(CardIconSize));
                Notify(nameof(RowIconColumn));
                Notify(nameof(NameHeadRoom));
                Notify(nameof(ListItemWidth));
                Notify(nameof(ListItemHeight));
            }
        }

        /// <summary>The list card's icon: two px up on the details row's, as it always was.</summary>
        public int CardIconSize => _rowIconSize + 2;
        public double ListItemWidth => 220 + _rowIconSize - 16;
        public double ListItemHeight => _rowIconSize + 6;

        /// <summary>
        /// The details row's icon column - the art plus the gap to the name. Duplicated into
        /// DetailsHeader, which has to keep the same width or every row sits off its heading.
        /// </summary>
        public GridLength RowIconColumn => new(_rowIconSize + 10);

        // ═══════════════════════════════════════════════════════════
        //  DETAILS COLUMNS
        // ═══════════════════════════════════════════════════════════
        // EVERY column is a pixel width, and a star FILLER sits after the last one to soak up
        // whatever is left over. That is what a details list is, and copying it exactly is the
        // point: a divider resizes the column to its LEFT and nothing else, and the columns to
        // the right of it simply slide. One drag, one column.
        //
        // The first two attempts made Name a star column so it would absorb, which meant a drag
        // always had to move a SECOND column to keep the arithmetic balanced - and when that
        // second column hit its floor the overflow landed on Name and the whole row shifted
        // sideways. Both times the complaint was the same and correct: something moved that was
        // not the thing being dragged. A filler column has no opinion, so nothing has to.
        //
        // These live here rather than on the tab because the header Grid and every row's Grid
        // need the same values, and a DataTemplate's Grid can only reach a shared source. That
        // is also why the header's ColumnDefinitions and the row template's have to be kept in
        // step by hand (FilePane.xaml says so in both places).

        internal const double ColMinWidth = 44;
        internal const double ColMaxWidth = 900;

        /// <summary>The columns by their Grid.Column, which is also their sort index (SearchTab.SortIndex):
        /// name, location, size, modified, type, created, dimensions, duration, artist, date taken.
        /// Zero is the icon's own column, which nothing here touches.</summary>
        internal const int LastColumn = 10;
        private static readonly double[] DefaultPx = [0, 260, 240, 86, 128, 150, 128, 110, 80, 140, 128];

        private readonly double[] _px = (double[])DefaultPx.Clone();

        // Created is off until asked for, the way Explorer ships it: most listings are read by when
        // a file last changed, and a second date column costs the name its width. The ones read out
        // of the file itself are off because only folders of photos, music or videos fill them.
        private readonly bool[] _shown = [false, true, true, true, true, true, false, false, false, false, false];

        // Every width the header and the rows bind to. A change to any one column's width or
        // visibility can move the others, and only the ones it moves are told.
        private void NotifyColumnWidths()
        {
            var before = _drawn;
            _drawn = Shared();
            for (int i = 1; i <= LastColumn; i++)
                if (before == null || before[i] != _drawn[i]) Notify(WidthNames[i]);
            foreach (var (column, name) in new[] { (4, nameof(ModifiedDayOnly)), (6, nameof(CreatedDayOnly)), (10, nameof(DateTakenDayOnly)) })
            {
                bool dayOnly = _shown[column] && Needs != null && _drawn[column] < Needs.Date - 0.01;
                if (_dayOnly[column] == dayOnly) continue;
                _dayOnly[column] = dayOnly;
                Notify(name);
            }
        }

        // The date columns that have no room for the time (ColumnFit.cs). Their rows show the day and have the rest in a tooltip.
        private readonly bool[] _dayOnly = new bool[LastColumn + 1];
        public bool ModifiedDayOnly  => _dayOnly[4];
        public bool CreatedDayOnly   => _dayOnly[6];
        public bool DateTakenDayOnly => _dayOnly[10];

        private static readonly string[] WidthNames =
        [
            string.Empty, nameof(NameWidth), nameof(LocationWidth), nameof(SizeWidth), nameof(ModifiedWidth), nameof(TypeWidth),
            nameof(CreatedWidth), nameof(DimensionsWidth), nameof(DurationWidth), nameof(ArtistWidth), nameof(DateTakenWidth),
        ];

        // A hidden column is zero wide but its grip is not, and a grip left behind would sit on top
        // of its neighbor's and resize a column nobody can see. So the grip goes with the column.
        private void Show(int column, bool value, string grip, [CallerMemberName] string? name = null)
        {
            if (_shown[column] == value) return;
            _shown[column] = value;
            Notify(name);
            Notify(grip);
            Notify(nameof(ShowsFacts));
            NotifyColumnWidths();
        }

        private Visibility Grip(int column) => _shown[column] ? Visibility.Visible : Visibility.Collapsed;

        // Zero while browsing, where the location repeats the folder you are already standing in
        // on every single row; restored for search results, which is the one case where rows come
        // from different places and the column earns its width. The dragged width is remembered
        // across that, so coming back from a folder listing does not reset it.
        public bool LocationHidden
        {
            get => !_shown[2];
            set => Show(2, !value, nameof(LocationGripVisibility));
        }

        /// <summary>The location column's resize grip, which follows the column out of sight.</summary>
        public Visibility LocationGripVisibility => Grip(2);

        // User-toggleable via the details header's right-click menu (ResultsView.cs
        // DetailsHeader_MouseRightButtonUp, Services/ColumnVisibilityMenu.cs) - unlike
        // LocationHidden above, which the app itself drives by context (browsing vs. search).
        // Name is deliberately NOT toggleable here, the same way Explorer's own column chooser
        // never lets you hide Name: it is the row's identity, not a fact about it.
        public bool SizeVisible       { get => _shown[3];  set => Show(3, value, nameof(SizeGripVisibility)); }
        public bool ModifiedVisible   { get => _shown[4];  set => Show(4, value, nameof(ModifiedGripVisibility)); }
        public bool TypeVisible       { get => _shown[5];  set => Show(5, value, nameof(TypeGripVisibility)); }
        public bool CreatedVisible    { get => _shown[6];  set => Show(6, value, nameof(CreatedGripVisibility)); }
        public bool DimensionsVisible { get => _shown[7];  set => Show(7, value, nameof(DimensionsGripVisibility)); }
        public bool DurationVisible   { get => _shown[8];  set => Show(8, value, nameof(DurationGripVisibility)); }
        public bool ArtistVisible     { get => _shown[9];  set => Show(9, value, nameof(ArtistGripVisibility)); }
        public bool DateTakenVisible  { get => _shown[10]; set => Show(10, value, nameof(DateTakenGripVisibility)); }

        public Visibility SizeGripVisibility       => Grip(3);
        public Visibility ModifiedGripVisibility   => Grip(4);
        public Visibility TypeGripVisibility       => Grip(5);
        public Visibility CreatedGripVisibility    => Grip(6);
        public Visibility DimensionsGripVisibility => Grip(7);
        public Visibility DurationGripVisibility   => Grip(8);
        public Visibility ArtistGripVisibility     => Grip(9);
        public Visibility DateTakenGripVisibility  => Grip(10);

        /// <summary>True while a column is showing that has to be read out of the files (Controls/RowFacts.cs).</summary>
        public bool ShowsFacts => _shown[7] || _shown[8] || _shown[9] || _shown[10];

        // Headings over a details listing: Today, Yesterday, Last week, ... when it is sorted by a
        // date, each type's name when by type, and Small, Medium, Large, ... when by size. Read by
        // ApplySort (Results.cs), which is where a change takes effect - the window listens for
        // these properties and re-sorts the pane's tabs (InitPaneResultsView).
        private bool _dateGroups = true, _typeGroups, _sizeGroups;

        public bool DateGroups { get => _dateGroups; set => SetGroups(ref _dateGroups, value); }
        public bool TypeGroups { get => _typeGroups; set => SetGroups(ref _typeGroups, value); }
        public bool SizeGroups { get => _sizeGroups; set => SetGroups(ref _sizeGroups, value); }

        /// <summary>True while folders show what they hold in the size column (Shell/FolderSizing.cs).</summary>
        public bool FolderSizes { get => _folderSizes; set => SetGroups(ref _folderSizes, value); }
        private bool _folderSizes;

        private void SetGroups(ref bool field, bool value, [CallerMemberName] string? name = null)
        {
            if (field == value) return;
            field = value;
            Notify(name);
        }

        // ── Fitting the columns to the pane ──────────────────────
        // The widths above are what the USER set. What gets drawn is less than that when the
        // pane is too narrow to hold them, so the last column can never be cut off the right
        // edge - the rows do not scroll horizontally, so off the edge means gone, not reachable.
        //
        // ColumnFit says who gives up how much. Nothing is written back, so drag the window back
        // out and the columns return to exactly the widths you set.
        private double _availableWidth;
        private double[]? _drawn;

        /// <summary>Measures what is in the columns. Null in a pane that isn't up yet.</summary>
        internal ColumnNeeds? Needs { get; set; }

        /// <summary>The column the list is sorted by. A date there keeps its time the longest.</summary>
        internal int SortedBy { get; set; }

        /// <summary>Other rows, another sort, another type or another language: what the columns need can be different now.</summary>
        internal void NeedsChanged()
        {
            Needs?.Forget();
            NotifyColumnWidths();
        }

        private static readonly double[] NoNeeds = new double[LastColumn + 1];

        private double[] Shared()
        {
            var set = new double[LastColumn + 1];
            var byHand = new bool[LastColumn + 1];
            for (int i = 1; i <= LastColumn; i++)
            {
                byHand[i] = _px[i] != DefaultPx[i];
                set[i] = !_shown[i] ? 0 : Meant(i);
            }
            bool narrow = _availableWidth > 0 && set.Sum() > _availableWidth;
            return ColumnFit.Share(set, narrow && Needs != null ? Needs.All() : NoNeeds, byHand, _availableWidth, Needs?.Day ?? 0, SortedBy);
        }

        // The width a column has where there is room: a date's own is never less than the longest date.
        private double Meant(int column)
            => ColumnFit.IsDate(column) && Needs != null && _px[column] == DefaultPx[column] ? Math.Max(_px[column], Needs.Date) : _px[column];

        public double AvailableWidth
        {
            set
            {
                if (Math.Abs(_availableWidth - value) < 0.5) return;
                _availableWidth = value;
                NotifyColumnWidths();
            }
        }

        // Whole pixels of the screen, rounded down so that they still fit. The headings and the rows
        // round a fraction in different ways, and by the last column that was two pixels apart.
        private GridLength Fit(int column) => new(Math.Floor((_drawn ??= Shared())[column] * Pixels + 0.001) / Pixels);

        /// <summary>The pixels of the screen in one unit: 1.25 at 125%.</summary>
        internal double Pixels
        {
            get => _pixels;
            set
            {
                if (_pixels == value) return;
                _pixels = value;
                _drawn = null;   // the words have another width there, and each column is rounded to other pixels
                NotifyColumnWidths();
            }
        }
        private double _pixels = 1;

        public GridLength NameWidth       => Fit(1);
        public GridLength LocationWidth   => Fit(2);
        public GridLength SizeWidth       => Fit(3);
        public GridLength ModifiedWidth   => Fit(4);
        public GridLength TypeWidth       => Fit(5);
        public GridLength CreatedWidth    => Fit(6);
        public GridLength DimensionsWidth => Fit(7);
        public GridLength DurationWidth   => Fit(8);
        public GridLength ArtistWidth     => Fit(9);
        public GridLength DateTakenWidth  => Fit(10);

        /// <summary>Set one column's width, clamped. Returns what it actually became.</summary>
        /// <remarks>
        /// Indexed by the column's Grid.Column so the drag handler can carry one number from the
        /// grip's Tag rather than a switch at every call site.
        /// </remarks>
        public double SetColumnWidth(int column, double px)
        {
            px = Math.Max(ColMinWidth, Math.Min(ColMaxWidth, px));
            _px[column] = px;
            NotifyColumnWidths();   // the dragged column, and in a narrow pane the ones it takes room from or gives it to
            return px;
        }

        /// <summary>The width one column is set to, for keeping.</summary>
        public double GetColumnWidth(int column) => _px[column];

        /// <summary>The width one column has on the screen, for seeding a drag.</summary>
        internal double DrawnWidth(int column) => Fit(column).Value;

        /// <summary>Back to the shipped width. Double-clicking a divider does this.</summary>
        public static double DefaultColumnWidth(int column) => DefaultPx[column];

        /// <summary>
        /// What every column EXCEPT <paramref name="column"/> is taking up right now.
        /// </summary>
        /// <remarks>
        /// The drag uses this to stop the columns growing past the pane. Without a ceiling the
        /// last one runs off the right edge and is simply cut off - the rows are not horizontally
        /// scrollable, so anything past the edge is gone rather than reachable. A hidden location
        /// column counts as nothing, which is what it is.
        /// </remarks>
        public double TotalWidthExcept(int column)
        {
            double t = 0;
            for (int i = 1; i <= LastColumn; i++)
                if (i != column) t += DrawnWidth(i);
            return t;
        }

        // ═══════════════════════════════════════════════════════════
        //  DENSITY
        // ═══════════════════════════════════════════════════════════
        // 0 Roomy, 1 Comfortable, 2 Compact, 3 Tight, 4 Minimal. Every view's padding is derived
        // here rather than hardcoded in its template, so one property change retightens all
        // three at once.
        //
        // Exposed as properties on this shared object rather than stamped onto every result the
        // way KillerNotes stamps its notes: KillerShell's list can hold six figures of rows and
        // walking them to set a padding would be absurd, while the templates already bind here
        // for the tile size. Changing a property repaints; nothing is re-listed.
        /// <summary>Number of density levels. The cycle and the status captions both key off it.</summary>
        public const int DensityLevels = 5;

        // Comfortable, not Roomy, is where a fresh install lands: it is the spacing every
        // screenshot and every previous build used, and level 0 exists to go LOOSER than that.
        private int _density = 1;

        public int Density
        {
            get => _density;
            set
            {
                int v = value < 0 ? 0 : value > DensityLevels - 1 ? DensityLevels - 1 : value;
                if (v == _density) return;
                _density = v;

                // Everything derived, in one go. TileHeight is in here because a tighter tile is
                // a SHORTER cell, not just a smaller picture - without it the grid keeps the old
                // row pitch and the padding comes off the inside of an unchanged box.
                Notify();
                Notify(nameof(TilePad));
                Notify(nameof(TileMargin));
                Notify(nameof(TileNamePad));
                Notify(nameof(TileWidth));
                Notify(nameof(TileHeight));
                Notify(nameof(RowPad));
                Notify(nameof(CardPad));
                Notify(nameof(HeaderPad));
                Notify(nameof(NameHeadRoom));
            }
        }

        // The ladder, one row per level, written as tables rather than switch arms: with five
        // levels the point of the numbers is how they step, and a column you can read down
        // catches a value out of order in a way five separate expressions never would.
        //
        // Index: 0 Roomy, 1 Comfortable, 2 Compact, 3 Tight, 4 Minimal.

        // Tiles. The name keeps its two lines at every level - trimming a file name to one line
        // is lost information, which is the opposite of what density is for.
        private static readonly double[] TileExtraW = [30, 16, 12, 8, 4];
        // The level's margins, border and padding below, plus 32 for two whole lines of name.
        private static readonly double[] TileExtraH = [70, 58, 50, 42, 37];

        private static readonly Thickness[] TilePads =
        [
            new(6, 8, 6, 8), new(4, 6, 4, 6), new(3, 4, 3, 4),
            new(2, 2, 2, 2), new(1, 1, 1, 1),
        ];

        private static readonly Thickness[] TileMargins =
        [
            new(6), new(3), new(2), new(1), new(0),
        ];

        private static readonly Thickness[] TileNamePads =
        [
            new(2, 8, 2, 0), new(2, 6, 2, 0), new(2, 4, 2, 0),
            new(2, 2, 2, 0), new(2, 1, 2, 0),
        ];

        public Thickness TilePad     => TilePads[_density];
        public Thickness TileMargin  => TileMargins[_density];
        public Thickness TileNamePad => TileNamePads[_density];

        // Details rows and list cards. The side padding moves with density too, so a tight level
        // wins width as well as height - but the right number never drops below 22, because
        // that gap is what keeps the last column out from under the scrollbar rather than
        // decoration. The left number is shared with the column headers, which is why HeaderPad
        // exists: the two have to step together or every row sits off its own heading.
        private static readonly Thickness[] RowPads =
        [
            new(20, 5, 36, 5), new(14, 3, 30, 3), new(10, 1, 26, 1),
            new(8, 1, 24, 1),  new(6, 0, 22, 0),
        ];

        private static readonly Thickness[] CardPads =
        [
            new(20, 9, 20, 9), new(14, 6, 14, 6), new(10, 4, 10, 4),
            new(8, 3, 8, 3),   new(6, 2, 6, 2),
        ];

        // The header's own vertical padding is fixed - it is a band of type, not a row of
        // results, and letting it shrink would just make the column names harder to hit.
        // On the left it is the row's number and 2: the rows also have the list's own 8, and a
        // heading's words have the 6 of its button. None on the right: the last heading goes on
        // to the end of the rows.
        private static readonly Thickness[] HeaderPads =
        [
            new(22, 1, 0, 1), new(16, 1, 0, 1), new(12, 1, 0, 1),
            new(10, 1, 0, 1), new(8, 1, 0, 1),
        ];

        // The first heading's piece reaches left over the icons, to where the rows' strips begin:
        // the list's 8 and the strip's 2.
        public Thickness NameHeadRoom => new(10 - HeaderPad.Left - RowIconColumn.Value, 3, 2, 1);

        public Thickness RowPad    => RowPads[_density];
        public Thickness CardPad   => CardPads[_density];
        public Thickness HeaderPad => HeaderPads[_density];

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Notify([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    /// <summary>
    /// Attached behavior that puts the right picture in a tile's Image.
    /// <para>
    /// A plain <c>{Binding Icon}</c> cannot do this job. The image depends on two things that
    /// change independently - the file and the current tile size - and containers are recycled,
    /// so the same Image element is handed a different file as the grid scrolls. Setting Source
    /// from a callback on both attached properties covers all of it: a rebind and a size change
    /// look the same from here, and whichever fires last wins.
    /// </para>
    /// </summary>
    public static class TileArt
    {
        public static readonly DependencyProperty PathProperty =
            DependencyProperty.RegisterAttached("Path", typeof(string), typeof(TileArt),
                new PropertyMetadata(null, OnChanged));

        public static readonly DependencyProperty SizeProperty =
            DependencyProperty.RegisterAttached("Size", typeof(int), typeof(TileArt),
                new PropertyMetadata(0, OnChanged));

        // Folders and drives have no extension to key on, so without this the extension-only
        // fast path answers every one of them with the generic unknown-file page. It is what
        // picks up a custom folder icon too, and what makes a drive at This PC look like a
        // drive rather than a document.
        public static readonly DependencyProperty IsDirectoryProperty =
            DependencyProperty.RegisterAttached("IsDirectory", typeof(bool), typeof(TileArt),
                new PropertyMetadata(false, OnChanged));

        public static bool GetIsDirectory(DependencyObject d) => (bool)d.GetValue(IsDirectoryProperty);
        public static void SetIsDirectory(DependencyObject d, bool v) => d.SetValue(IsDirectoryProperty, v);

        // A synced file has no picture until it is downloaded, so it is drawn again when that changes.
        public static readonly DependencyProperty OnlineOnlyProperty =
            DependencyProperty.RegisterAttached("OnlineOnly", typeof(bool), typeof(TileArt),
                new PropertyMetadata(false, OnChanged));

        public static bool GetOnlineOnly(DependencyObject d) => (bool)d.GetValue(OnlineOnlyProperty);
        public static void SetOnlineOnly(DependencyObject d, bool v) => d.SetValue(OnlineOnlyProperty, v);

        /// <summary>The app's own zoom (AppScale.Extras.cs). The window's content has it and hands it down to every
        /// picture inside. Up to the next quarter, because it moves in small steps, and never below 100%.</summary>
        public static readonly DependencyProperty ZoomProperty =
            DependencyProperty.RegisterAttached("Zoom", typeof(double), typeof(TileArt),
                new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits, OnZoomChanged,
                    (_, zoom) => Math.Max(1, Math.Ceiling((double)zoom * 4) / 4)));

        public static double GetZoom(DependencyObject d) => (double)d.GetValue(ZoomProperty);
        public static void   SetZoom(DependencyObject d, double v) => d.SetValue(ZoomProperty, v);

        public static string? GetPath(DependencyObject d) => (string?)d.GetValue(PathProperty);
        public static void   SetPath(DependencyObject d, string? v) => d.SetValue(PathProperty, v);

        public static int  GetSize(DependencyObject d) => (int)d.GetValue(SizeProperty);
        public static void SetSize(DependencyObject d, int v) => d.SetValue(SizeProperty, v);

        /// <summary>The picture this Image is waiting for (Services/FileThumbnails.cs).</summary>
        private static readonly DependencyProperty WaitingProperty =
            DependencyProperty.RegisterAttached("Waiting", typeof(Services.HelperTicket<BitmapSource>), typeof(TileArt));

        /// <summary>A video or a document keeps its ordinary icon until its picture is ready, and for good when
        /// it has none. A tile that has been handed another file by then drops the answer.</summary>
        private static void ShowThumbnail(Image img, string path, int size)
        {
            int px = Services.FileThumbnails.Bucket(size, VisualTreeHelper.GetDpi(img).DpiScaleX * GetZoom(img));
            if (Services.FileThumbnails.Shared.Cached(path, px) is { } known) Show(known);
            Services.HelperTicket<BitmapSource>? ticket = null;
            ticket = Services.FileThumbnails.Shared.Load(path, px, picture => img.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (img.GetValue(WaitingProperty) != ticket) return;
                if (picture != null) Show(picture);
                else { ShowIcon(img, path, size); img.ClearValue(UIElement.EffectProperty); }
            })));
            img.SetValue(WaitingProperty, ticket);

            void Show(ImageSource picture)
            {
                img.Source = picture;
                img.SetResourceReference(UIElement.EffectProperty, "ThumbShadowEffect");
            }
        }

        /// <summary>The screen pixels a tile of this size covers on its monitor. A photo counts the app's zoom too. An icon has a
        /// drawing for its size, and one for another size would be another picture.</summary>
        private static int Pixels(Image img, string path, int size)
            => (int)Math.Ceiling(size * VisualTreeHelper.GetDpi(img).DpiScaleX * (Services.IconCache.IsPhoto(path, GetIsDirectory(img)) ? GetZoom(img) : 1));

        // Picture thumbnails cast a small drop shadow (prints on the surface); file-type
        // icons stay flat. ThumbShadowEffect is built per theme (null on 98SE), so this
        // follows a theme switch on its own - a hard-coded effect here would not.
        private static void ShowIcon(Image img, string path, int size)
        {
            int px = Pixels(img, path, size);
            Draw(img, Services.IconCache.For(path, px, GetIsDirectory(img), size));
            if (!GetOnlineOnly(img) && Services.IconCache.IsPhoto(path, GetIsDirectory(img)))
                img.SetResourceReference(UIElement.EffectProperty, "ThumbShadowEffect");
            else
                img.ClearValue(UIElement.EffectProperty);
        }

        private static void Draw(Image img, ImageSource? picture)
        {
            img.Source = picture;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        }

        /// <summary>A photo being read for a tile.</summary>
        private sealed class Reading { internal volatile bool Dropped; }

        private static readonly DependencyProperty ReadingProperty =
            DependencyProperty.RegisterAttached("Reading", typeof(Reading), typeof(TileArt));

        /// <summary>A photo that hasn't been read at this size is read in the background, because a large one takes long
        /// enough to hold up scrolling. Until then the tile keeps the size it has of the same photo, or shows its type's
        /// icon. A tile that has been handed another file by then drops it.</summary>
        private static void ShowPicture(Image img, string path, int size, bool sameFile)
        {
            int px = Pixels(img, path, size);
            if (!Services.IconCache.NeedsReading(path, px, GetIsDirectory(img), out long written)) { ShowIcon(img, path, size); return; }
            if (!sameFile || img.Source == null)
            {
                Draw(img, Services.IconCache.StandIn(path, px, size, written));
                img.ClearValue(UIElement.EffectProperty);
            }
            var reading = new Reading();
            img.SetValue(ReadingProperty, reading);
            System.Threading.Tasks.Task.Run(() =>
            {
                if (reading.Dropped) return;
                Services.IconCache.ReadPhoto(path, px);
                img.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (reading.Dropped) return;
                    img.ClearValue(ReadingProperty);
                    ShowIcon(img, path, size);
                }));
            });
        }

        /// <summary>A monitor with a higher scale needs a larger picture. The one shown stays until that arrives.</summary>
        private static void OnScaleChanged(object sender, DpiChangedEventArgs e)
        {
            // WPF raises this on a picture's first measure too, with the scale it already had.
            if (e.OldDpi.DpiScaleX != e.NewDpi.DpiScaleX) ReadAgain((Image)sender);
        }

        private static void OnZoomChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Image img || GetPath(img) is not { Length: > 0 } path) return;
            // A tile that a list lets go has no window above it, and nothing to be read for.
            if (DependencyPropertyHelper.GetValueSource(img, ZoomProperty).BaseValueSource == BaseValueSource.Default) return;
            if (Services.IconCache.IsPhoto(path, GetIsDirectory(img)) || Services.FileThumbnails.Wanted(path, GetIsDirectory(img), GetSize(img))) ReadAgain(img);
        }

        private static void ReadAgain(Image img)
        {
            string? path = GetPath(img);
            int size = GetSize(img);
            if (string.IsNullOrEmpty(path) || size <= 0) return;
            StopWaiting(img);
            if (Services.FileThumbnails.Wanted(path!, GetIsDirectory(img), size)) ShowThumbnail(img, path!, size);
            else ShowPicture(img, path!, size, sameFile: true);
        }

        private static void StopWaiting(Image img)
        {
            (img.GetValue(WaitingProperty) as Services.HelperTicket<BitmapSource>)?.Cancel();
            img.ClearValue(WaitingProperty);
            if (img.GetValue(ReadingProperty) is Reading reading) reading.Dropped = true;
            img.ClearValue(ReadingProperty);
        }

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Image img) return;

            StopWaiting(img);
            img.DpiChanged -= OnScaleChanged;
            img.DpiChanged += OnScaleChanged;

            string? path = GetPath(img);
            int     size = GetSize(img);

            if (string.IsNullOrEmpty(path) || size <= 0) { img.Source = null; img.Effect = null; return; }

            // Cheap: the shell icon is cached per extension and per size, so a screen of tiles
            // costs a handful of shell calls no matter how many results there are.
            ShowPicture(img, path!, size, sameFile: e.Property == SizeProperty);

            if (Services.FileThumbnails.Wanted(path!, GetIsDirectory(img), size)) ShowThumbnail(img, path!, size);
        }
    }

    public partial class MainWindow
    {
        /// <summary>
        /// The selected item's full path, in the footer.
        /// </summary>
        /// <remarks>
        /// Every view trims a long name to fit its row or its tile, and the part it trims is
        /// usually the part that tells two files apart - two exports of the same report differ
        /// in the tail, not the head. The footer is the one place in the window sized for an
        /// unbounded string, and ElideFooterStatus cuts it from the FRONT, so what survives a
        /// narrow window is the file name rather than the drive letter.
        ///
        /// A selection dropping to nothing deliberately leaves the line alone. Clearing a
        /// selection is not news, and blanking here would eat the "Done - 3 item(s)" a file
        /// operation just put there.
        /// </remarks>
        internal void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not ListBox list) return;

            // Stands down while a selection is being put back rather than made (Tabs.cs
            // ApplySelectionByPath, and the refill it carries a selection across in Browse.cs).
            // The rows go in one at a time, so this would fire once per row and the last one would
            // leave a file path in the footer on top of the tab status line ActivateTab, or the
            // listing itself, has just restored.
            if (_restoringSelection) return;
            ShowSelectionInFooter(list);
        }

        /// <summary>Picks what wasn't picked in this pane's list and drops what was. The footer and the strip hear of it once.</summary>
        internal void InvertSelection()
        {
            var list = Pane.ResultsList;
            _restoringSelection = true;
            try { Services.ListSelection.Invert(list); }
            finally { _restoringSelection = false; }
            UpdateDetailsPaneForSelection(Pane);   // DetailsPane.cs
            ShowSelectionInFooter(list);
        }

        private void ShowSelectionInFooter(ListBox list)
        {
            int count = list.SelectedItems.Count;
            if (count == 0) return;

            if (count == 1 && list.SelectedItem is Models.SearchResult one)
                SetFooterStatus(one.ShownPath);
            else
                SetFooterStatus(string.Format(Loc("Str_Status_Selected"), count.ToString("N0")));
        }

        // The card template stays inline on the ListBox in MainWindow.xaml rather than becoming a
        // keyed resource like the other two: it is ninety lines of nested markup and moving it
        // would be a large diff for no gain. Grab it once on the way past instead.
        private DataTemplate? _listTemplate;

        private Services.WindowViewSettings? _windowViewSettings;
        private Services.WindowViewSettings WindowViews
        {
            get
            {
                if (_windowViewSettings != null) return _windowViewSettings;
                string role = WindowViewRole(DemoMode, IsElevated, IsConsoleWindow);
                _windowViewSettings = new Services.WindowViewSettings(role,
                    Services.ThemeManager.GetSetting, Services.ThemeManager.SetSetting);
                Closed += (_, _) => _windowViewSettings.Dispose();
                return _windowViewSettings;
            }
        }

        /// <summary>
        /// Which set of per-window view settings a window reserves. A handed-off program's window
        /// (ConsoleHandoff.cs) has its own, so it never takes an ordinary window's slot.
        /// </summary>
        internal static string WindowViewRole(bool demo, bool elevated, bool console)
            => (demo ? "demo." : "") + (console ? "console" : elevated ? "admin" : "normal");

        private string? GetWindowViewSetting(string key) => WindowViews.Get(key);
        private void SetWindowViewSetting(string key, string value) => WindowViews.Set(key, value);
        private string WindowViewSettingKey(string key) => WindowViews.Key(key);

        private void RestoreWindowSort(Models.SearchTab tab, FilePane pane)
        {
            string? saved = GetWindowViewSetting("ResultsSort" + PaneKey(pane));
            var parts = saved?.Split('|');
            if (parts?.Length != 2 || !int.TryParse(parts[0], out int index)
                || index < 0 || index > Services.FolderSortMemory.LastIndex) return;
            tab.SortIndex = index;
            tab.SortAsc = parts[1] == "1";
        }

        /// <summary>
        /// Remember a sort the user just chose. A folder listing keeps it for that folder
        /// (FolderSortMemory.cs), so other folders still open newest first; search results keep
        /// it per window pane, the way they always have.
        /// </summary>
        private void SaveWindowSort(Models.SearchTab tab)
        {
            if (tab.IsBrowsing)
            {
                FolderSorts.Remember(tab.CurrentFolder, tab.SortIndex, tab.SortAsc);
                return;
            }
            SetWindowViewSetting("ResultsSort" + PaneKey(Pane),
                tab.SortIndex.ToString(CultureInfo.InvariantCulture) + "|" + (tab.SortAsc ? "1" : "0"));
        }

        // Demo mode browses invented folders, so it keeps its own map and never touches the real one.
        private Services.FolderSortMemory? _folderSorts;
        private Services.FolderSortMemory FolderSorts => _folderSorts ??= new Services.FolderSortMemory(
            DemoMode ? "demo.FolderSorts" : "FolderSorts",
            Services.ThemeManager.GetSetting, Services.ThemeManager.SetSetting);

        /// <summary>
        /// A browsing tab turning into a search takes the pane's search sort, not the folder's it
        /// was showing. Modified, newest first when the pane has never saved one.
        /// </summary>
        private void UseSearchSort(Models.SearchTab tab)
        {
            tab.SortIndex = Services.FolderSortMemory.DefaultIndex;
            tab.SortAsc = Services.FolderSortMemory.DefaultAsc;
            RestoreWindowSort(tab, Pane);
        }

        /// <summary>Give a tab that is opening <paramref name="folder"/> that folder's sort.</summary>
        private void ApplyFolderSort(Models.SearchTab tab, string folder)
        {
            var (index, asc) = FolderSorts.For(folder);
            // Computers, shares and a phone's storages have no dates, so newest first would leave them in no order at all.
            bool undated = IsNetwork(folder) || Services.WindowsNetwork.ComputerOf(folder) != null || (Services.DevicePath.Is(folder) && !Services.DevicePath.CanHold(folder));
            if (index == Services.FolderSortMemory.DefaultIndex && !asc && undated) (index, asc) = (1, true);
            tab.SortIndex = index;
            tab.SortAsc = asc;
        }

        private void InitResultsView()
        {
            _listTemplate ??= Pane.ResultsList.ItemTemplate;

            AllPanes.ForEach(InitPaneResultsView);

            ApplyResultsView();

            // Tab restore sorted its tabs before the view mode and the group setting above were
            // known, and the headings depend on both.
            AllPanes.ForEach(ReapplyGroups);
        }

        // Tile/row zoom, density and the dragged column widths are per-PANE (see the remark on
        // ResultsViewState), so each pane is restored independently under its own settings keys.
        private void InitPaneResultsView(FilePane p)
        {
            string key = PaneKey(p);

            if (int.TryParse(GetWindowViewSetting("ResultsView" + key), out int v) && v >= 0 && v <= 2)
                p.ViewMode = v;

            if (int.TryParse(GetWindowViewSetting("ResultsTileSize" + key), NumberStyles.Integer,
                             CultureInfo.InvariantCulture, out int px))
                p.ViewState.TileSize = px;

            if (int.TryParse(GetWindowViewSetting("ResultsRowIconSize" + key), NumberStyles.Integer,
                             CultureInfo.InvariantCulture, out int rowPx))
                p.ViewState.RowIconSize = rowPx;

            if (int.TryParse(GetWindowViewSetting(SetDensity + key), out int d))
                p.ViewState.Density = d;
            ApplyContentDensity(p);

            // Dragged details-column widths. Each restored independently, so one bad or
            // missing value leaves the others alone rather than resetting the whole row.
            for (int col = 1; col <= ResultsViewState.LastColumn; col++)
                if (double.TryParse(GetWindowViewSetting(ColSettingKey(col) + key), NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out double w))
                    p.ViewState.SetColumnWidth(col, w);

            // Size/Modified show-or-hide (right-click the details header - Services/
            // ColumnVisibilityMenu.cs), persisted the same way the dragged widths above are.
            // Name is not offered (see the remark on ResultsViewState.SizeVisible); Location
            // already has its own context-driven show/hide and is left out of this menu so
            // the two mechanisms cannot fight over the same column.
            string columnsKey = WindowViewSettingKey("ResultsDetails" + key);
            foreach (var entry in DetailsColumnEntries(p))
                WindowViews.MigrateColumn("ColVis_" + columnsKey + "_" + entry.Key,
                    "ColVis_ResultsDetails" + key + "_" + entry.Key);
            Services.ColumnVisibilityMenu.RestoreVisibility(columnsKey, DetailsColumnEntries(p));
            p.OverflowPopup.Closed += (_, _) => ReflowToolStrip(p);

            // The header menu flips the group settings on the pane's state; grouping lives on each
            // tab's collection view, so the tabs have to be re-sorted for it to show.
            p.ViewState.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(ResultsViewState.DateGroups) or nameof(ResultsViewState.TypeGroups)
                    or nameof(ResultsViewState.SizeGroups)) ReapplyGroups(p);
                else if (e.PropertyName is nameof(ResultsViewState.FolderSizes) or nameof(ResultsViewState.SizeVisible)) FolderSizesChanged(p);
            };
        }

        /// <summary>The headings follow the sort, so picking the ones for a type or a size from the menu sorts by it
        /// too. Otherwise the choice would be ticked with nothing on screen to show for it. Only from the menu: a pane
        /// that gets the choice at startup or from the pane it was split from keeps its own sort.</summary>
        private void SortForGroups(FilePane pane, int sort)
        {
            if (pane.Active == null || pane.Active.SortIndex == sort) return;
            FocusPane(pane);
            SetColumnSort(sort);
        }

        /// <summary>Re-sort the tabs whose headings a view or setting change can add or remove.
        /// Only the ones sorted by something that has them: nothing else about a listing depends
        /// on the view mode.</summary>
        private void ReapplyGroups(FilePane pane)
        {
            foreach (var t in pane.Tabs)
                if (t.SortIndex is 3 or 4 or 5 or 6 or 10) ApplySort(t);   // Results.cs
        }

        /// <summary>The Size/Modified toggle entries for ONE pane, rebuilt on demand rather than
        /// cached: the getter/setter closures capture <paramref name="pane"/>.ViewState directly,
        /// so rebuilding costs nothing and there is no stale closure to worry about. The menu passes
        /// <paramref name="sortBy"/>, which gets the sort index when a type or size grouping is turned on.</summary>
        private static Services.ColumnVisibilityMenu.Entry[] DetailsColumnEntries(FilePane pane, Action<int>? sortBy = null) =>
        [
            new Services.ColumnVisibilityMenu.Entry("Size", "Str_Col_Size", true,
                () => pane.ViewState.SizeVisible,     v => pane.ViewState.SizeVisible = v),
            new Services.ColumnVisibilityMenu.Entry("Modified", "Str_Col_Modified", true,
                () => pane.ViewState.ModifiedVisible, v => pane.ViewState.ModifiedVisible = v),
            new Services.ColumnVisibilityMenu.Entry("Type", "Str_Col_Type", true,
                () => pane.ViewState.TypeVisible,     v => pane.ViewState.TypeVisible = v),
            new Services.ColumnVisibilityMenu.Entry("Created", "Str_Col_Created", false,
                () => pane.ViewState.CreatedVisible,  v => pane.ViewState.CreatedVisible = v),
            // Read out of each file as its row comes into view (Services/FileFacts.cs).
            new Services.ColumnVisibilityMenu.Entry("Dimensions", "Str_Details_Dimensions", false,
                () => pane.ViewState.DimensionsVisible, v => pane.ViewState.DimensionsVisible = v),
            new Services.ColumnVisibilityMenu.Entry("Duration", "Str_Details_Duration", false,
                () => pane.ViewState.DurationVisible, v => pane.ViewState.DurationVisible = v),
            new Services.ColumnVisibilityMenu.Entry("Artist", "Str_Col_Artist", false,
                () => pane.ViewState.ArtistVisible,   v => pane.ViewState.ArtistVisible = v),
            new Services.ColumnVisibilityMenu.Entry("DateTaken", "Str_Col_DateTaken", false,
                () => pane.ViewState.DateTakenVisible, v => pane.ViewState.DateTakenVisible = v),
            // Not columns, but they are checkable facts about this header's listing and they
            // persist the same way, so they ride the same menu.
            new Services.ColumnVisibilityMenu.Entry("DateGroups", "Str_GroupByDate", true,
                () => pane.ViewState.DateGroups,      v => pane.ViewState.DateGroups = v),
            new Services.ColumnVisibilityMenu.Entry("TypeGroups", "Str_GroupByType", false,
                () => pane.ViewState.TypeGroups,      v => { pane.ViewState.TypeGroups = v; if (v) sortBy?.Invoke(5); }),
            new Services.ColumnVisibilityMenu.Entry("SizeGroups", "Str_GroupBySize", false,
                () => pane.ViewState.SizeGroups,      v => { pane.ViewState.SizeGroups = v; if (v) sortBy?.Invoke(3); }),
            // Off, because it reads everything below the folder you open (FolderSizing.cs).
            new Services.ColumnVisibilityMenu.Entry("FolderSizes", "Str_ShowFolderSizes", false,
                () => pane.ViewState.FolderSizes,     v => pane.ViewState.FolderSizes = v),
        ];

        /// <summary>Right-click the details column-header band: the same shared toggle menu the
        /// Event Viewer and Processes grids use (Services/ColumnVisibilityMenu.cs), anchored to
        /// the header itself, not to whichever button happened to be under the pointer. Acts on
        /// whichever pane the header belongs to - FilePane's own PreviewMouseDown already moved
        /// focus there before this fires, so `Pane` is correct.</summary>
        internal void DetailsHeader_MouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement el) return;
            ShowDetailsColumns(Pane, el);
            e.Handled = true;
        }

        internal void ShowDetailsColumns(FilePane pane, FrameworkElement target, bool keyboard = false)
            => Services.ColumnVisibilityMenu.ShowFor(target,
                WindowViewSettingKey("ResultsDetails" + PaneKey(pane)), keyboard,
                DetailsColumnEntries(pane, sort => SortForGroups(pane, sort)));

        internal void ViewList_Click(object sender, RoutedEventArgs e)    => SetResultsView(0);
        internal void ViewIcons_Click(object sender, RoutedEventArgs e)   => SetResultsView(1);
        internal void ViewDetails_Click(object sender, RoutedEventArgs e) => SetResultsView(2);

        private void SetResultsView(int mode)
        {
            if (Pane.ViewMode == mode) return;
            Pane.ViewMode = mode;

            // Groups exist in details view only, and the wrap panels must never lay out a
            // grouped view (they cannot virtualize inside groups): the groups come off BEFORE the
            // panel changes on the way out of details, and go on AFTER it on the way in.
            if (mode != 2) ReapplyGroups(Pane);
            ApplyResultsViewToPane();
            if (mode == 2) ReapplyGroups(Pane);
            SetWindowViewSetting("ResultsView" + PaneKey(Pane), mode.ToString(CultureInfo.InvariantCulture));
        }

        // Each pane keeps its own view mode. ApplyResultsView exists for the places that need to
        // (re)apply every pane's own current mode at once - startup, and Tiling.cs showing a pane
        // for the first time, whose ItemsPanel/ItemTemplate have never been set up yet and would
        // otherwise sit on whatever its XAML happened to default to.
        private void ApplyResultsView() => ForEachPane(ApplyResultsViewToPane);

        // Swap the panel and the template, then light the button that is now active. Same shape
        // as the folder picker's ApplyView, which is where the pattern comes from.
        private void ApplyResultsViewToPane()
        {
            // Captured HERE and not only in InitResultsView, because this runs first and would
            // otherwise destroy the thing InitResultsView is trying to capture.
            //
            // The card template is declared inline on the ListBox in FilePane.xaml, so the only
            // reference to it is the one the pane starts with. ActivateTab reaches this method
            // (via ApplyTerminalView -> ApplyPaneToolbarMode) during the Loaded handler, several
            // lines BEFORE InitResultsView runs - and at that point Pane.ViewMode is still
            // whatever its field default is (1, icons - see FilePane.ViewMode), so on a build
            // where that default was 0 (list) the assignment below wrote a null _listTemplate
            // over the real template. InitResultsView then captured the null as "the list
            // template", and every later switch to list view rendered rows as
            // KillerShell.Models.SearchResult in the default black, because a ListBox with no
            // ItemTemplate falls back to ToString(). It survived this long because startup in
            // icons or details view looks perfectly fine; only switching TO list view shows it.
            // Retained for the transitional period while the inline card template is still on
            // the ListBox; the compact-list template below has replaced its role.
            _listTemplate ??= Pane.ResultsList.ItemTemplate;

            int mode = Pane.ViewMode;

            // This PC shows Explorer's drive tiles in every mode: a list of three drive names
            // with a blank size column says nothing a drive tile does not say better.
            bool drives = Pane.Active is { IsBrowsing: true } a && IsThisPc(a.CurrentFolder);   // Browse.cs

            // The date headings belong to details view. WPF lays an empty list that has a group style out as a
            // plain stack, grouped or not, and keeps it that way when rows arrive, so in the other views a file
            // put into an empty folder came up in a centered column. Off before the panel changes below.
            var headings = Pane.ResultsList.GroupStyle;
            Pane.DateHeadings ??= headings[0];
            if (mode != 2 || drives) headings.Clear();
            else if (headings.Count == 0) headings.Add(Pane.DateHeadings);

            // mode 0 = Compact List (Explorer's List): wrap panel that flows top-to-bottom into
            // vertical columns. mode 1 = Icons (tile grid). mode 2 = Details (sortable columns).
            Pane.ResultsList.ItemsPanel = (ItemsPanelTemplate)Pane.ResultsList.FindResource(
                drives    ? "PanelDrives" :
                mode == 0 ? "PanelWrapVertical" :
                mode == 1 ? "PanelWrap"
                          : "PanelStack");

            Pane.ResultsList.ItemTemplate =
                drives    ? (DataTemplate)Pane.ResultsList.FindResource("DriveTileTemplate") :
                mode == 0 ? (DataTemplate)Pane.ResultsList.FindResource("CompactListRowTemplate") :
                mode == 1 ? (DataTemplate)Pane.ResultsList.FindResource("TileTemplate")
                          : (DataTemplate)Pane.ResultsList.FindResource("DetailsRowTemplate");

            // Compact List scrolls horizontally (columns spread to the right, matching Explorer);
            // Icons and Details scroll vertically. CanContentScroll stays on in every mode: with
            // it off the ScrollViewer measures the panel at its full size and scrolls it itself,
            // which realizes every item and hangs on a large folder. The wrap panels already
            // scroll by pixels through IScrollInfo.
            ScrollViewer.SetHorizontalScrollBarVisibility(Pane.ResultsList,
                mode == 0 && !drives ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(Pane.ResultsList,
                mode == 0 && !drives ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
            ScrollViewer.SetCanContentScroll(Pane.ResultsList, true);
            SyncFolderSizes(Pane);   // FolderSizing.cs: only details view has the column for them

            // Column headers belong to details view. Expand-all had a role only on the old
            // expandable-cards template that mode 0 used to carry; the compact list has nothing
            // to expand, so it is hidden in every mode now.
            //
            // DetailsHeader is gated on ResultsList actually being visible (a restored terminal tab in
            // Details view showed the column-heading row above its empty prompt).
            // ApplyPaneToolbarMode (TerminalTabs.cs) already collapses DetailsHeader correctly
            // the moment a shell/editor/registry/processes/events tab activates - but at startup,
            // InitResultsView's own ApplyResultsView call runs AFTER tab restore has already
            // activated the saved tab, and this method used to set DetailsHeader purely from the
            // view mode with no idea a terminal was on screen, undoing that collapse. Every
            // non-listing tab kind sets Pane.ResultsList.Visibility = Collapsed on activation
            // (TerminalTabs.cs/EditorTabs.cs/RegistryEditorTabs.cs/ProcessTabs.cs/
            // EventViewerTabs.cs/PerformanceTabs.cs all do this already, so it is the one signal
            // every one of them already agrees on), so it doubles as "is a listing even showing".
            bool showingListing = Pane.ResultsList.Visibility == Visibility.Visible;
            Pane.DetailsHeader.Visibility   = mode == 2 && showingListing && !drives ? Visibility.Visible : Visibility.Collapsed;
            // Collapsed now that no view shows it: a Hidden slot left a blank 28px gap in the
            // strip and counted against the room the toolbar has before shedding (PaneToolbar.cs).
            Pane.ExpandAllButton.Visibility = Visibility.Collapsed;

            Pane.ViewListBtn.Tag    = mode == 0 ? "on" : null;
            Pane.ViewIconsBtn.Tag   = mode == 1 ? "on" : null;
            Pane.ViewDetailsBtn.Tag = mode == 2 ? "on" : null;

            UpdateColumnArrows();
            RefreshActiveTabSurface(Pane);
        }

        // ── Sortable column headers (details view) ───────────────
        // These drive the same SortIndex / SortAsc the combo does, so the two controls are always
        // showing the same thing and ApplySort stays the single place sorting happens.
        internal void ColName_Click(object sender, RoutedEventArgs e)     => SetColumnSort(1);
        internal void ColFolder_Click(object sender, RoutedEventArgs e)   => SetColumnSort(2);
        internal void ColSize_Click(object sender, RoutedEventArgs e)     => SetColumnSort(3);
        internal void ColModified_Click(object sender, RoutedEventArgs e) => SetColumnSort(4);
        internal void ColType_Click(object sender, RoutedEventArgs e)     => SetColumnSort(5);
        internal void ColCreated_Click(object sender, RoutedEventArgs e)  => SetColumnSort(6);
        internal void ColDimensions_Click(object sender, RoutedEventArgs e) => SetColumnSort(7);
        internal void ColDuration_Click(object sender, RoutedEventArgs e)   => SetColumnSort(8);
        internal void ColArtist_Click(object sender, RoutedEventArgs e)     => SetColumnSort(9);
        internal void ColDateTaken_Click(object sender, RoutedEventArgs e)  => SetColumnSort(10);

        private void SetColumnSort(int index)
        {
            if (_active == null) return;

            if (_active.SortIndex == index)
            {
                _active.SortAsc = !_active.SortAsc;
            }
            else
            {
                _active.SortIndex = index;
                // Text sorts want A first; size and date want the biggest and newest first, which
                // is what you are looking for when you click those.
                _active.SortAsc = index is 1 or 2 or 5 or 9;
            }

            SaveWindowSort(_active);
            ApplySort(_active);
        }

        // Same MDL2 chevrons the sort-direction button uses, built from codepoints so the
        // source stays ASCII (the convention across this project).
        private static readonly string ArrowUp   = ((char)0xE70E).ToString();
        private static readonly string ArrowDown = ((char)0xE70D).ToString();

        private void UpdateColumnArrows()
        {
            if (_active == null) return;
            string a = _active.SortAsc ? ArrowUp : ArrowDown;
            TextBlock[] arrows =
            [
                Pane.ColNameArrow, Pane.ColFolderArrow, Pane.ColSizeArrow, Pane.ColModArrow, Pane.ColTypeArrow, Pane.ColCreatedArrow,
                Pane.ColDimensionsArrow, Pane.ColDurationArrow, Pane.ColArtistArrow, Pane.ColDateTakenArrow,
            ];
            for (int i = 0; i < arrows.Length; i++) arrows[i].Text = _active.SortIndex == i + 1 ? a : string.Empty;
        }

        // ── Icon sizing + view cycling (Ctrl+wheel over the results pane) ───────
        // Explorer's gesture, and it is free here: the app-wide zoom is the wheel over the
        // title-bar wordmark with no modifier (AppScale.cs), so the two never meet. Steps are
        // discrete because the shell only has a few real icon sizes to give - sliding smoothly
        // between them would just be resampling the same bitmap.
        //
        // The cycle grows through list rows, details rows, and then icon tiles. Its ends wrap,
        // so reversing the wheel walks exactly the same sequence backward.
        internal void ResultsList_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0) return;

            e.Handled = true;   // do not also scroll the list
            StepResultsSize(e.Delta > 0 ? +1 : -1);
        }

        /// <summary>One step of the Ctrl+wheel ladder above, +1 larger and -1 smaller. Ctrl+= and
        /// Ctrl+- drive the same step from the keyboard (KeyCommands.cs).</summary>
        private void StepResultsSize(int dir)
        {
            var state = Pane.ViewState;
            var rows = ResultsViewState.RowIconSteps;
            var tiles = ResultsViewState.Steps;
            int current = Pane.ViewMode switch
            {
                1 => rows.Length * 2 + NearestStep(tiles, state.TileSize),
                2 => rows.Length + NearestStep(rows, state.RowIconSize),
                _ => NearestStep(rows, state.RowIconSize),
            };
            int count = rows.Length * 2 + tiles.Length;
            int next = (current + (dir > 0 ? 1 : -1) + count) % count;
            string paneKey = PaneKey(Pane);
            if (next >= rows.Length * 2)
            {
                state.TileSize = tiles[next - rows.Length * 2];
                SetWindowViewSetting("ResultsTileSize" + paneKey,
                    state.TileSize.ToString(CultureInfo.InvariantCulture));
                SetResultsView(1);
                return;
            }

            int row = next % rows.Length;
            state.RowIconSize = rows[row];
            SetWindowViewSetting("ResultsRowIconSize" + paneKey,
                state.RowIconSize.ToString(CultureInfo.InvariantCulture));
            if (next >= rows.Length)
            {
                state.Density = Math.Max(0, ResultsViewState.DensityLevels - 1 - row);
                SetWindowViewSetting(SetDensity + paneKey, state.Density.ToString(CultureInfo.InvariantCulture));
                ApplyContentDensity(Pane);
            }
            SetResultsView(next >= rows.Length ? 2 : 0);
        }

        // Steps are strictly monotonic, so the nearest index is either the exact hit or the
        // closest of the two neighbors. Called from Ctrl+wheel when a persisted size is not on
        // the current ladder (upgrade path from an older setting).
        private static int NearestStep(int[] steps, int now)
        {
            int i = Array.IndexOf(steps, now);
            if (i >= 0) return i;
            i = 0;
            for (int k = 1; k < steps.Length; k++)
                if (Math.Abs(steps[k] - now) < Math.Abs(steps[i] - now)) i = k;
            return i;
        }

        // ── Column resizing (details view) ───────────────────────
        // Hand-rolled rather than GridSplitter. A splitter resizes the grid it is IN, and the
        // header and the rows are separate Grids in separate templates that merely agree on
        // their widths - so a splitter in the header would have moved the header's columns and
        // left every row where it was. Writing the widths to the shared state instead moves
        // both, and moves the second pane's rows too, which is the behavior you want anyway:
        // the columns are a view preference, not a property of one listing.
        //
        // ONE RULE: a divider resizes the column to its LEFT and NOTHING ELSE. The columns to
        // its right keep the widths they had and simply slide over. That is what a divider does
        // in Explorer, and it is the only rule under which the thing that moves is always the
        // thing you were pointing at.
        //
        // Two earlier attempts had Name as a star column so it could absorb, which forced every
        // drag to move a SECOND column to keep the sum right - and when that one hit its floor
        // the remainder went to Name and the whole row shifted. That is why a drag on the right
        // of Size appeared to widen Location: nothing was wrong with the wiring, the model was
        // wrong. Every column carries its own width now and a star FILLER after the last one
        // takes the slack, so no column has to answer for another.
        //
        // The grip's Tag is the column it resizes, which is also the column it sits inside.

        private int    _colDrag = -1;   // column being resized, -1 for none
        private double _colDragX;       // x where the drag started
        private double _colDragStart;   // that column's width at the start
        private double _colDragMost;    // and the widest it can get
        private bool _colDragged;       // it has moved

        private static string ColSettingKey(int column) => column switch
        {
            1 => "ResultsColName",
            2 => "ResultsColLocation",
            3 => "ResultsColSize",
            5 => "ResultsColType",
            6 => "ResultsColCreated",
            7 => "ResultsColDimensions",
            8 => "ResultsColDuration",
            9 => "ResultsColArtist",
            10 => "ResultsColDateTaken",
            _ => "ResultsColModified",
        };

        private void SaveColumn(FilePane pane, int column)
            => SetWindowViewSetting(ColSettingKey(column) + PaneKey(pane),
                   pane.ViewState.GetColumnWidth(column).ToString("0.#", CultureInfo.InvariantCulture));

        /// <summary>
        /// Tell each pane's OWN column state how much room ITS pane actually has.
        /// </summary>
        /// <remarks>
        /// The list has the remaining width after a side preview is reserved. Its outer pane
        /// includes the preview, so fitting to that would hide columns behind the preview.
        ///
        /// This is also what stops the window chrome being clipped. Fixed pixel columns give the
        /// details Grid a large minimum desired width, and WPF propagates that all the way up -
        /// so a window dragged narrower than the columns' total pushed its own title bar and
        /// footer off the right edge. Scaling the columns keeps that minimum below the window.
        /// Each pane fits itself now that column widths are per-pane - there
        /// is no longer a shared state that had to fit the narrowest of the two.
        /// </remarks>
        internal void UpdateColumnFit()
        {
            foreach (var p in LivePanes())                       // Panes.cs
            {
                double w = p.ResultsList.ActualWidth - p.ResultsList.Padding.Left - p.ResultsList.Padding.Right;
                if (w <= 0) continue;                             // nothing measured yet

                // What the columns can have: the pane's content minus the icon column and the
                // row's own left and right padding (RowPad, which also clears the scrollbar).
                var state = p.ViewState;
                double icon = state.RowIconColumn.Value;
                double pad  = state.RowPad.Left + state.RowPad.Right;
                state.Needs ??= new ColumnNeeds(p);
                state.Pixels = VisualTreeHelper.GetDpi(p).DpiScaleX;
                state.AvailableWidth = Math.Max(0, w - icon - pad);
            }
        }

        /// <summary>The theme's type or the language is another one, and with it how wide the words are.</summary>
        private void RefitColumns()
        {
            foreach (var pane in LivePanes()) pane.ViewState.NeedsChanged();
        }

        /// <summary>
        /// How wide the dragged column is allowed to get before it would push the last one off
        /// the right edge.
        /// </summary>
        /// <remarks>
        /// The rows do not scroll horizontally, so anything past the pane's edge is not
        /// off-screen, it is gone. The ceiling is what the header actually has minus what every
        /// other column is using, with a little kept back so the filler never reaches zero and
        /// the last heading always has somewhere to sit.
        /// </remarks>
        private double MaxWidthFor(int column)
        {
            double band = Pane.DetailsHeader.ActualWidth;
            if (band <= 0) return ResultsViewState.ColMaxWidth;   // not measured yet

            double icon = Pane.ViewState.RowIconColumn.Value;
            double room = band - icon - 48;                       // padding + the filler's floor
            return Math.Max(ResultsViewState.ColMinWidth,
                            room - Pane.ViewState.TotalWidthExcept(column));
        }

        internal void ColGrip_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement grip) return;
            if (!int.TryParse(grip.Tag as string, NumberStyles.Integer, CultureInfo.InvariantCulture,
                              out int column)) return;

            var state = Pane.ViewState;

            // Double-click a divider to put its column back to the width it shipped with. There
            // is no content-measuring auto-fit here: the list is virtualized and can hold six
            // figures of rows, so "fit the widest value" would mean walking every one of them.
            if (e.ClickCount == 2)
            {
                state.SetColumnWidth(column, ResultsViewState.DefaultColumnWidth(column));
                SaveColumn(Pane, column);
                e.Handled = true;
                return;
            }

            _colDrag      = column;
            _colDragStart = state.DrawnWidth(column);
            _colDragX     = e.GetPosition(this).X;
            // As it is now: making the column narrower gives the others room back, and it has to be able to return.
            _colDragMost  = Math.Max(_colDragStart, MaxWidthFor(column));
            _colDragged   = false;

            // Captured on the GRIP, not the window: the pointer leaves a 6px strip immediately
            // and without capture the very first move would be delivered to whatever it crossed.
            grip.CaptureMouse();
            e.Handled = true;
        }

        internal void ColGrip_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_colDrag < 0 || sender is not FrameworkElement grip || !grip.IsMouseCaptured) return;

            // Against the drag's own start, never the previous move. Accumulating deltas drifts
            // once the width clamps: the pointer keeps traveling past the limit and the column
            // then has to be dragged all the way back before it moves at all.
            double dx = e.GetPosition(this).X - _colDragX;

            // A press alone also arrives here, and would keep a width nobody set.
            if (!_colDragged && Math.Abs(dx) < 1) return;
            _colDragged = true;
            Pane.ViewState.SetColumnWidth(_colDrag, Math.Min(_colDragStart + dx, _colDragMost));
        }

        internal void ColGrip_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement grip) grip.ReleaseMouseCapture();
            if (_colDrag < 0) return;

            // Written once at the end rather than on every move - a drag is a hundred mouse
            // events and each Set would be a settings write.
            if (_colDragged) SaveColumn(Pane, _colDrag);
            _colDrag = -1;
        }
    }
}
