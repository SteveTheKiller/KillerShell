// KillerMCP 2.0 on the MCP page, in every language. The English text is in mcp.html.
// Load after the other ks-i18n files and before ks.js.
(function () {
  var keys = ["mcp_linux", "sh_tools_intro", "sh_tool_7_b", "sh_tool_11_t", "sh_tool_11_b", "sh_tool_12_t", "sh_tool_12_b", "sh_priv_4"];
  var texts = {
  "ar": [
      "يعمل KillerMCP أيضًا على Linux بنظام 64 بت، لكن أدوات KillerShell فيه تعمل على Windows فقط. <a href=\"https://killertools.net/mcp\">تنزيلات Linux والإعداد</a>",
      "يعرض KillerMCP إحدى عشرة أداة محدودة وللقراءة فقط من KillerShell، إضافةً إلى أداتين تحفظان قائمة محتويات مجلد.",
      "أعِد أحدث المدخلات من سجل التطبيقات أو سجل النظام أو سجل الأمان (Application أو System أو Security)، مع التصفية حسب المستوى أو النص.",
      "اعثر على ما يستهلك المساحة",
      "اعرض أكبر المجلدات والملفات تحت دليل محلي واحد.",
      "احفظ قائمة محتويات مجلد",
      "احفظ قائمة محتويات دليل في ملف PDF جديد أو في ملاحظة داخل KillerNotes.",
      "الأداتان اللتان تحفظان قائمة محتويات مجلد استثناء من ذلك. تكتب كل منهما ملف PDF أو ملاحظة جديدة ولا تستبدل ملفًا موجودًا أبدًا."
  ],
  "he": [
      "KillerMCP פועל גם ב-Linux של 64 סיביות, אבל כלי KillerShell שלו פועלים רק ב-Windows. <a href=\"https://killertools.net/mcp\">הורדות והגדרה ל-Linux</a>",
      "KillerMCP חושף אחד עשר כלי KillerShell מוגבלים לקריאה בלבד, ועוד שניים ששומרים רשימת תיקייה.",
      "החזרת רשומות אחרונות מיומני Application, System או Security, עם סינון לפי רמה או טקסט.",
      "מציאת מה שתופס מקום",
      "דיווח על התיקיות והקבצים הגדולים ביותר בתוך ספרייה מקומית אחת.",
      "שמירת רשימת תיקייה",
      "שמירת רשימת ספרייה כקובץ PDF חדש או כהערה ב-KillerNotes.",
      "שני הכלים ששומרים רשימת תיקייה הם היוצא מן הכלל. כל אחד מהם כותב קובץ PDF או הערה חדשים ולעולם לא מחליף קובץ קיים."
  ],
  "fa": [
      "KillerMCP روی Linux ۶۴ بیتی هم اجرا می‌شود، اما ابزارهای KillerShell آن فقط روی Windows کار می‌کنند. <a href=\"https://killertools.net/mcp\">دانلودها و راه‌اندازی Linux</a>",
      "KillerMCP یازده ابزار محدود و فقط‌خواندنی KillerShell را در اختیار می‌گذارد، به‌علاوه دو ابزار که فهرست یک پوشه را ذخیره می‌کنند.",
      "ورودی‌های اخیر گزارش Application، System یا Security را برمی‌گرداند، با فیلتر بر اساس سطح یا متن.",
      "یافتن آنچه فضا را اشغال می‌کند",
      "بزرگ‌ترین پوشه‌ها و فایل‌های یک پوشه محلی را گزارش می‌دهد.",
      "ذخیره فهرست پوشه",
      "فهرست یک پوشه را به‌صورت PDF جدید یا یادداشتی در KillerNotes ذخیره می‌کند.",
      "دو ابزاری که فهرست پوشه را ذخیره می‌کنند استثنا هستند. هرکدام یک PDF یا یادداشت جدید می‌نویسند و هرگز فایل موجودی را جایگزین نمی‌کنند."
  ],
  "ur": [
      "KillerMCP 64 بٹ Linux پر بھی چلتا ہے، لیکن اس کے KillerShell ٹولز صرف Windows پر کام کرتے ہیں۔ <a href=\"https://killertools.net/mcp\">Linux ڈاؤن لوڈز اور سیٹ اپ</a>",
      "KillerMCP گیارہ محدود، صرف پڑھنے والے KillerShell ٹولز پیش کرتا ہے، ساتھ دو ٹولز جو فولڈر کی فہرست محفوظ کرتے ہیں۔",
      "Application، System یا Security لاگ کے حالیہ اندراجات لوٹائیں، سطح یا متن کے مطابق فلٹر کر کے۔",
      "دیکھیں کیا جگہ گھیرتا ہے",
      "ایک مقامی ڈائریکٹری کے تحت سب سے بڑے فولڈرز اور فائلیں بتائیں۔",
      "فولڈر کی فہرست محفوظ کریں",
      "ڈائریکٹری کی فہرست کو نئی PDF کے طور پر یا KillerNotes میں نوٹ کے طور پر محفوظ کریں۔",
      "فولڈر کی فہرست محفوظ کرنے والے دونوں ٹولز اس سے مستثنیٰ ہیں۔ ہر ایک نئی PDF یا نوٹ لکھتا ہے اور کسی موجودہ فائل کو کبھی تبدیل نہیں کرتا۔"
  ],
  "hi": [
      "KillerMCP 64-बिट Linux पर भी चलता है, लेकिन इसके KillerShell टूल केवल Windows पर काम करते हैं। <a href=\"https://killertools.net/mcp\">Linux डाउनलोड और सेटअप</a>",
      "KillerMCP KillerShell के ग्यारह सीमित, केवल-पढ़ने वाले टूल देता है, साथ में दो टूल जो फ़ोल्डर की सूची सहेजते हैं।",
      "Application, System या Security लॉग की हाल की प्रविष्टियाँ लौटाएँ, स्तर या टेक्स्ट के अनुसार फ़िल्टर करके।",
      "देखें कि जगह कौन घेरता है",
      "किसी एक स्थानीय निर्देशिका के अंतर्गत सबसे बड़े फ़ोल्डर और फ़ाइलें बताएँ।",
      "फ़ोल्डर की सूची सहेजें",
      "निर्देशिका की सूची को नई PDF के रूप में या KillerNotes में नोट के रूप में सहेजें।",
      "फ़ोल्डर की सूची सहेजने वाले दो टूल इसके अपवाद हैं। हर एक नई PDF या नोट लिखता है और किसी मौजूदा फ़ाइल को कभी नहीं बदलता।"
  ],
  "id": [
      "KillerMCP juga berjalan di Linux 64-bit, tetapi alat KillerShell-nya hanya berfungsi di Windows. <a href=\"https://killertools.net/mcp\">Unduhan dan penyiapan Linux</a>",
      "KillerMCP menyediakan sebelas alat KillerShell yang terbatas dan hanya-baca, ditambah dua alat yang menyimpan daftar folder.",
      "Kembalikan entri log Application, System, atau Security terbaru, difilter menurut level atau teks.",
      "Temukan apa yang memakai ruang",
      "Laporkan folder dan file terbesar di bawah satu direktori lokal.",
      "Simpan daftar folder",
      "Simpan daftar direktori sebagai PDF baru atau sebagai catatan di KillerNotes.",
      "Dua alat yang menyimpan daftar folder adalah pengecualiannya. Masing-masing menulis PDF atau catatan baru dan tidak pernah menimpa file yang sudah ada."
  ],
  "bn": [
      "KillerMCP ৬৪-বিট Linux-এও চলে, কিন্তু এর KillerShell টুল শুধু Windows-এ কাজ করে। <a href=\"https://killertools.net/mcp\">Linux ডাউনলোড ও সেটআপ</a>",
      "KillerMCP এগারোটি সীমাবদ্ধ, শুধু-পড়া KillerShell টুল দেয়, সঙ্গে ফোল্ডারের তালিকা সংরক্ষণ করে এমন দুটি টুল।",
      "অ্যাপ্লিকেশন, সিস্টেম বা সিকিউরিটি লগের সাম্প্রতিক এন্ট্রি ফেরত দেয়, স্তর বা টেক্সট অনুযায়ী ফিল্টার করে।",
      "কী জায়গা নিচ্ছে তা খোঁজা",
      "একটি স্থানীয় ডিরেক্টরির নিচে সবচেয়ে বড় ফোল্ডার ও ফাইলগুলো জানায়।",
      "ফোল্ডারের তালিকা সংরক্ষণ",
      "ডিরেক্টরির তালিকা নতুন PDF হিসেবে বা KillerNotes-এ নোট হিসেবে সংরক্ষণ করে।",
      "ফোল্ডারের তালিকা সংরক্ষণ করে এমন দুটি টুল এর ব্যতিক্রম। প্রতিটি নতুন PDF বা নোট লেখে এবং কখনও বিদ্যমান ফাইল প্রতিস্থাপন করে না।"
  ],
  "cs": [
      "KillerMCP běží také na 64bitovém Linuxu, ale jeho nástroje KillerShell fungují pouze ve Windows. <a href=\"https://killertools.net/mcp\">Stažení a nastavení pro Linux</a>",
      "KillerMCP zpřístupňuje jedenáct omezených nástrojů KillerShell, které pouze čtou, a k nim dva, které ukládají výpis složky.",
      "Vrátí nedávné záznamy z protokolů Aplikace, Systém nebo Zabezpečení, filtrované podle úrovně nebo textu.",
      "Zjistí, co zabírá místo",
      "Vypíše největší složky a soubory v jednom místním adresáři.",
      "Uloží výpis složky",
      "Uloží výpis adresáře jako nové PDF nebo jako poznámku v KillerNotes.",
      "Výjimkou jsou dva nástroje, které ukládají výpis složky. Každý zapíše nové PDF nebo novou poznámku a nikdy nenahradí existující soubor."
  ],
  "de": [
      "KillerMCP läuft auch unter 64-Bit-Linux, aber seine KillerShell-Werkzeuge funktionieren nur unter Windows. <a href=\"https://killertools.net/mcp\">Linux-Downloads und Einrichtung</a>",
      "KillerMCP stellt elf begrenzte, schreibgeschützte KillerShell-Werkzeuge bereit, dazu zwei, die eine Ordnerliste speichern.",
      "Aktuelle Einträge aus den Protokollen Anwendung, System oder Sicherheit zurückgeben, gefiltert nach Stufe oder Text.",
      "Platzverbrauch finden",
      "Die größten Ordner und Dateien unter einem lokalen Verzeichnis ausgeben.",
      "Ordnerliste speichern",
      "Eine Verzeichnisliste als neues PDF oder als Notiz in KillerNotes speichern.",
      "Die beiden Werkzeuge, die eine Ordnerliste speichern, sind die Ausnahme. Jedes schreibt ein neues PDF oder eine neue Notiz und ersetzt nie eine vorhandene Datei."
  ],
  "es": [
      "KillerMCP también funciona en Linux de 64 bits, pero sus herramientas de KillerShell solo funcionan en Windows. <a href=\"https://killertools.net/mcp\">Descargas y configuración de Linux</a>",
      "KillerMCP ofrece once herramientas de KillerShell limitadas y de solo lectura, además de dos que guardan una lista de carpeta.",
      "Devuelve las entradas recientes de los registros Aplicación, Sistema o Seguridad, filtradas por nivel o texto.",
      "Encuentra qué ocupa espacio",
      "Informa de las carpetas y los archivos más grandes dentro de un directorio local.",
      "Guarda una lista de carpeta",
      "Guarda la lista de un directorio como un PDF nuevo o como una nota en KillerNotes.",
      "Las dos herramientas que guardan una lista de carpeta son la excepción. Cada una escribe un PDF o una nota nueva y nunca reemplaza un archivo existente."
  ],
  "fr": [
      "KillerMCP fonctionne aussi sous Linux 64 bits, mais ses outils KillerShell ne fonctionnent que sous Windows. <a href=\"https://killertools.net/mcp\">Téléchargements et configuration pour Linux</a>",
      "KillerMCP expose onze outils KillerShell bornés et en lecture seule, plus deux qui enregistrent une liste de dossier.",
      "Renvoyer les entrées récentes des journaux Application, Système ou Sécurité, filtrées par niveau ou par texte.",
      "Trouver ce qui occupe l'espace",
      "Signaler les plus gros dossiers et fichiers d'un répertoire local.",
      "Enregistrer une liste de dossier",
      "Enregistrer la liste d'un répertoire dans un nouveau PDF ou dans une note KillerNotes.",
      "Les deux outils qui enregistrent une liste de dossier font exception. Chacun écrit un nouveau PDF ou une nouvelle note et ne remplace jamais un fichier existant."
  ],
  "it": [
      "KillerMCP funziona anche su Linux a 64 bit, ma i suoi strumenti di KillerShell funzionano solo su Windows. <a href=\"https://killertools.net/mcp\">Download e configurazione per Linux</a>",
      "KillerMCP offre undici strumenti di KillerShell limitati e di sola lettura, più due che salvano un elenco di cartella.",
      "Restituisce le voci recenti dei registri Applicazione, Sistema o Sicurezza, filtrate per livello o testo.",
      "Trova cosa occupa spazio",
      "Riporta le cartelle e i file più grandi in una directory locale.",
      "Salva un elenco di cartella",
      "Salva l'elenco di una directory come nuovo PDF o come nota in KillerNotes.",
      "I due strumenti che salvano un elenco di cartella sono l'eccezione. Ciascuno scrive un nuovo PDF o una nuova nota e non sostituisce mai un file esistente."
  ],
  "ja": [
      "KillerMCP は 64 ビット版 Linux でも動作しますが、KillerShell のツールは Windows でのみ動作します。<a href=\"https://killertools.net/mcp\">Linux のダウンロードとセットアップ</a>",
      "KillerMCP は、範囲が制限された読み取り専用の KillerShell ツールを 11 個提供します。フォルダー一覧を保存するツールがさらに 2 個あります。",
      "アプリケーション、システム、セキュリティ ログの最近のエントリを、レベルまたはテキストで絞り込んで返します。",
      "容量を使っているものを調べる",
      "1 つのローカル ディレクトリ内で最も大きいフォルダーとファイルを報告します。",
      "フォルダー一覧を保存",
      "ディレクトリの一覧を新しい PDF として、または KillerNotes のノートとして保存します。",
      "フォルダー一覧を保存する 2 つのツールは例外です。どちらも新しい PDF またはノートを書き込み、既存のファイルを置き換えることはありません。"
  ],
  "ko": [
      "KillerMCP는 64비트 Linux에서도 실행되지만, KillerShell 도구는 Windows에서만 작동합니다. <a href=\"https://killertools.net/mcp\">Linux 다운로드 및 설정</a>",
      "KillerMCP는 범위가 제한된 읽기 전용 KillerShell 도구 11개와 폴더 목록을 저장하는 도구 2개를 제공합니다.",
      "응용 프로그램, 시스템, 보안 로그의 최근 항목을 수준 또는 텍스트로 필터링하여 반환합니다.",
      "공간을 차지하는 항목 찾기",
      "로컬 디렉터리 하나 아래에서 가장 큰 폴더와 파일을 보고합니다.",
      "폴더 목록 저장",
      "디렉터리 목록을 새 PDF 또는 KillerNotes의 노트로 저장합니다.",
      "폴더 목록을 저장하는 두 도구는 예외입니다. 각 도구는 새 PDF나 노트를 쓰며 기존 파일을 절대 바꾸지 않습니다."
  ],
  "kk": [
      "KillerMCP 64 биттік Linux жүйесінде де жұмыс істейді, бірақ оның KillerShell құралдары тек Windows жүйесінде жұмыс істейді. <a href=\"https://killertools.net/mcp\">Linux жүктеп алу және орнату</a>",
      "KillerMCP он бір шектеулі, тек оқуға арналған KillerShell құралын ұсынады, сонымен қатар қалта тізімін сақтайтын екі құрал бар.",
      "«Қолданба», «Жүйе» немесе «Қауіпсіздік» журналдарының соңғы жазбаларын деңгей немесе мәтін бойынша сүзіп қайтарады.",
      "Орынды не алатынын табу",
      "Бір жергілікті каталогтағы ең үлкен қалталар мен файлдарды көрсетеді.",
      "Қалта тізімін сақтау",
      "Каталог тізімін жаңа PDF ретінде немесе KillerNotes ішіндегі жазба ретінде сақтайды.",
      "Қалта тізімін сақтайтын екі құрал ерекшелік болып табылады. Әрқайсысы жаңа PDF немесе жазба жазады және бар файлды ешқашан ауыстырмайды."
  ],
  "nb": [
      "KillerMCP kjører også på 64-biters Linux, men KillerShell-verktøyene fungerer bare på Windows. <a href=\"https://killertools.net/mcp\">Linux-nedlastinger og oppsett</a>",
      "KillerMCP gir tilgang til elleve begrensede KillerShell-verktøy som bare leser, pluss to som lagrer en mappeliste.",
      "Returner nylige oppføringer fra loggene Program, System eller Sikkerhet, filtrert etter nivå eller tekst.",
      "Finn det som bruker plass",
      "Rapporter de største mappene og filene under én lokal katalog.",
      "Lagre en mappeliste",
      "Lagre en katalogliste som en ny PDF eller som et notat i KillerNotes.",
      "De to verktøyene som lagrer en mappeliste er unntaket. Hvert av dem skriver en ny PDF eller et nytt notat og erstatter aldri en eksisterende fil."
  ],
  "pl": [
      "KillerMCP działa także w 64-bitowym systemie Linux, ale jego narzędzia KillerShell działają tylko w systemie Windows. <a href=\"https://killertools.net/mcp\">Pobieranie i konfiguracja dla systemu Linux</a>",
      "KillerMCP udostępnia jedenaście ograniczonych narzędzi KillerShell tylko do odczytu oraz dwa, które zapisują listę folderu.",
      "Zwraca najnowsze wpisy z dzienników Aplikacja, System lub Zabezpieczenia, filtrowane według poziomu lub tekstu.",
      "Znajdowanie tego, co zajmuje miejsce",
      "Raportuje największe foldery i pliki w jednym katalogu lokalnym.",
      "Zapis listy folderu",
      "Zapisuje listę katalogu jako nowy plik PDF lub jako notatkę w KillerNotes.",
      "Wyjątkiem są dwa narzędzia, które zapisują listę folderu. Każde z nich tworzy nowy plik PDF lub nową notatkę i nigdy nie zastępuje istniejącego pliku."
  ],
  "hu": [
      "A KillerMCP 64 bites Linuxon is fut, de a KillerShell-eszközei csak Windowson működnek. <a href=\"https://killertools.net/mcp\">Linux-letöltések és beállítás</a>",
      "A KillerMCP tizenegy korlátozott, csak olvasható KillerShell-eszközt tesz elérhetővé, valamint kettőt, amely mappalistát ment.",
      "Friss bejegyzések visszaadása az Alkalmazás, a Rendszer vagy a Biztonság naplóból, szint vagy szöveg szerint szűrve.",
      "A helyfoglalók megkeresése",
      "A legnagyobb mappák és fájlok jelentése egyetlen helyi könyvtáron belül.",
      "Mappalista mentése",
      "Egy könyvtárlista mentése új PDF-ként vagy jegyzetként a KillerNotes-ban.",
      "A mappalistát mentő két eszköz a kivétel. Mindegyik új PDF-et vagy jegyzetet ír, és soha nem cserél le meglévő fájlt."
  ],
  "pt": [
      "O KillerMCP também funciona no Linux de 64 bits, mas as ferramentas do KillerShell funcionam apenas no Windows. <a href=\"https://killertools.net/mcp\">Downloads e configuração para Linux</a>",
      "O KillerMCP oferece onze ferramentas do KillerShell limitadas e somente leitura, além de duas que salvam uma lista de pasta.",
      "Retorna entradas recentes dos logs Aplicativo, Sistema ou Segurança, filtradas por nível ou texto.",
      "Encontrar o que ocupa espaço",
      "Informa as maiores pastas e arquivos em um diretório local.",
      "Salvar uma lista de pasta",
      "Salva a lista de um diretório como um novo PDF ou como uma nota no KillerNotes.",
      "As duas ferramentas que salvam uma lista de pasta são a exceção. Cada uma grava um novo PDF ou uma nova nota e nunca substitui um arquivo existente."
  ],
  "ru": [
      "KillerMCP работает и в 64-разрядной Linux, но его инструменты KillerShell работают только в Windows. <a href=\"https://killertools.net/mcp\">Загрузки и настройка для Linux</a>",
      "KillerMCP предоставляет одиннадцать ограниченных инструментов KillerShell только для чтения и ещё два, которые сохраняют список папки.",
      "Возвращает недавние записи журналов «Приложение», «Система» или «Безопасность» с фильтрацией по уровню или тексту.",
      "Поиск того, что занимает место",
      "Показывает самые большие папки и файлы в одном локальном каталоге.",
      "Сохранение списка папки",
      "Сохраняет список каталога в новый PDF-файл или в заметку в KillerNotes.",
      "Исключение составляют два инструмента, которые сохраняют список папки. Каждый из них записывает новый PDF-файл или новую заметку и никогда не заменяет существующий файл."
  ],
  "sl": [
      "KillerMCP deluje tudi v 64-bitnem sistemu Linux, vendar orodja KillerShell delujejo samo v sistemu Windows. <a href=\"https://killertools.net/mcp\">Prenosi in nastavitev za Linux</a>",
      "KillerMCP ponuja enajst omejenih orodij KillerShell samo za branje, poleg tega pa še dve, ki shranita seznam mape.",
      "Pridobite nedavne vnose dnevnikov Application, System ali Security, filtrirane po ravni ali besedilu.",
      "Iskanje porabnikov prostora",
      "Sporoči največje mape in datoteke v enem krajevnem imeniku.",
      "Shranjevanje seznama mape",
      "Shrani seznam imenika kot nov PDF ali kot zapisek v KillerNotes.",
      "Izjemi sta dve orodji, ki shranita seznam mape. Vsako zapiše nov PDF ali zapisek in nikoli ne nadomesti obstoječe datoteke."
  ],
  "sv": [
      "KillerMCP körs även på 64-bitars Linux, men KillerShell-verktygen fungerar bara på Windows. <a href=\"https://killertools.net/mcp\">Linux-nedladdningar och installation</a>",
      "KillerMCP exponerar elva begränsade, skrivskyddade KillerShell-verktyg, plus två som sparar en mapplista.",
      "Returnera senaste poster från loggarna Application, System eller Security, filtrerade efter nivå eller text.",
      "Hitta vad som tar plats",
      "Rapportera de största mapparna och filerna under en lokal katalog.",
      "Spara en mapplista",
      "Spara en kataloglista som en ny PDF eller som en anteckning i KillerNotes.",
      "De två verktygen som sparar en mapplista är undantaget. Vart och ett skriver en ny PDF eller anteckning och ersätter aldrig en befintlig fil."
  ],
  "tr": [
      "KillerMCP 64 bit Linux üzerinde de çalışır, ancak KillerShell araçları yalnızca Windows'ta çalışır. <a href=\"https://killertools.net/mcp\">Linux indirmeleri ve kurulum</a>",
      "KillerMCP, sınırlı ve salt okunur on bir KillerShell aracının yanı sıra klasör listesini kaydeden iki araç sunar.",
      "Uygulama, Sistem veya Güvenlik günlüklerindeki son kayıtları düzeye veya metne göre süzerek döndürür.",
      "Yer kaplayanı bulma",
      "Tek bir yerel dizin altındaki en büyük klasörleri ve dosyaları bildirir.",
      "Klasör listesini kaydetme",
      "Bir dizin listesini yeni bir PDF olarak veya KillerNotes'ta bir not olarak kaydeder.",
      "Klasör listesini kaydeden iki araç bunun istisnasıdır. Her biri yeni bir PDF veya not yazar ve mevcut bir dosyanın yerine asla geçmez."
  ],
  "uk": [
      "KillerMCP працює і в 64-бітній Linux, але його інструменти KillerShell працюють лише у Windows. <a href=\"https://killertools.net/mcp\">Завантаження та налаштування для Linux</a>",
      "KillerMCP надає одинадцять обмежених інструментів KillerShell лише для читання та ще два, які зберігають список папки.",
      "Повертає недавні записи журналів «Програма», «Система» або «Безпека» з фільтруванням за рівнем або текстом.",
      "Пошук того, що займає місце",
      "Показує найбільші папки й файли в одному локальному каталозі.",
      "Збереження списку папки",
      "Зберігає список каталогу як новий PDF або як нотатку в KillerNotes.",
      "Виняток становлять два інструменти, які зберігають список папки. Кожен записує новий PDF або нову нотатку й ніколи не замінює наявний файл."
  ],
  "vi": [
      "KillerMCP cũng chạy trên Linux 64 bit, nhưng các công cụ KillerShell của nó chỉ hoạt động trên Windows. <a href=\"https://killertools.net/mcp\">Tải xuống và thiết lập cho Linux</a>",
      "KillerMCP cung cấp mười một công cụ KillerShell chỉ đọc và có giới hạn, cùng hai công cụ lưu danh sách thư mục.",
      "Trả về các mục gần đây trong nhật ký Ứng dụng, Hệ thống hoặc Bảo mật, lọc theo mức độ hoặc văn bản.",
      "Tìm thứ chiếm dung lượng",
      "Báo cáo các thư mục và tệp lớn nhất trong một thư mục cục bộ.",
      "Lưu danh sách thư mục",
      "Lưu danh sách của một thư mục thành PDF mới hoặc thành ghi chú trong KillerNotes.",
      "Hai công cụ lưu danh sách thư mục là ngoại lệ. Mỗi công cụ ghi một PDF hoặc ghi chú mới và không bao giờ thay thế tệp hiện có."
  ],
  "zh-cn": [
      "KillerMCP 也可在 64 位 Linux 上运行，但其 KillerShell 工具只能在 Windows 上使用。<a href=\"https://killertools.net/mcp\">Linux 下载与设置</a>",
      "KillerMCP 提供十一个有范围限制的只读 KillerShell 工具，另有两个用于保存文件夹列表的工具。",
      "返回应用程序、系统或安全日志中的近期条目，可按级别或文本筛选。",
      "查找占用空间的内容",
      "报告某个本地目录下最大的文件夹和文件。",
      "保存文件夹列表",
      "将目录列表保存为新的 PDF，或保存为 KillerNotes 中的笔记。",
      "保存文件夹列表的两个工具是例外。它们各自写入新的 PDF 或笔记，绝不会替换现有文件。"
  ],
  "zh": [
      "KillerMCP 也可在 64 位元 Linux 上執行，但其 KillerShell 工具只能在 Windows 上使用。<a href=\"https://killertools.net/mcp\">Linux 下載與設定</a>",
      "KillerMCP 提供十一個有範圍限制的唯讀 KillerShell 工具，另有兩個用於儲存資料夾清單的工具。",
      "傳回應用程式、系統或安全性記錄中的近期項目，可依等級或文字篩選。",
      "找出佔用空間的項目",
      "回報某個本機目錄下最大的資料夾和檔案。",
      "儲存資料夾清單",
      "將目錄清單儲存為新的 PDF，或儲存為 KillerNotes 中的筆記。",
      "儲存資料夾清單的兩個工具是例外。它們各自寫入新的 PDF 或筆記，絕不會取代現有檔案。"
  ]
  };
  // The bold opening of sh_priv_1. Two tools now write a new file, so the rest of that text stays and only this changes.
  var leads = {
    "ar": "أدوات KillerShell في MCP للقراءة فقط، مع استثناء واحد.",
    "he": "כלי KillerShell MCP הם לקריאה בלבד, עם יוצא מן הכלל אחד.",
    "fa": "ابزارهای MCP در KillerShell فقط‌خواندنی هستند، با یک استثنا.",
    "ur": "KillerShell کے MCP ٹولز صرف پڑھنے والے ہیں، ایک استثنا کے ساتھ۔",
    "hi": "KillerShell के MCP टूल केवल-पढ़ने वाले हैं, एक अपवाद के साथ।",
    "id": "Alat MCP KillerShell hanya-baca, dengan satu pengecualian.",
    "sl": "Orodja KillerShell MCP so samo za branje, z eno izjemo.",
    "vi": "Các công cụ MCP của KillerShell chỉ đọc, với một ngoại lệ.",
    "hu": "A KillerShell MCP-eszközei csak olvashatók, egy kivétellel.",
    "pl": "Narzędzia MCP KillerShell są tylko do odczytu, z jednym wyjątkiem.",
    "es": "Las herramientas MCP de KillerShell son de solo lectura, con una excepción.",
    "de": "Die MCP-Werkzeuge von KillerShell sind schreibgeschützt, mit einer Ausnahme.",
    "fr": "Les outils MCP de KillerShell sont en lecture seule, à une exception près.",
    "tr": "KillerShell MCP araçları bir istisna dışında salt okunurdur.",
    "zh-cn": "KillerShell 的 MCP 工具都是只读的，只有一个例外。",
    "zh": "KillerShell 的 MCP 工具都是唯讀的，只有一個例外。",
    "cs": "Nástroje MCP pro KillerShell jsou pouze pro čtení, s jednou výjimkou.",
    "ja": "KillerShell の MCP ツールは、1 つの例外を除いて読み取り専用です。",
    "bn": "KillerShell-এর MCP টুলগুলি শুধু পড়ার জন্য, একটি ব্যতিক্রম ছাড়া।",
    "it": "Gli strumenti MCP di KillerShell sono di sola lettura, con un'eccezione.",
    "ru": "Инструменты MCP KillerShell работают только для чтения, за одним исключением.",
    "kk": "KillerShell MCP құралдары бір ерекшелікті қоспағанда тек оқуға арналған.",
    "ko": "KillerShell MCP 도구는 한 가지 예외를 제외하고 읽기 전용입니다.",
    "pt": "As ferramentas MCP do KillerShell são somente leitura, com uma exceção.",
    "sv": "KillerShells MCP-verktyg är skrivskyddade, med ett undantag.",
    "uk": "Інструменти MCP KillerShell працюють лише для читання, за одним винятком.",
    "nb": "KillerShells MCP-verktøy er skrivebeskyttet, med ett unntak."
  };
  Object.keys(texts).forEach(function (locale) {
    if (!I18N[locale]) return;
    keys.forEach(function (key, i) { I18N[locale][key] = texts[locale][i]; });
    if (leads[locale] && I18N[locale].sh_priv_1)
      I18N[locale].sh_priv_1 = I18N[locale].sh_priv_1.replace(/<strong>[\s\S]*?<\/strong>/, "<strong>" + leads[locale] + "</strong>");
  });

  // Two cards that join older ones, and one more example.
  var cardKeys = ["sh_card_files_t", "sh_card_files_b", "sh_ex_9", "sh_card_space_t", "sh_card_space_b"];
  var cards = {
    "de": ["Ordner durchsehen", "Einen Ordner auflisten, Größe, Daten, Typ und Attribute eines Elements lesen oder die Liste als neues PDF oder als KillerNotes-Notiz speichern.", "killer zeige die Dateien in C:\\Projects", "Laufwerke und Speicherplatz prüfen", "Typ, Kapazität und freien Speicher jedes Laufwerks anzeigen und die größten Ordner und Dateien in einem Ordner finden."],
    "fr": ["Parcourir les dossiers", "Lister un dossier, lire la taille, les dates, le type et les attributs d'un élément, ou enregistrer la liste dans un nouveau PDF ou une note KillerNotes.", "killer liste les fichiers de C:\\Projects", "Vérifier les lecteurs et l'espace disque", "Voir le type, la capacité et l'espace libre de chaque lecteur, et trouver les plus gros dossiers et fichiers d'un dossier."],
    "es": ["Revisa carpetas", "Muestra el contenido de una carpeta, lee el tamaño, las fechas, el tipo y los atributos de un elemento, o guarda la lista como un PDF nuevo o una nota de KillerNotes.", "killer muestra los archivos de C:\\Projects", "Comprueba las unidades y el espacio", "Muestra el tipo, la capacidad y el espacio libre de cada unidad, y encuentra las carpetas y los archivos más grandes de una carpeta."],
    "it": ["Esplora le cartelle", "Elenca una cartella, legge dimensione, date, tipo e attributi di un elemento, oppure salva l'elenco come nuovo PDF o come nota di KillerNotes.", "killer elenca i file in C:\\Projects", "Controlla unità e spazio su disco", "Mostra tipo, capacità e spazio libero di ogni unità e trova le cartelle e i file più grandi in una cartella."],
    "pt": ["Examinar pastas", "Lista uma pasta, lê o tamanho, as datas, o tipo e os atributos de um item, ou salva a lista como um novo PDF ou uma nota do KillerNotes.", "killer liste os arquivos em C:\\Projects", "Verificar unidades e espaço em disco", "Mostra o tipo, a capacidade e o espaço livre de cada unidade e encontra as maiores pastas e arquivos de uma pasta."],
    "nb": ["Se gjennom mapper", "Vis innholdet i en mappe, les størrelse, datoer, type og attributter for et element, eller lagre listen som en ny PDF eller et KillerNotes-notat.", "killer vis filene i C:\\Projects", "Sjekk stasjoner og diskplass", "Se type, kapasitet og ledig plass for hver stasjon, og finn de største mappene og filene i en mappe."],
    "sv": ["Titta igenom mappar", "Lista en mapp, läs storlek, datum, typ och attribut för ett objekt, eller spara listan som en ny PDF eller en KillerNotes-anteckning.", "killer lista filerna i C:\\Projects", "Kontrollera enheter och diskutrymme", "Se typ, kapacitet och ledigt utrymme för varje enhet, och hitta de största mapparna och filerna i en mapp."],
    "pl": ["Przeglądanie folderów", "Pokazuje zawartość folderu, odczytuje rozmiar, daty, typ i atrybuty elementu albo zapisuje listę jako nowy plik PDF lub notatkę KillerNotes.", "killer pokaż pliki w C:\\Projects", "Sprawdzanie dysków i miejsca", "Pokazuje typ, pojemność i wolne miejsce każdego dysku oraz znajduje największe foldery i pliki w folderze."],
    "cs": ["Prochází složky", "Vypíše složku, přečte velikost, data, typ a atributy položky nebo uloží výpis jako nové PDF či poznámku KillerNotes.", "killer vypiš soubory v C:\\Projects", "Zkontroluje jednotky a místo na disku", "Ukáže typ, kapacitu a volné místo každé jednotky a najde největší složky a soubory ve složce."],
    "sl": ["Pregledovanje map", "Izpiše vsebino mape, prebere velikost, datume, vrsto in atribute elementa ali seznam shrani kot nov PDF ali zapisek KillerNotes.", "killer pokaži datoteke v C:\\Projects", "Preverjanje pogonov in prostora", "Pokaže vrsto, zmogljivost in prosti prostor vsakega pogona ter poišče največje mape in datoteke v mapi."],
    "hu": ["Mappák áttekintése", "Egy mappa tartalmának listázása, egy elem méretének, dátumainak, típusának és attribútumainak beolvasása, vagy a lista mentése új PDF-ként vagy KillerNotes-jegyzetként.", "killer listázd a C:\\Projects mappa fájljait", "Meghajtók és tárhely ellenőrzése", "Az egyes meghajtók típusának, kapacitásának és szabad helyének megjelenítése, valamint egy mappa legnagyobb mappáinak és fájljainak megkeresése."],
    "tr": ["Klasörlere göz atma", "Bir klasörü listeler, bir öğenin boyutunu, tarihlerini, türünü ve özniteliklerini okur ya da listeyi yeni bir PDF veya KillerNotes notu olarak kaydeder.", "killer C:\\Projects içindeki dosyaları listele", "Sürücüleri ve disk alanını denetleme", "Her sürücünün türünü, kapasitesini ve boş alanını gösterir, bir klasördeki en büyük klasörleri ve dosyaları bulur."],
    "ru": ["Просмотр папок", "Показывает содержимое папки, считывает размер, даты, тип и атрибуты элемента или сохраняет список в новый PDF-файл либо заметку KillerNotes.", "killer покажи файлы в C:\\Projects", "Проверка дисков и места", "Показывает тип, ёмкость и свободное место каждого диска и находит самые большие папки и файлы в папке."],
    "uk": ["Перегляд папок", "Показує вміст папки, зчитує розмір, дати, тип і атрибути елемента або зберігає список як новий PDF чи нотатку KillerNotes.", "killer покажи файли в C:\\Projects", "Перевірка дисків і місця", "Показує тип, місткість і вільне місце кожного диска та знаходить найбільші папки й файли в папці."],
    "kk": ["Қалталарды қарау", "Қалтаның мазмұнын көрсетеді, элементтің өлшемін, күндерін, түрін және атрибуттарын оқиды немесе тізімді жаңа PDF не KillerNotes жазбасы ретінде сақтайды.", "killer C:\\Projects ішіндегі файлдарды көрсет", "Дискілер мен бос орынды тексеру", "Әр дискінің түрін, сыйымдылығын және бос орнын көрсетеді, қалтадағы ең үлкен қалталар мен файлдарды табады."],
    "vi": ["Xem qua các thư mục", "Liệt kê một thư mục, đọc kích thước, ngày giờ, loại và thuộc tính của một mục, hoặc lưu danh sách thành PDF mới hay ghi chú KillerNotes.", "killer liệt kê các tệp trong C:\\Projects", "Kiểm tra ổ đĩa và dung lượng", "Xem loại, dung lượng và chỗ trống của từng ổ đĩa, và tìm các thư mục và tệp lớn nhất trong một thư mục."],
    "id": ["Telusuri folder", "Tampilkan isi folder, baca ukuran, tanggal, jenis, dan atribut sebuah item, atau simpan daftarnya sebagai PDF baru atau catatan KillerNotes.", "killer tampilkan file di C:\\Projects", "Periksa drive dan ruang disk", "Lihat jenis, kapasitas, dan ruang kosong setiap drive, serta temukan folder dan file terbesar di dalam sebuah folder."],
    "ja": ["フォルダーを調べる", "フォルダーの内容を一覧表示し、項目のサイズ、日付、種類、属性を読み取ります。一覧を新しい PDF や KillerNotes のノートとして保存することもできます。", "killer C:\\Projects のファイルを一覧表示して", "ドライブと空き容量を確認", "各ドライブの種類、容量、空き容量を表示し、フォルダー内で最も大きいフォルダーとファイルを見つけます。"],
    "ko": ["폴더 살펴보기", "폴더 내용을 나열하고, 항목의 크기, 날짜, 유형, 특성을 읽거나, 목록을 새 PDF 또는 KillerNotes 노트로 저장합니다.", "killer C:\\Projects의 파일 목록 표시", "드라이브와 디스크 공간 확인", "각 드라이브의 유형, 용량, 여유 공간을 표시하고, 폴더 안에서 가장 큰 폴더와 파일을 찾습니다."],
    "zh-cn": ["查看文件夹", "列出文件夹内容，读取某个项目的大小、日期、类型和属性，或将列表保存为新的 PDF 或 KillerNotes 笔记。", "killer 列出 C:\\Projects 中的文件", "检查驱动器和磁盘空间", "查看每个驱动器的类型、容量和可用空间，并找出某个文件夹中最大的文件夹和文件。"],
    "zh": ["查看資料夾", "列出資料夾內容，讀取某個項目的大小、日期、類型和屬性，或將清單儲存為新的 PDF 或 KillerNotes 筆記。", "killer 列出 C:\\Projects 中的檔案", "檢查磁碟機和磁碟空間", "查看每個磁碟機的類型、容量和可用空間，並找出某個資料夾中最大的資料夾和檔案。"],
    "bn": ["ফোল্ডার ঘেঁটে দেখা", "ফোল্ডারের তালিকা দেখায়, কোনো আইটেমের আকার, তারিখ, ধরন ও বৈশিষ্ট্য পড়ে, অথবা তালিকাটি নতুন PDF বা KillerNotes নোট হিসেবে সংরক্ষণ করে।", "killer C:\\Projects-এর ফাইলগুলো দেখাও", "ড্রাইভ ও ডিস্কের জায়গা দেখা", "প্রতিটি ড্রাইভের ধরন, ধারণক্ষমতা ও খালি জায়গা দেখায় এবং একটি ফোল্ডারের সবচেয়ে বড় ফোল্ডার ও ফাইলগুলো খুঁজে বের করে।"],
    "hi": ["फ़ोल्डर देखें", "किसी फ़ोल्डर की सूची देखें, किसी आइटम का आकार, तारीख़ें, प्रकार और एट्रिब्यूट पढ़ें, या सूची को नई PDF या KillerNotes नोट के रूप में सहेजें।", "killer से C:\\Projects की फ़ाइलें दिखाओ", "ड्राइव और डिस्क की जगह जाँचें", "हर ड्राइव का प्रकार, क्षमता और ख़ाली जगह देखें, और किसी फ़ोल्डर के सबसे बड़े फ़ोल्डर और फ़ाइलें ढूँढें।"],
    "ar": ["تصفّح المجلدات", "اعرض محتويات مجلد، أو اقرأ حجم عنصر وتواريخه ونوعه وسماته، أو احفظ القائمة في ملف PDF جديد أو ملاحظة KillerNotes.", "killer اعرض الملفات الموجودة في C:\\Projects", "افحص الأقراص ومساحتها", "اعرض نوع كل قرص وسعته ومساحته الحرة، واعثر على أكبر المجلدات والملفات داخل مجلد."],
    "he": ["עיון בתיקיות", "הצגת תוכן תיקייה, קריאת גודל, תאריכים, סוג ותכונות של פריט, או שמירת הרשימה כקובץ PDF חדש או כהערה ב-KillerNotes.", "killer הצג את הקבצים בתיקייה C:\\Projects", "בדיקת כוננים ושטח דיסק", "הצגת הסוג, הקיבולת והמקום הפנוי של כל כונן, ומציאת התיקיות והקבצים הגדולים ביותר בתיקייה."],
    "fa": ["مرور پوشه‌ها", "محتوای یک پوشه را فهرست می‌کند، اندازه، تاریخ‌ها، نوع و ویژگی‌های یک مورد را می‌خواند، یا فهرست را به‌صورت PDF جدید یا یادداشت KillerNotes ذخیره می‌کند.", "killer فایل‌های پوشه C:\\Projects را نشان بده", "بررسی درایوها و فضای دیسک", "نوع، ظرفیت و فضای آزاد هر درایو را نشان می‌دهد و بزرگ‌ترین پوشه‌ها و فایل‌های یک پوشه را پیدا می‌کند."],
    "ur": ["فولڈرز دیکھیں", "کسی فولڈر کی فہرست دیکھیں، کسی آئٹم کا سائز، تاریخیں، قسم اور اوصاف پڑھیں، یا فہرست کو نئی PDF یا KillerNotes نوٹ کے طور پر محفوظ کریں۔", "killer کو کہیں کہ C:\\Projects کی فائلیں دکھائے", "ڈرائیوز اور ڈسک کی جگہ جانچیں", "ہر ڈرائیو کی قسم، گنجائش اور خالی جگہ دیکھیں، اور کسی فولڈر کے سب سے بڑے فولڈرز اور فائلیں ڈھونڈیں۔"]
  };
  Object.keys(cards).forEach(function (locale) {
    if (I18N[locale]) cardKeys.forEach(function (key, i) { I18N[locale][key] = cards[locale][i]; });
  });
}());
