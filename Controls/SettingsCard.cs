using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using KillerShell.Tools;

namespace KillerShell.Controls
{
    /// <summary>The Windows pages' group of rows (Tools/PcPage.cs) for the parts of Settings that are written in XAML.</summary>
    [ContentProperty(nameof(Body))]
    public sealed class SettingsCard : Decorator
    {
        private FrameworkElement? _body;

        public FrameworkElement? Body
        {
            get => _body;
            set
            {
                _body = value;
                Child = value == null ? null : PcPage.Around(value);
            }
        }
    }
}
