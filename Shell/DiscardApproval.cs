using System;
using System.Collections.Generic;

namespace KillerShell.Shell
{
    /// <summary>
    /// The unsaved documents the user agreed to lose when closing. An answer holds for a document only while it stays as
    /// it was then, so whatever was typed between the question and the close is asked about.
    /// </summary>
    internal sealed class DiscardApproval<T> where T : class
    {
        private readonly Dictionary<T, object> _agreed = [];

        /// <param name="unsaved">What a document holds unsaved, equal for as long as nothing changes, or null when it holds nothing.</param>
        internal bool Confirm(IEnumerable<T> open, Func<T, object?> unsaved, Func<T, bool> ask)
        {
            foreach (T document in open)
            {
                if (unsaved(document) is not { } state) continue;
                if (_agreed.TryGetValue(document, out var agreed) && agreed.Equals(state)) continue;
                if (!ask(document)) { Forget(); return false; }
                _agreed[document] = state;
            }
            return true;
        }

        internal void Forget() => _agreed.Clear();
    }
}
