using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Alt+P in the list of keyboard shortcuts is called what people look for, the preview pane. The section is drawn
/// without a window; with KILLERSHELL_UI_EVIDENCE set it is saved as a picture.</summary>
public sealed class PreviewPaneShortcutTests
{
    [Fact]
    public Task AltPIsCalledThePreviewPaneInEveryLanguage() => RuntimeComponentProcess.Run(nameof(PreviewPaneShortcutScenario));
}

public static class PreviewPaneShortcutScenario
{
    private static readonly Dictionary<string, string> Names = new()
    {
        ["ar"] = "جزء المعاينة", ["bn"] = "প্রিভিউ প্যান", ["cs-CZ"] = "Panel náhledu", ["de-DE"] = "Vorschaubereich",
        ["en-US"] = "Preview pane", ["es"] = "Panel de vista previa", ["fa-IR"] = "قاب پیش‌نمایش", ["fr-FR"] = "Volet d’aperçu",
        ["he-IL"] = "חלונית תצוגה מקדימה", ["hi-IN"] = "पूर्वावलोकन पैन", ["hu-HU"] = "Előnézeti panel", ["id-ID"] = "Panel pratinjau",
        ["it-IT"] = "Riquadro di anteprima", ["ja-JP"] = "プレビュー ペイン", ["kk-KZ"] = "Алдын ала қарау тақтасы", ["ko-KR"] = "미리 보기 창",
        ["nb-NO"] = "Forhåndsvisningsrute", ["nl-NL"] = "Voorbeeldvenster", ["th-TH"] = "บานหน้าต่าง\u200Bตัวอย่าง", ["pl-PL"] = "Panel podglądu", ["pt-BR"] = "Painel de visualização",
        ["ru-RU"] = "Панель предпросмотра", ["sl-SI"] = "Podokno za predogled", ["sv-SE"] = "Förhandsgranskningspanel",
        ["tr-TR"] = "Önizleme bölmesi", ["uk-UA"] = "Панель попереднього перегляду", ["ur-PK"] = "پیش منظر پین",
        ["vi-VN"] = "Ngăn xem trước", ["zh-CN"] = "预览窗格", ["zh-TW"] = "預覽窗格",
    };

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
            var build = typeof(MainWindow).GetMethod("BuildScopeColumns", hidden)!;
            var global = Enum.Parse(build.GetParameters()[0].ParameterType, "Global");
            Grid Section() => (Grid)build.Invoke(null, [global, 150.0]);
            Draw(Section(), app);

            var wrong = new List<string>();
            foreach (var pair in Names)
            {
                var words = new ResourceDictionary { Source = new Uri($"pack://application:,,,/KillerShell;component/Strings/{pair.Key}.xaml") };
                app.Resources.MergedDictionaries.Add(words);
                var keys = Texts(Section()).Single(text => text.Text == "Alt+P");
                var label = ((Grid)keys.Parent).Children.OfType<TextBlock>().Single(text => Grid.GetColumn(text) == 1 && Grid.GetRow(text) == Grid.GetRow(keys));
                if (label.Text != pair.Value) wrong.Add(pair.Key + ": " + label.Text);
                app.Resources.MergedDictionaries.Remove(words);
            }
            Assert.Empty(wrong);
        }
        finally { app.Shutdown(); }
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root)
        => LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(child => child is TextBlock text ? [text] : Texts(child));

    private static void Draw(Grid section, Application app)
    {
        const double wide = 760, scale = 1.5;
        var card = new Border { Child = section, Padding = new Thickness(20, 10, 20, 10), Background = (Brush)app.FindResource("PaneBrush") };
        card.Measure(new Size(wide, double.PositiveInfinity));
        card.Arrange(new Rect(0, 0, wide, card.DesiredSize.Height));
        card.UpdateLayout();
        var picture = new RenderTargetBitmap((int)(wide * scale), (int)(card.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(card);
        Views.Write(picture, "shortcuts-preview-pane");
    }
}
