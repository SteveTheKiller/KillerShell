using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;

namespace KillerShell.Editing
{
    /// <summary>
    /// The current line's wash, ending flush with the vertical scrollbar's thumb.
    /// </summary>
    /// <remarks>
    /// The text view runs under the floating vertical bar (EditorControl.OnApplyTemplate), so
    /// AvalonEdit's own highlight, drawn across the whole view, ran past the thumb to the pane
    /// border. This one stops at the thumb's right edge while the bar is showing, and runs the
    /// full width when it is not. AvalonEdit's renderer stays registered with a clear brush, so
    /// it still repaints the layer whenever the caret changes lines.
    /// </remarks>
    internal sealed class CurrentLineWash : IBackgroundRenderer
    {
        private readonly EditorControl _editor;

        internal CurrentLineWash(EditorControl editor) => _editor = editor;

        internal Brush? Brush { get; set; }

        internal ScrollBar? Bar { get; set; }

        public KnownLayer Layer => KnownLayer.Background;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (Brush == null || !_editor.Options.HighlightCurrentLine) return;
            var line = textView.GetVisualLine(_editor.TextArea.Caret.Line);
            if (line == null) return;

            double right = textView.ActualWidth;
            if (Bar is { IsVisible: true } bar && bar.ActualWidth > 0)
            {
                double inset = bar.TryFindResource("ScrollThumbMargin") is Thickness t ? t.Right : 0;
                double barRight = bar.TransformToVisual(textView).Transform(new Point(bar.ActualWidth, 0)).X;
                right = Math.Min(right, barRight - inset);
            }
            if (right <= 0) return;

            double top = line.VisualTop - textView.ScrollOffset.Y;
            drawingContext.DrawRectangle(Brush, null, new Rect(0, top, right, line.Height));
        }
    }
}
