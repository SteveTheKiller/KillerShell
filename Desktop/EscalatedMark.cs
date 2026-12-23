using System.Windows;

namespace KillerShell.Desktop
{
    /// <summary>Marks a taskbar button, preview or switcher picture whose window runs as administrator. The BarButton
    /// style paints those red (BarStyles.xaml).</summary>
    public static class EscalatedMark
    {
        public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
            "IsOn", typeof(bool), typeof(EscalatedMark), new PropertyMetadata(false));

        public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);
        public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);
    }
}
