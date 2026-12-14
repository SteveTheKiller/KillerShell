using System.Windows;
using System.Windows.Controls;

namespace KillerShell.Controls
{
    /// <summary>
    /// A check box for something Windows has the last word on. A click, the space bar or a screen reader asks for the
    /// change, and the box stays as it is until whoever was asked sets it.
    /// </summary>
    internal sealed class SwitchBox : CheckBox
    {
        internal static readonly RoutedEvent AskedEvent = EventManager.RegisterRoutedEvent("Asked", RoutingStrategy.Direct, typeof(RoutedEventHandler), typeof(SwitchBox));

        protected override void OnToggle() => RaiseEvent(new RoutedEventArgs(AskedEvent, this));
    }
}
