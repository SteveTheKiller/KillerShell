using System;
using System.Collections.Generic;
using System.Windows;

namespace KillerShell.Controls
{
    /// <summary>
    /// A dialog that fades in as it opens and out as it closes, at the lengths and with the setting everything else
    /// follows (Anim.cs). Call it before the window adds a PreviewKeyDown handler of its own, as this one has to be first.
    /// </summary>
    internal static class DialogFade
    {
        private static readonly HashSet<Window> _leaving = [];

        /// <param name="root">What holds everything the dialog shows.</param>
        /// <param name="atOnce">True when this close shouldn't wait for a fade.</param>
        internal static void Follow(Window dialog, UIElement root, Func<bool>? atOnce = null)
        {
            // Before the first frame of a window that is really shown. One that is only drawn never gets here.
            dialog.SourceInitialized += (_, _) => root.Opacity = Anim.Enabled ? 0 : 1;
            dialog.Loaded += (_, _) => { if (root.Opacity < 1) Anim.FadeIn(root); };

            bool faded = false;
            dialog.Closing += (_, e) =>
            {
                if (e.Cancel || atOnce?.Invoke() == true || !Anim.FadeOutAndClose(dialog, ref faded)) return;
                e.Cancel = true;
                _leaving.Add(dialog);
                dialog.IsHitTestVisible = false;   // it has its answer, and a second one would replace it
            };
            dialog.PreviewKeyDown += (_, e) => e.Handled |= Leaving(dialog);
            dialog.Closed += (_, _) => _leaving.Remove(dialog);
        }

        /// <summary>It was closed and is still fading.</summary>
        internal static bool Leaving(Window dialog) => _leaving.Contains(dialog);
    }
}
