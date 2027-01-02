using System;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

// Selecting and copying. Part of TerminalControl.
//
// Anchored in BUFFER coordinates, not screen coordinates: an absolute line index that counts
// from the top of scrollback. A selection made and then scrolled past would otherwise slide
// across the text it was pointing at, because the same screen row means a different line the
// moment anything scrolls.
namespace KillerShell.Terminal
{
    internal sealed partial class TerminalControl
    {
        private bool _selecting;
        private readonly Action<string> _clipboardWrite;
        private bool _hasSelection;
        private int _selAnchorLine, _selAnchorCol;      // where the drag began
        private int _selHeadLine, _selHeadCol;          // where it is now

        // ═══════════════════════════════════════════════════════════
        //  HIT TESTING
        // ═══════════════════════════════════════════════════════════
        /// <summary>Pointer position to an absolute line and column.</summary>
        private void CellAt(Point p, out int line, out int col)
        {
            int first = Math.Max(0, _buf.ScrollbackCount - _scroll);
            int row = _cellH > 0 ? (int)Math.Floor((p.Y - TopInset) / _cellH) : 0;
            line = first + Math.Max(0, Math.Min(_buf.Rows - 1, row));

            // Rounded, not truncated: a click past the middle of a cell belongs to the NEXT
            // boundary, which is what makes dragging feel like it selects what you crossed.
            col = _cellW > 0 ? (int)Math.Round((p.X - LeftInset) / _cellW) : 0;
            col = Math.Max(0, Math.Min(_buf.Cols, col));
            var cells = _buf.LineAt(line);
            if (col < cells.Length && cells[col].IsContinuation)
                col += (p.X - LeftInset) / _cellW < col ? -1 : 1;
        }

        private void SelectionMouseDown(MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            var p = e.GetPosition(this);

            if (e.ClickCount == 2) { SelectWordAt(p); return; }
            if (e.ClickCount >= 3) { SelectLineAt(p); return; }

            CellAt(p, out _selAnchorLine, out _selAnchorCol);
            _selHeadLine = _selAnchorLine;
            _selHeadCol = _selAnchorCol;
            _selecting = true;
            _hasSelection = false;
            CaptureMouse();
            InvalidateVisual();
        }

        private void SelectionMouseMove(MouseEventArgs e)
        {
            if (!_selecting || e.LeftButton != MouseButtonState.Pressed) return;

            CellAt(e.GetPosition(this), out _selHeadLine, out _selHeadCol);
            _hasSelection = _selHeadLine != _selAnchorLine || _selHeadCol != _selAnchorCol;
            InvalidateVisual();
        }

        private void SelectionMouseUp()
        {
            if (!_selecting) return;
            _selecting = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual();
        }

        /// <summary>
        /// Word under the pointer. Word characters are letters, digits and the handful of
        /// punctuation that appears INSIDE things you want whole - a path, a flag, a URL - so
        /// double-clicking a path gives you the path rather than one segment of it.
        /// </summary>
        private void SelectWordAt(Point p)
        {
            CellAt(p, out int line, out int col);
            var cells = _buf.LineAt(line);
            col = Math.Min(col, cells.Length - 1);
            if (col < 0) return;
            if (cells[col].IsContinuation) col--;

            int a = col, b = col;
            bool WordAt(int index) => IsWordChar(cells[cells[index].IsContinuation ? index - 1 : index].Ch);
            while (a > 0 && WordAt(a - 1)) a--;
            while (b < cells.Length - 1 && WordAt(b + 1)) b++;
            if (cells[b].Width == 2) b++;

            _selAnchorLine = _selHeadLine = line;
            _selAnchorCol = a;
            _selHeadCol = b + 1;
            _hasSelection = true;
            _selecting = false;
            InvalidateVisual();
        }

        private static bool IsWordChar(int cp)
        {
            if (cp == 0 || cp == ' ') return false;
            char c = (char)cp;
            return char.IsLetterOrDigit(c) || "_-.\\/:~@+=%#".IndexOf(c) >= 0;
        }

        private void SelectLineAt(Point p)
        {
            CellAt(p, out int line, out _);
            _selAnchorLine = _selHeadLine = line;
            _selAnchorCol = 0;
            _selHeadCol = _buf.Cols;
            _hasSelection = true;
            _selecting = false;
            InvalidateVisual();
        }

        internal void SelectAll()
        {
            _selAnchorLine = 0;
            _selAnchorCol = 0;
            _selHeadLine = _buf.TotalLines - 1;
            _selHeadCol = _buf.Cols;
            _hasSelection = true;
            QueueAutomationChange(selection: true);
            InvalidateVisual();
        }

        internal void ClearSelection()
        {
            if (!_hasSelection) return;
            _hasSelection = false;
            QueueAutomationChange(selection: true);
            InvalidateVisual();
        }

        internal bool HasSelection => _hasSelection;

        // ═══════════════════════════════════════════════════════════
        //  ORDER
        // ═══════════════════════════════════════════════════════════
        // The anchor is where the drag STARTED, which may be after the head. Everything below
        // wants them in reading order, so they are normalized once here.
        private void Ordered(out int l1, out int c1, out int l2, out int c2)
        {
            if (_selAnchorLine < _selHeadLine ||
                (_selAnchorLine == _selHeadLine && _selAnchorCol <= _selHeadCol))
            {
                l1 = _selAnchorLine; c1 = _selAnchorCol;
                l2 = _selHeadLine;   c2 = _selHeadCol;
            }
            else
            {
                l1 = _selHeadLine;   c1 = _selHeadCol;
                l2 = _selAnchorLine; c2 = _selAnchorCol;
            }
            var first = _buf.LineAt(l1);
            var last = _buf.LineAt(l2);
            if (c1 < first.Length && first[c1].IsContinuation) c1--;
            if (c2 < last.Length && last[c2].IsContinuation) c2++;
        }

        // ═══════════════════════════════════════════════════════════
        //  RENDER
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Wash the selected cells of a row at low alpha, so the words keep their colors - a
        /// terminal's own colors are the information here. It goes behind the words, because a
        /// wash over them takes contrast from the words too. 98SE and the LCD skin have it over them.
        /// </summary>
        private void DrawSelection(DrawingContext dc, int firstVisible, int row)
        {
            if (SelectedPart(firstVisible, row) is not { } part) return;
            var brush = new SolidColorBrush(_palette.Selection);
            brush.Freeze();
            dc.DrawRectangle(brush, null, part);
        }

        /// <summary>A theme with a solid selection writes the words on it in one color, as its text boxes do. A program's red can't be
        /// read on every color.</summary>
        private void DrawSelectedWords(DrawingContext dc, Cell[] line, int firstVisible, int row)
        {
            if (_palette.SelectionInk is not { } ink || SelectedPart(firstVisible, row) is not { } part) return;
            DrawSelection(dc, firstVisible, row);
            dc.PushClip(new RectangleGeometry(part));
            _selectedInk = ink;
            try { DrawGlyphs(dc, line, row * _cellH); }
            finally { _selectedInk = null; }
            dc.Pop();
        }

        private Rect? SelectedPart(int firstVisible, int row)
        {
            if (!_hasSelection) return null;

            Ordered(out int l1, out int c1, out int l2, out int c2);

            int line = firstVisible + row;
            if (line < l1 || line > l2) return null;

            int from = line == l1 ? c1 : 0;
            int to   = line == l2 ? c2 : _buf.Cols;
            return to <= from ? null : new Rect(from * _cellW, row * _cellH, (to - from) * _cellW, _cellH);
        }

        // ═══════════════════════════════════════════════════════════
        //  COPY
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Selected text to the clipboard. Returns false when there was nothing selected, which
        /// is what lets Ctrl+C fall through to interrupt.
        /// </summary>
        internal bool CopySelection()
        {
            if (!_hasSelection) return false;

            Ordered(out int l1, out int c1, out int l2, out int c2);
            var sb = new StringBuilder();

            for (int line = l1; line <= l2 && line < _buf.TotalLines; line++)
            {
                var cells = _buf.LineAt(line);
                int from = line == l1 ? c1 : 0;
                int to   = Math.Min(line == l2 ? c2 : cells.Length, cells.Length);

                var row = new StringBuilder();
                for (int c = from; c < to; c++)
                    row.Append(cells[c].Text);

                // Trailing blanks are padding, not content: a terminal line is always Cols wide
                // whether or not anything was written to the end of it, and pasting that
                // padding back into a shell is never what anyone wants.
                sb.Append(row.ToString().TrimEnd());
                if (line < l2) sb.Append("\r\n");
            }

            string text = sb.ToString();
            if (text.Length == 0) return false;

            try { _clipboardWrite(text); }
            catch { return false; }        // another app holding the clipboard

            return true;
        }
    }
}
