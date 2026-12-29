namespace KillerShell.Desktop
{
    /// <summary>Tells when the pointer has left a taskbar button and its previews for good (TaskPreviews.cs), for when Windows
    /// doesn't say so. Free of Windows calls and of WPF.</summary>
    internal sealed class PreviewWatch
    {
        /// <summary>How often to look, in milliseconds, and how many looks in a row have to find the pointer elsewhere.</summary>
        internal const int Every = 200;
        private const int Enough = 3;

        private bool _seen;
        private int _away;

        internal void Start()
        {
            _seen = false;
            _away = 0;
        }

        /// <summary>One look. Previews that were opened without the pointer, as by a screen reader, stay until it has been there.</summary>
        /// <param name="inUse">The keyboard is in the previews.</param>
        internal bool IsLeft(bool on, bool inUse)
        {
            _seen |= on;
            _away = on || inUse || !_seen ? 0 : _away + 1;
            return _away >= Enough;
        }
    }
}
