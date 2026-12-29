namespace KillerShell.Shell
{
    /// <summary>
    /// Which Ctrl+Alt presses are chords. The only ones are the pane chords, Ctrl+Alt+arrows and
    /// the same with Shift.
    /// </summary>
    public static class CtrlAltChord
    {
        /// <summary>
        /// Whether Ctrl+Alt can be a pane chord at all. With the
        /// right Alt key down on a layout that has an AltGr layer it is that layer, which gives no
        /// character on an arrow key yet still never means a chord.
        /// A layout with no AltGr layer, US included, keeps its right Ctrl+Alt chords.
        /// </summary>
        public static bool AllowsPaneChord(bool ctrl, bool alt, bool rightAltDown, bool layoutHasAltGr)
            => !(ctrl && alt && rightAltDown && layoutHasAltGr);
    }
}
