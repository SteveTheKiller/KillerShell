using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using KillerFamily.Controls;

namespace KillerShell.Controls
{
    /// <summary>
    /// An icon that stands by itself, before a word or in a button of the app's own: Microsoft's code, and in every theme but 98SE
    /// the Killer icon in its place (<see cref="CutIcon"/>). <see cref="CutIcon.Icon"/> names the right one where the code means
    /// something else. The code's size and color are those of the text around it, or TextElement's own.
    /// </summary>
    public sealed class Sign : CutIcon
    {
        private readonly KillerFamily.Accessibility.Glyph _glyph = new()
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };

        public Sign()
        {
            Size = Smallest;
            Child = _glyph;
        }

        internal Sign(IconCode icon, double classicSize, string? brush = null) : this()
        {
            TextElement.SetFontSize(this, classicSize);
            Show(icon, brush);
        }

        public static readonly DependencyProperty CharacterProperty = DependencyProperty.Register(
            nameof(Character), typeof(string), typeof(Sign), new PropertyMetadata("", (d, e) => ((Sign)d)._glyph.Text = (string?)e.NewValue ?? ""));

        /// <summary>Microsoft's code.</summary>
        public string Character { get => (string)GetValue(CharacterProperty); set => SetValue(CharacterProperty, value); }

        /// <param name="brush">Null for the color it has.</param>
        internal void Show(IconCode icon, string? brush = null)
        {
            Character = icon.Text;
            Icon = icon.Name;
            if (brush != null) SetResourceReference(TextElement.ForegroundProperty, brush);
        }
    }

    /// <summary>Microsoft's code for an icon, which can stand alone, and the Killer icon's name where the code means something else:
    /// <c>0xE713</c>, or <c>(0xE8CB, "scroll")</c>. 0 is none.</summary>
    internal readonly struct IconCode(int code, string? name = null)
    {
        internal int Code { get; } = code;
        internal string? Name { get; } = name;
        internal string Text => Code == 0 ? "" : char.ConvertFromUtf32(Code);

        public static implicit operator IconCode(int code) => new(code);
        public static implicit operator IconCode((int Code, string Name) both) => new(both.Code, both.Name);
    }
}
