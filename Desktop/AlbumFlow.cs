using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using KillerShell.Controls;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Pictures standing on a glossy floor, as KillerShot's albums do: the chosen one faces the viewer and the rest
    /// stand turned to either side of it, with a reflection under each. A change of choice slides through the ones in
    /// between. Which picture is chosen and what a click does is up to the window around it (Switcher.cs).
    /// </summary>
    internal sealed class AlbumFlow : FrameworkElement
    {
        private const double SideAngle = 62, CenterGap = 1.15, SideStep = 0.40, SideDepth = 0.75;
        private const double WidestCard = 1.5, TallestCard = 1, CameraDistance = 3.1;
        private const double ViewHeight = 1.5, ViewCenter = 0.42, NarrowestView = 4.2, ViewAlone = 1.8;

        /// <summary>How wide this many pictures stand, for the height they have.</summary>
        internal static double Proportion(int count) => (count == 1 ? ViewAlone : NarrowestView) / ViewHeight;

        /// <summary>One picture, or the icon in its place until there is one.</summary>
        internal sealed record Card(ImageSource? Picture, ImageSource? Icon);

        private sealed class Model
        {
            internal Model3DGroup Group = null!;
            internal AxisAngleRotation3D Turn = null!;
            internal TranslateTransform3D Place = null!;
        }

        private readonly Viewport3D _view = new();
        private readonly PerspectiveCamera _camera = new(new Point3D(0, ViewCenter, CameraDistance), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 60);
        private readonly Model3DGroup _scene = new();
        private readonly List<Card> _cards = [];
        private readonly List<Model> _models = [];
        private readonly Dictionary<Model3D, int> _faces = [];
        private double _position;
        private int _selected;
        private TimeSpan _drawn;
        private bool _moving;

        internal AlbumFlow()
        {
            // The scene is turned around by Mirrored, since a mirrored element would draw the pictures back to front.
            FlowDirection = FlowDirection.LeftToRight;
            ClipToBounds = true;
            _view.Camera = _camera;
            _scene.Children.Add(new AmbientLight(Colors.White));   // each picture in its own colors
            _view.Children.Add(new ModelVisual3D { Content = _scene });
            AddVisualChild(_view);
            Unloaded += (_, _) => Stop();
        }

        /// <summary>A picture was clicked.</summary>
        internal event Action<int>? Clicked;

        /// <summary>The next picture stands to the left, for a right-to-left language.</summary>
        internal bool Mirrored { get; set; }

        internal int Count => _cards.Count;

        internal void Show(IEnumerable<Card> cards, int selected)
        {
            Stop();
            _cards.Clear();
            _cards.AddRange(cards);
            foreach (var model in _models) _scene.Children.Remove(model.Group);
            _models.Clear();
            _faces.Clear();
            for (int i = 0; i < _cards.Count; i++) _models.Add(Build(i));
            _position = _selected = selected;
            Arrange();
        }

        /// <summary>A card's picture or icon has come in.</summary>
        internal void Replace(int index, Func<Card, Card> change)
        {
            if (index < 0 || index >= _cards.Count) return;
            _cards[index] = change(_cards[index]);
            _scene.Children.Remove(_models[index].Group);
            foreach (var old in _faces.Where(face => face.Value == index).Select(face => face.Key).ToList()) _faces.Remove(old);
            _models[index] = Build(index);
            Arrange();
        }

        internal int Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                if (!Anim.Enabled || Anim.Travel <= 0 || Anim.Speed <= 0) { _position = value; Arrange(); }
                else if (!_moving)
                {
                    _moving = true;
                    _drawn = TimeSpan.Zero;
                    CompositionTarget.Rendering += Move;
                }
            }
        }

        // ── Moving ──────────────────────────────────────────────────────────────────────────────

        private void Move(object? sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == _drawn) return;   // raised more than once for a frame
            double passed = _drawn == TimeSpan.Zero ? 1 / 60d : Math.Min(0.1, (now - _drawn).TotalSeconds);
            _drawn = now;
            _position += (_selected - _position) * (1 - Math.Exp(-14 * Anim.Speed * passed));
            if (Math.Abs(_selected - _position) < 0.002)
            {
                _position = _selected;
                Stop();
            }
            Arrange();
        }

        private void Stop()
        {
            if (_moving) CompositionTarget.Rendering -= Move;
            _moving = false;
        }

        /// <summary>Every card's turn and place from how far it is from the front. Within one step of it they blend, so a
        /// picture swings into and out of it.</summary>
        private void Arrange()
        {
            for (int i = 0; i < _models.Count; i++)
            {
                double away = (i - _position) * (Mirrored ? -1 : 1), far = Math.Abs(away), side = Math.Sign(away), turned = Math.Min(1, far);
                _models[i].Turn.Angle = -side * turned * SideAngle;
                _models[i].Place.OffsetX = side * (turned * CenterGap + Math.Max(0, far - 1) * SideStep);
                _models[i].Place.OffsetZ = -turned * SideDepth - Math.Max(0, far - 1) * 0.02;
            }
            // Back to front, so the nearer ones cover the others. The light stays first.
            var order = _models.Select((model, i) => (model, far: Math.Abs(i - _position))).OrderByDescending(one => one.far).Select(one => one.model.Group).ToList();
            if (_scene.Children.Skip(1).SequenceEqual(order)) return;
            while (_scene.Children.Count > 1) _scene.Children.RemoveAt(_scene.Children.Count - 1);
            foreach (var group in order) _scene.Children.Add(group);
        }

        // ── Cards ───────────────────────────────────────────────────────────────────────────────

        private Model Build(int index)
        {
            var (drawing, width, height) = Face(_cards[index]);
            var face = new GeometryModel3D(Quad(width, 0, height, flipped: false), Painted(drawing));
            // The picture upside down under the floor line, gone halfway down.
            var reflected = new DrawingGroup
            {
                OpacityMask = new LinearGradientBrush(
                    [new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.5), new GradientStop(Color.FromArgb(110, 0, 0, 0), 1)], new Point(0, 0), new Point(0, 1)),
            };
            reflected.Children.Add(drawing);
            var reflection = new GeometryModel3D(Quad(width, -height, 0, flipped: true), Painted(reflected));

            var turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
            var place = new TranslateTransform3D();
            var group = new Model3DGroup { Transform = new Transform3DGroup { Children = { new RotateTransform3D(turn), place } } };
            group.Children.Add(reflection);
            group.Children.Add(face);
            _faces[face] = index;
            return new Model { Group = group, Turn = turn, Place = place };
        }

        private (Drawing Drawing, double Width, double Height) Face(Card card)
        {
            double aspect = card.Picture is { Width: > 0, Height: > 0 } picture ? picture.Width / picture.Height : 1.6;
            aspect = Math.Max(0.4, Math.Min(3, aspect));
            double width = Math.Min(WidestCard, TallestCard * aspect), height = width / aspect;
            var whole = new Rect(0, 0, width, height);
            var drawing = new DrawingGroup();
            // An edge, so a dark window stands out from a dark theme.
            drawing.Children.Add(new GeometryDrawing(TryFindResource("ContentPaneBrush") as Brush ?? Brushes.DimGray,
                new Pen(TryFindResource("PaneEdgeBrush") as Brush ?? Brushes.Gray, 0.012), new RectangleGeometry(whole)));
            if (card.Picture != null) drawing.Children.Add(new ImageDrawing(card.Picture, whole));
            else if (card.Icon != null) drawing.Children.Add(new ImageDrawing(card.Icon, new Rect(width / 2 - 0.15, height / 2 - 0.15, 0.3, 0.3)));
            return (drawing, width, height);
        }

        /// <summary>Kept as a texture between frames. Without that every card is drawn anew on each one.</summary>
        private static DiffuseMaterial Painted(Drawing drawing)
        {
            var brush = new DrawingBrush(drawing) { Stretch = Stretch.Fill };
            RenderOptions.SetCachingHint(brush, CachingHint.Cache);
            RenderOptions.SetCacheInvalidationThresholdMinimum(brush, 0.5);
            RenderOptions.SetCacheInvalidationThresholdMaximum(brush, 1.25);
            if (brush.CanFreeze) brush.Freeze();
            return new DiffuseMaterial(brush);
        }

        private static MeshGeometry3D Quad(double width, double bottom, double top, bool flipped)
        {
            double up = flipped ? 1 : 0, down = 1 - up;
            var mesh = new MeshGeometry3D
            {
                Positions = [new Point3D(-width / 2, bottom, 0), new Point3D(width / 2, bottom, 0), new Point3D(width / 2, top, 0), new Point3D(-width / 2, top, 0)],
                TextureCoordinates = [new Point(0, down), new Point(1, down), new Point(1, up), new Point(0, up)],
                TriangleIndices = [0, 1, 2, 0, 2, 3],
            };
            mesh.Freeze();
            return mesh;
        }

        // ── Layout and the pointer ──────────────────────────────────────────────────────────────

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _view;

        protected override Size MeasureOverride(Size available)
        {
            _view.Measure(available);
            return new Size(double.IsInfinity(available.Width) ? 400 : available.Width, double.IsInfinity(available.Height) ? 220 : available.Height);
        }

        protected override Size ArrangeOverride(Size size)
        {
            _view.Arrange(new Rect(size));
            if (size.Width <= 0 || size.Height <= 0) return size;
            // The front picture and its reflection fill the height, and a narrow view widens until its neighbors fit.
            double aspect = size.Width / size.Height, height = Math.Max(ViewHeight, (_cards.Count == 1 ? ViewAlone : NarrowestView) / aspect);
            _camera.FieldOfView = Math.Min(150, 2 * Math.Atan(aspect * height / 2 / CameraDistance) * 180 / Math.PI);
            return size;
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters at) => new PointHitTestResult(this, at.HitPoint);

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (At(e.GetPosition(this)) is not int index) return;
            e.Handled = true;
            Clicked?.Invoke(index);
        }

        /// <summary>The picture at a point, the nearest first.</summary>
        internal int? At(Point point)
        {
            int? found = null;
            VisualTreeHelper.HitTest(_view, null, result =>
            {
                if (result is not RayMeshGeometry3DHitTestResult { ModelHit: { } model } || !_faces.TryGetValue(model, out int index)) return HitTestResultBehavior.Continue;
                found = index;
                return HitTestResultBehavior.Stop;
            }, new PointHitTestParameters(point));
            return found;
        }
    }
}
