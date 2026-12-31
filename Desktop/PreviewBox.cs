using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// What a taskbar button's previews are made of: a place for each window's live picture and, only when they are turned on,
    /// a frame around all of them and a title over each. Nothing else is painted, so without a picture there is nothing to
    /// see. The pictures themselves are drawn over it by Windows (LivePictures.cs). Needs no window.
    /// </summary>
    internal sealed class PreviewBox : Grid
    {
        /// <summary>Gap is between pictures without a frame, Inset what stays free around each one in a frame.</summary>
        internal const double Gap = 8, Inset = 4, TitleHeight = 30, Corner = 24;

        /// <summary>Room for the shadow, the one menus and cards have (Controls.xaml, MenuRoot).</summary>
        internal static readonly Thickness Halo = new(22, 18, 22, 26);

        private readonly Canvas _under = new() { IsHitTestVisible = false };
        private readonly Grid _cells = new();
        private readonly List<(Button Cell, Border Place, bool Painted)> _shown = [];
        private bool _framed;

        internal event Action<OpenWindow>? Chosen, Closes;
        /// <summary>A file is held over a window's picture, or no longer.</summary>
        internal event Action<OpenWindow?>? Dragged;
        /// <summary>The close button on a picture's corner has come or gone.</summary>
        internal event Action<Border, bool>? CornerNeeded;

        internal PreviewBox()
        {
            // As menus have it: a see-through window can't show ClearType.
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/Desktop/BarStyles.xaml") });
            Children.Add(_under);
            Children.Add(_cells);
            KeyboardNavigation.SetDirectionalNavigation(_cells, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabNavigation(_cells, KeyboardNavigationMode.Cycle);
        }

        internal IEnumerable<Button> Cells => _shown.Select(shown => shown.Cell);

        internal void Clear()
        {
            _under.Children.Clear();
            _under.Clip = null;
            _cells.Children.Clear();
            _shown.Clear();
        }

        /// <param name="places">One for each window. Its size is set here.</param>
        /// <param name="sizes">How large each window is. One Windows has no picture of is there by name.</param>
        /// <param name="widest">The widest a picture can get, or 0 for a list of names.</param>
        /// <param name="room">What the screen has.</param>
        internal void Fill(IReadOnlyList<OpenWindow> windows, IReadOnlyList<Border> places, IReadOnlyList<Size> sizes, PreviewLook look, double widest,
            BarShape shape, Size room, double scale, Action<OpenWindow, PixelImage> icon)
        {
            Clear();
            _framed = look.Frame;
            bool Named(int i) => look.Title || sizes[i].Width <= 0;

            // As large as fits: across the screen first, then in more rows, then smaller. Each box is as wide as its window's picture.
            var pictures = new List<Size>();
            var boxes = new List<double>();
            int columns = 1, rows = 1;
            foreach (double width in PreviewSize.ToTry(widest))
            {
                pictures = [.. sizes.Select(size => PreviewSize.OnPixels(PreviewSize.Picture(size, width), scale))];
                boxes = [.. pictures.Select((picture, i) => sizes[i].Width <= 0 ? width : Named(i) ? Math.Ceiling(PreviewSize.Box(picture, width)) : picture.Width)];
                double around = _framed ? 3 * Inset : Gap;
                double cellWidth = boxes.Max() + around, cellHeight = pictures.Select((picture, i) => picture.Height + (Named(i) ? TitleHeight : 0)).Max() + around;
                int most = Math.Max(1, (int)(room.Width / cellWidth)), deep = Math.Max(1, (int)(room.Height / cellHeight));
                columns = shape.Upright ? Math.Max(1, (windows.Count + deep - 1) / deep) : Math.Min(most, windows.Count);
                rows = (windows.Count + columns - 1) / columns;
                if (columns <= most && rows <= deep) break;
            }

            _cells.ColumnDefinitions.Clear();
            _cells.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < rows; i++) _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _cells.Margin = new Thickness(_framed ? Inset / 2 : -Gap / 2);
            double tall = pictures.Max(picture => picture.Height);
            for (int i = 0; i < windows.Count; i++)
            {
                var cell = Cell(windows[i], places[i], pictures[i], boxes[i], Named(i), _framed ? tall : pictures[i].Height, icon);
                if (!_framed)
                {
                    // Lined up on the taskbar's side.
                    cell.HorizontalAlignment = !shape.Upright ? HorizontalAlignment.Center
                        : shape.Edge == BarEdge.Left == (LayoutDirection.Current == FlowDirection.LeftToRight) ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    cell.VerticalAlignment = shape.Edge == BarEdge.Bottom ? VerticalAlignment.Bottom : shape.Edge == BarEdge.Top ? VerticalAlignment.Top : VerticalAlignment.Center;
                }
                SetColumn(cell, i % columns);
                SetRow(cell, i / columns);
                _cells.Children.Add(cell);
                _shown.Add((cell, places[i], Named(i)));
            }
        }

        /// <summary>Puts the shadow, the frame and the ground under the titles behind it all, once everything has its place.
        /// They stop at each picture's edge: a picture that is fading would show them through it, and one that is gone leaves
        /// nothing.</summary>
        internal void PaintUnder()
        {
            _under.Children.Clear();
            var holes = new GeometryGroup();
            Rect Of(FrameworkElement part) => new(part.TranslatePoint(new Point(), this), part.RenderSize);
            foreach (var (_, place, _) in _shown) if (place.ActualWidth > 0 && place.ActualHeight > 0) holes.Children.Add(new RectangleGeometry(Of(place)));
            _under.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-100, -100, ActualWidth + 200, ActualHeight + 200)), holes);

            if (_framed)
            {
                var all = new Rect(RenderSize);
                Shadow([all], "MenuCornerRadius");
                Ground(all, "MenuCornerRadius");
                Line(all, "MenuBorderBrush", new Thickness(1));
                foreach (string bevel in new[] { "MenuBevelLight", "MenuBevelDark", "MenuBevel2Light", "MenuBevel2Dark" })   // 98SE's raised edge
                    if (TryFindResource(bevel + "Thickness") is Thickness thick && thick != new Thickness())
                        Line(all, bevel + "Brush", thick, bevel.Contains("2") ? default : TryFindResource("MenuBevelInnerMargin") as Thickness? ?? default);
                return;
            }
            Shadow([.. _shown.Select(shown => Of(shown.Cell))], null);
            foreach (var (cell, _, painted) in _shown) if (painted) Ground(Of(cell), null);
        }

        /// <summary>One shadow for all of them, as strong between two as around them.</summary>
        private void Shadow(IReadOnlyList<Rect> casters, string? corners)
        {
            if (TryFindResource("FlyoutShadowOpacity") is not double strength || strength <= 0) return;   // 98SE has none
            var all = new Canvas { Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = strength } };
            foreach (var at in casters) Part(at, corners, all).SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
            _under.Children.Add(all);
        }

        private void Ground(Rect at, string? corners)
        {
            var ground = Part(at, corners);
            ground.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
            ThemeMotif.SetBaseBrush(ground, "MenuBackgroundBrush");   // Trash Polka's ink, as on every menu
            ThemeMotif.SetPart(ground, MotifPart.Popup);
            var grain = Part(at, corners);
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
        }

        private void Line(Rect at, string brush, Thickness thick, Thickness inside = default)
        {
            var line = Part(new Rect(at.X + inside.Left, at.Y + inside.Top, Math.Max(0, at.Width - inside.Left - inside.Right), Math.Max(0, at.Height - inside.Top - inside.Bottom)),
                inside == default ? "MenuCornerRadius" : null);
            line.BorderThickness = thick;
            line.SetResourceReference(Border.BorderBrushProperty, brush);
        }

        private Border Part(Rect at, string? corners, Canvas? on = null)
        {
            var part = new Border { Width = at.Width, Height = at.Height };
            if (corners != null) part.SetResourceReference(Border.CornerRadiusProperty, corners);
            Canvas.SetLeft(part, at.X);
            Canvas.SetTop(part, at.Y);
            (on ?? _under).Children.Add(part);
            return part;
        }

        /// <summary>A window's button, with the place for its picture.</summary>
        private Button Cell(OpenWindow window, Border place, Size picture, double width, bool named, double tall, Action<OpenWindow, PixelImage> icon)
        {
            var close = new Button
            {
                Content = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Width = Corner, Height = Corner, Padding = new Thickness(0), Margin = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            bool raised = TryFindResource("CaptionDrawnGlyphVisibility") is Visibility.Visible;   // 98SE
            close.SetResourceReference(StyleProperty, "OverlayCloseButton");   // the one small windows have
            if (raised && named) (close.Width, close.Height, close.VerticalAlignment) = (16, 14, VerticalAlignment.Center);
            AutomationProperties.SetName(close, Shell.MainWindow.LocStatic("Str_Sys_Close") + ", " + window.Title);
            close.Click += (_, e) => { e.Handled = true; Closes?.Invoke(window); };

            var body = new StackPanel { Width = width };
            if (named)
            {
                var image = new PixelImage { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                icon(window, image);
                var title = new TextBlock
                {
                    Text = BidiText.Isolate(window.Title), FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis,
                };
                var head = new DockPanel { Height = TitleHeight };
                if (!_framed) head.Margin = new Thickness(Math.Min(8, width / 8), 0, 3, 0);
                DockPanel.SetDock(image, Dock.Left);
                DockPanel.SetDock(close, Dock.Right);
                head.Children.Add(image);
                head.Children.Add(close);
                head.Children.Add(title);
                body.Children.Add(head);
            }

            // Hardly there, and enough for a see-through window to get the clicks on the picture over it.
            place.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            place.Width = picture.Width;
            place.Height = picture.Height;
            var spot = new Grid { Height = tall };
            spot.Children.Add(place);
            body.Children.Add(spot);

            var cell = new Button { Content = body, Padding = new Thickness(_framed ? Inset : 0), Margin = new Thickness(_framed ? Inset / 2 : Gap / 2) };
            cell.SetResourceReference(StyleProperty, _framed ? "BarButton" : "PreviewPicture");
            TaskButton.SetStaysDown(cell, true);
            EscalatedMark.SetIsOn(cell, window.App.Escalated);
            AutomationProperties.SetName(cell, window.Title);
            if (!named && picture.Width >= 2 * Corner && picture.Height >= Corner)
            {
                // Without a title the close button comes to the picture's corner, with the pointer or the keyboard.
                var ground = new Border { Child = close, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden };
                ground.SetResourceReference(Border.BackgroundProperty, "MenuBackgroundBrush");
                var corner = new Grid { Width = picture.Width, Height = picture.Height };
                corner.Children.Add(ground);
                spot.Children.Add(corner);
                void Look()
                {
                    bool needed = cell.IsMouseOver || cell.IsKeyboardFocusWithin;
                    if (needed == ground.IsVisible && needed == (ground.Visibility == Visibility.Visible)) return;
                    ground.Visibility = needed ? Visibility.Visible : Visibility.Hidden;
                    CornerNeeded?.Invoke(place, needed);
                }
                cell.MouseEnter += (_, _) => Look();
                cell.MouseLeave += (_, _) => Look();
                cell.IsKeyboardFocusWithinChanged += (_, _) => Look();
            }

            cell.Click += (_, _) => Chosen?.Invoke(window);
            cell.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                Closes?.Invoke(window);
                e.Handled = true;
            };
            // A file dragged here can't be dropped on a picture. It brings the window forward instead.
            cell.AllowDrop = true;
            cell.DragEnter += (_, _) => Dragged?.Invoke(window);
            cell.DragLeave += (_, _) => Dragged?.Invoke(null);
            cell.DragOver += (_, e) => { e.Effects = DragDropEffects.None; e.Handled = true; };
            return cell;
        }
    }
}
