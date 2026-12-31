using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Alt+P in the list of keyboard shortcuts is called what people look for, the preview pane.</summary>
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
            var rows = (Array)typeof(MainWindow).GetField("KsAll", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            string Of(object row, string field) => row.GetType()
                .GetMember(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Select(member => member is FieldInfo known ? known.GetValue(row) : ((PropertyInfo)member).GetValue(row)).Single()!.ToString()!;
            string label = Of(rows.Cast<object>().Single(row => Of(row, "Keys") == "Alt+P" && Of(row, "Scope") == "Global"), "Label");

            var wrong = new List<string>();
            foreach (var pair in Names)
            {
                var words = new ResourceDictionary { Source = new Uri($"pack://application:,,,/KillerShell;component/Strings/{pair.Key}.xaml") };
                if (words[label] as string != pair.Value) wrong.Add(pair.Key + ": " + words[label]);
            }
            Assert.Empty(wrong);
        }
        finally { app.Shutdown(); }
    }
}
