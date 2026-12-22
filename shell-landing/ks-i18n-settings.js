/* KillerShell site translations: the one Settings window, and folders opening as tabs.
   Each pair is [old words, new words], applied to every translated text of that language.
   Loaded after the other translation files, because it rewrites what they set. */
(function () {
  var pairs = {
    "ar": [["إعدادات التطبيق", "الإعدادات"], ["نافذة KillerShell جديدة", "علامة تبويب جديدة في KillerShell"]],
    "bn": [["অ্যাপ সেটিংস", "সেটিংস"], ["সেটি নতুন KillerShell উইন্ডোতে খুলবে", "সেটি নতুন KillerShell ট্যাবে খুলবে"]],
    "cs": [["Nastavení aplikace", "Nastavení"], ["ji otevře v novém okně KillerShell", "ji otevře na nové kartě KillerShell"]],
    "de": [["App-Einstellungen", "Einstellungen"], ["öffnet ihn in einem neuen KillerShell-Fenster", "öffnet ihn in einem neuen KillerShell-Tab"]],
    "es": [["Configuración de la aplicación", "Configuración"], ["se abrirá en una nueva ventana de KillerShell", "se abrirá en una nueva pestaña de KillerShell"]],
    "fa": [["تنظیمات برنامه", "تنظیمات"], ["در یک پنجره جدید KillerShell باز کند", "در یک زبانه جدید KillerShell باز کند"]],
    "fr": [["Paramètres de l'application", "Paramètres"], ["l'ouvre dans une nouvelle fenêtre KillerShell", "l'ouvre dans un nouvel onglet KillerShell"]],
    "he": [["הגדרות היישום", "הגדרות"], ["פותחת אותם בחלון KillerShell חדש", "פותחת אותם בלשונית KillerShell חדשה"]],
    "hi": [["ऐप सेटिंग", "सेटिंग"], ["वह नई KillerShell विंडो में खुलता है", "वह नए KillerShell टैब में खुलता है"]],
    "hu": [["az Alkalmazásbeállítások", "a Beállítások"], ["Az Alkalmazásbeállítások", "A Beállítások"], ["az egy új KillerShell-ablakban nyílik meg", "az egy új KillerShell-lapon nyílik meg"]],
    "id": [["Pengaturan Aplikasi", "Pengaturan"], ["membukanya di jendela KillerShell baru", "membukanya di tab KillerShell baru"]],
    "it": [["Impostazioni app", "Impostazioni"], ["la apre in una nuova finestra di KillerShell", "la apre in una nuova scheda di KillerShell"]],
    "ja": [["アプリの設定", "設定"], ["新しい KillerShell ウィンドウで開きます", "新しい KillerShell タブで開きます"]],
    "kk": [["Қолданба параметрлері терезесі", "Параметрлер терезесі"], ["Қолданба параметрлерінде", "Параметрлерде"], ["ол жаңа KillerShell терезесінде ашылады", "ол жаңа KillerShell қойындысында ашылады"]],
    "ko": [["앱 설정", "설정"], ["새 KillerShell 창에서 열립니다", "새 KillerShell 탭에서 열립니다"]],
    "nb": [["Appinnstillinger", "Innstillinger"], ["i et nytt KillerShell-vindu", "i en ny KillerShell-fane"]],
    "pl": [["Ustawienia aplikacji", "Ustawienia"], ["Ustawieniach aplikacji", "Ustawieniach"], ["otworzy go w nowym oknie KillerShell", "otworzy go w nowej karcie KillerShell"]],
    "pt": [["Configurações do aplicativo", "Configurações"], ["a abre em uma nova janela do KillerShell", "a abre em uma nova aba do KillerShell"]],
    "ru": [["«Параметры приложения»", "«Параметры»"], ["«Параметрах приложения»", "«Параметрах»"], ["откроет их в новом окне KillerShell", "откроет их в новой вкладке KillerShell"]],
    "sl": [["Nastavitve aplikacije", "Nastavitve"], ["Nastavitvah aplikacije", "Nastavitvah"], ["jo odpre v novem oknu KillerShell", "jo odpre v novem zavihku KillerShell"]],
    "sv": [["Appinställningar", "Inställningar"], ["i ett nytt KillerShell-fönster när du dubbelklickar", "i en ny KillerShell-flik när du dubbelklickar"]],
    "tr": [["Uygulama Ayarları'nda", "Ayarlar'da"], ["onu yeni bir KillerShell penceresinde açar", "onu yeni bir KillerShell sekmesinde açar"]],
    "uk": [["«Параметри застосунку»", "«Параметри»"], ["«Параметрах застосунку»", "«Параметрах»"], ["відкриє їх у новому вікні KillerShell", "відкриє їх у новій вкладці KillerShell"]],
    "ur": [["ایپ سیٹنگز", "ترتیبات"], ["ایپ کی ترتیبات", "ترتیبات"], ["اسے نئی KillerShell ونڈو میں کھولتا ہے", "اسے نئے KillerShell ٹیب میں کھولتا ہے"]],
    "vi": [["Cài đặt ứng dụng", "Cài đặt"], ["trong một cửa sổ KillerShell mới", "trong một tab KillerShell mới"]],
    "zh-cn": [["应用设置", "设置"], ["会在新的 KillerShell 窗口中打开", "会在新的 KillerShell 标签页中打开"]],
    "zh": [["應用程式設定", "設定"], ["會在新的 KillerShell 視窗中開啟", "會在新的 KillerShell 分頁中開啟"]]
  };
  for (var lang in pairs) {
    var dict = I18N[lang];
    if (!dict) continue;
    for (var key in dict) {
      if (typeof dict[key] !== 'string') continue;
      pairs[lang].forEach(function (pair) { dict[key] = dict[key].split(pair[0]).join(pair[1]); });
    }
  }
})();
