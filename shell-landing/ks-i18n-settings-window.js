/* KillerShell site translations: the one Settings window, the dock, and the keys the taskbar can take.
   Loaded after the other translation files, because it adds to the texts they set.
   settings: the name of the Settings window. one: goes in front of what the Windows settings can change.
   folder: replaces the sentence about --new-window. bar, look, menu, keys: go after the taskbar texts.
   hook: replaces the first sentence about the keyboard hook. */
(function () {
  var words = {
    "sl": {
      settings: "Nastavitve",
      one: "Nastavitve sistema Windows, vključno z Windows Update, in nastavitve KillerShell so v enem oknu Nastavitve, z zavihki na levi strani.",
      folder: "Vsaka mapa se odpre kot nov zavihek v nazadnje uporabljenem oknu KillerShell, v svojem oknu pa, kadar je nobeno odprto okno ne more prevzeti.",
      bar: "Vrstica je lahko tudi lebdeče sidrišče, Alt+Tab pa lahko pokaže vaša okna kot vrtiljak ali mrežo.",
      look: "Na zavihku <b>Videz opravilne vrstice</b> <b>Slog</b> določi vrstico polne širine ali lebdeče sidrišče, <b>Vrstni red</b> pa premakne Start, programe, področje za obvestila in uro.",
      menu: "Odpre se lahko tudi na sredini zaslona, kjer s tipkanjem najdete še datoteke in nastavitve ali kaj izračunate.",
      keys: "Na istem zavihku lahko nastavite, da <b>Win+E</b> odpre KillerShell in <b>Win+Enter</b> njegov terminal, <b>Alt+Tab</b> in <b>Win+Tab</b> pa pokažeta odprta okna kot vrtiljak ali mrežo. Tudi te tipke prevzame Windows, dokler je spredaj skrbniško okno.",
      hook: "Tipko Windows, Win+R, Win+E, Win+Enter, Alt+Tab in Win+Tab sliši tipkovniški kavelj, ki obstaja samo, dokler je vklopljena ena od teh možnosti."
    },
    "vi": {
      settings: "Cài đặt",
      one: "Các cài đặt của Windows, kể cả Windows Update, và cài đặt của KillerShell nằm chung trong một cửa sổ Cài đặt, với các tab ở bên trái.",
      folder: "Mỗi thư mục mở thành một tab mới trong cửa sổ KillerShell dùng gần nhất, hoặc trong cửa sổ riêng khi không có cửa sổ đang mở nào nhận được.",
      bar: "Thanh này cũng có thể là một dock nổi, và Alt+Tab có thể hiện các cửa sổ của bạn dạng băng chuyền hoặc lưới.",
      look: "Trên tab <b>Giao diện thanh tác vụ</b>, <b>Kiểu</b> đặt thanh rộng toàn màn hình hoặc thành dock nổi, còn <b>Thứ tự</b> di chuyển nút Bắt đầu, các ứng dụng, khay hệ thống và đồng hồ.",
      menu: "Menu cũng có thể mở ở giữa màn hình, nơi bạn gõ để tìm cả tệp và cài đặt, hoặc làm phép tính.",
      keys: "Cũng trên tab đó, bạn có thể đặt để <b>Win+E</b> mở KillerShell và <b>Win+Enter</b> mở terminal của nó, còn <b>Alt+Tab</b> và <b>Win+Tab</b> hiện các cửa sổ đang mở dạng băng chuyền hoặc lưới. Các phím này cũng trở về với Windows khi có cửa sổ của quản trị viên ở phía trước.",
      hook: "Phím Windows, Win+R, Win+E, Win+Enter, Alt+Tab và Win+Tab được nghe bởi một hook bàn phím chỉ tồn tại khi một trong các tùy chọn đó bật."
    },
    "hu": {
      settings: "Beállítások",
      one: "A Windows beállításai, a Windows Update is, és a KillerShell saját beállításai egyetlen Beállítások ablakban vannak, a lapok a bal oldalon.",
      folder: "Minden mappa új lapként nyílik meg a legutóbb használt KillerShell-ablakban, saját ablakban pedig akkor, ha egyetlen nyitott ablak sem tudja átvenni.",
      bar: "A tálca lebegő dokk is lehet, az Alt+Tab pedig körhintaként vagy rácsként is megmutathatja az ablakait.",
      look: "<b>A tálca megjelenése</b> lapon a <b>Stílus</b> teljes szélességű tálcát vagy lebegő dokkot ad, a <b>Sorrend</b> pedig a Start gombot, az alkalmazásokat, az értesítési területet és az órát helyezi át.",
      menu: "A képernyő közepén is megnyílhat, ahol a gépelés a fájlokat és a beállításokat is megtalálja, és számolni is tud.",
      keys: "Ugyanezen a lapon beállítható, hogy a <b>Win+E</b> a KillerShellt, a <b>Win+Enter</b> pedig a terminálját nyissa meg, az <b>Alt+Tab</b> és a <b>Win+Tab</b> pedig körhintaként vagy rácsként mutassa a nyitott ablakokat. Ezek is a Windowséi, amíg rendszergazdai ablak van elöl.",
      hook: "A Windows billentyűt, a Win+R-t, a Win+E-t, a Win+Entert, az Alt+Tabot és a Win+Tabot egy billentyűzethorog hallja, amely csak addig létezik, amíg e beállítások egyike be van kapcsolva."
    },
    "pl": {
      settings: "Ustawienia",
      one: "Ustawienia systemu Windows, razem z Windows Update, i ustawienia KillerShell są w jednym oknie Ustawienia, z kartami po lewej stronie.",
      folder: "Każdy folder otwiera się jako nowa karta w ostatnio używanym oknie KillerShell, a we własnym oknie wtedy, gdy żadne otwarte okno nie może go przejąć.",
      bar: "Pasek może też być pływającym dokiem, a Alt+Tab może pokazywać okna jako karuzelę lub siatkę.",
      look: "Na karcie <b>Wygląd paska zadań</b> <b>Styl</b> ustawia pasek na pełną szerokość lub jako pływający dok, a <b>Kolejność</b> przesuwa Start, aplikacje, zasobnik i zegar.",
      menu: "Może też otwierać się na środku ekranu, gdzie wpisywanie znajduje także pliki i ustawienia oraz liczy działania.",
      keys: "Na tej samej karcie można ustawić, by <b>Win+E</b> otwierało KillerShell, a <b>Win+Enter</b> jego terminal, oraz by <b>Alt+Tab</b> i <b>Win+Tab</b> pokazywały otwarte okna jako karuzelę lub siatkę. Te klawisze też wracają do Windows, gdy na wierzchu jest okno administratora.",
      hook: "Klawisz Windows, Win+R, Win+E, Win+Enter, Alt+Tab i Win+Tab są wychwytywane przez hak klawiatury, który istnieje tylko wtedy, gdy włączona jest jedna z tych opcji."
    },
    "es": {
      settings: "Configuración",
      one: "Los ajustes de Windows, Windows Update incluido, y los de KillerShell comparten una sola ventana de Configuración, con las pestañas a la izquierda.",
      folder: "Cada carpeta se abre como una pestaña nueva en la última ventana de KillerShell que usaste, o en una ventana propia cuando ninguna abierta puede recibirla.",
      bar: "La barra también puede ser un dock flotante, y Alt+Tab puede mostrar tus ventanas en carrusel o en cuadrícula.",
      look: "En la pestaña <b>Aspecto de la barra</b>, <b>Estilo</b> la pone a ancho completo o como dock flotante, y <b>Orden</b> mueve Inicio, las aplicaciones, la bandeja y el reloj.",
      menu: "También puede abrirse en el centro de la pantalla, donde al escribir encuentras además archivos y ajustes, o haces cálculos.",
      keys: "En la misma pestaña puedes hacer que <b>Win+E</b> abra KillerShell y <b>Win+Enter</b> su terminal, y que <b>Alt+Tab</b> y <b>Win+Tab</b> muestren tus ventanas abiertas en carrusel o en cuadrícula. Estas teclas también vuelven a Windows cuando hay una ventana de administrador delante.",
      hook: "La tecla Windows, Win+R, Win+E, Win+Enter, Alt+Tab y Win+Tab las oye un gancho de teclado que solo existe mientras una de esas opciones está activada."
    },
    "de": {
      settings: "Einstellungen",
      one: "Die Windows-Einstellungen, Windows Update eingeschlossen, und die von KillerShell teilen sich ein Einstellungsfenster mit den Tabs auf der linken Seite.",
      folder: "Jeder Ordner öffnet sich als neuer Tab im zuletzt benutzten KillerShell-Fenster, oder in einem eigenen Fenster, wenn kein offenes ihn übernehmen kann.",
      bar: "Die Leiste kann auch ein schwebendes Dock sein, und Alt+Tab kann deine Fenster als Karussell oder Raster zeigen.",
      look: "Auf dem Tab <b>Taskleisten-Aussehen</b> stellt <b>Stil</b> die Leiste auf volle Breite oder als schwebendes Dock ein, und <b>Reihenfolge</b> verschiebt Start, Apps, Infobereich und Uhr.",
      menu: "Es kann sich auch in der Bildschirmmitte öffnen, wo du beim Tippen auch Dateien und Einstellungen findest und rechnen kannst.",
      keys: "Auf demselben Tab kannst du festlegen, dass <b>Win+E</b> KillerShell und <b>Win+Enter</b> sein Terminal öffnet und dass <b>Alt+Tab</b> und <b>Win+Tab</b> deine offenen Fenster als Karussell oder Raster zeigen. Auch diese Tasten gehören wieder Windows, solange ein Administratorfenster vorn ist.",
      hook: "Die Windows-Taste, Win+R, Win+E, Win+Enter, Alt+Tab und Win+Tab werden von einem Tastaturhook abgehört, der nur existiert, solange eine dieser Optionen eingeschaltet ist."
    },
    "fr": {
      settings: "Paramètres",
      one: "Les paramètres de Windows, Windows Update compris, et ceux de KillerShell partagent une seule fenêtre Paramètres, avec les onglets à gauche.",
      folder: "Chaque dossier s'ouvre dans un nouvel onglet de la dernière fenêtre KillerShell utilisée, ou dans sa propre fenêtre quand aucune fenêtre ouverte ne peut le prendre.",
      bar: "La barre peut aussi être un dock flottant, et Alt+Tab peut montrer vos fenêtres en carrousel ou en grille.",
      look: "Dans l'onglet <b>Aspect de la barre</b>, <b>Style</b> la met en pleine largeur ou en dock flottant, et <b>Ordre</b> déplace Démarrer, les applications, la zone de notification et l'horloge.",
      menu: "Il peut aussi s'ouvrir au centre de l'écran, où la saisie trouve également des fichiers et des paramètres, et fait des calculs.",
      keys: "Dans le même onglet, vous pouvez faire ouvrir KillerShell par <b>Win+E</b> et son terminal par <b>Win+Enter</b>, et faire afficher vos fenêtres ouvertes en carrousel ou en grille par <b>Alt+Tab</b> et <b>Win+Tab</b>. Ces touches reviennent aussi à Windows quand une fenêtre d'administrateur est au premier plan.",
      hook: "La touche Windows, Win+R, Win+E, Win+Enter, Alt+Tab et Win+Tab sont entendues par un crochet clavier qui n'existe que lorsque l'une de ces options est activée."
    },
    "tr": {
      settings: "Ayarlar",
      one: "Windows Update dahil Windows ayarları ile KillerShell'in kendi ayarları, sekmeleri solda olan tek bir Ayarlar penceresindedir.",
      folder: "Her klasör en son kullanılan KillerShell penceresinde yeni bir sekme olarak, açık pencerelerden hiçbiri alamıyorsa kendi penceresinde açılır.",
      bar: "Çubuk yüzen bir dock da olabilir, Alt+Tab da pencerelerinizi karusel veya ızgara olarak gösterebilir.",
      look: "<b>Görev çubuğu görünümü</b> sekmesinde <b>Stil</b> çubuğu tam genişlikte veya yüzen bir dock yapar, <b>Sıra</b> ise Başlat'ı, uygulamaları, sistem tepsisini ve saati taşır.",
      menu: "Ekranın ortasında da açılabilir; orada yazarak dosya ve ayarları da bulur, hesap da yaparsınız.",
      keys: "Aynı sekmede <b>Win+E</b> KillerShell'i, <b>Win+Enter</b> da terminalini açacak, <b>Alt+Tab</b> ve <b>Win+Tab</b> ise açık pencerelerinizi karusel veya ızgara olarak gösterecek şekilde ayarlanabilir. Önde bir yönetici penceresi varken bu tuşlar da Windows'a döner.",
      hook: "Windows tuşu, Win+R, Win+E, Win+Enter, Alt+Tab ve Win+Tab, yalnızca bu seçeneklerden biri açıkken var olan bir klavye kancası tarafından duyulur."
    },
    "zh-cn": {
      settings: "设置",
      one: "Windows 的设置 (包括 Windows 更新) 和 KillerShell 自己的设置都在同一个“设置”窗口中，选项卡在左侧。",
      folder: "每个文件夹都会在最近使用的 KillerShell 窗口中作为新标签页打开；没有打开的窗口能接收时，才会在自己的窗口中打开。",
      bar: "任务栏还可以变成浮动的程序坞，Alt+Tab 可以用轮播或网格显示你的窗口。",
      look: "在<b>任务栏外观</b>选项卡中，<b>样式</b>可以让任务栏占满全宽或变成浮动的程序坞，<b>顺序</b>可以移动开始、应用、托盘和时钟。",
      menu: "它也可以在屏幕中央打开，在那里输入还能找到文件和设置，或进行计算。",
      keys: "在同一个选项卡中，可以让 <b>Win+E</b> 打开 KillerShell，<b>Win+Enter</b> 打开它的终端，并让 <b>Alt+Tab</b> 和 <b>Win+Tab</b> 用轮播或网格显示打开的窗口。管理员窗口在最前面时，这些键也会交还给 Windows。",
      hook: "Windows 键、Win+R、Win+E、Win+Enter、Alt+Tab 和 Win+Tab 由一个键盘钩子监听，它只在这些选项之一开启时存在。"
    },
    "zh": {
      settings: "設定",
      one: "Windows 的設定 (包括 Windows Update) 和 KillerShell 自己的設定都在同一個「設定」視窗中，索引標籤在左側。",
      folder: "每個資料夾都會在最近使用的 KillerShell 視窗中以新分頁開啟；沒有開啟的視窗能接收時，才會在自己的視窗中開啟。",
      bar: "工作列也可以變成浮動的 Dock，Alt+Tab 可以用輪播或格狀顯示你的視窗。",
      look: "在<b>工作列外觀</b>索引標籤中，<b>樣式</b>可以讓工作列佔滿全寬或變成浮動的 Dock，<b>順序</b>可以移動開始、應用程式、系統匣和時鐘。",
      menu: "它也可以在螢幕中央開啟，在那裡輸入還能找到檔案和設定，或進行計算。",
      keys: "在同一個索引標籤中，可以讓 <b>Win+E</b> 開啟 KillerShell，<b>Win+Enter</b> 開啟它的終端機，並讓 <b>Alt+Tab</b> 和 <b>Win+Tab</b> 用輪播或格狀顯示開啟的視窗。系統管理員視窗在最前面時，這些鍵也會交還給 Windows。",
      hook: "Windows 鍵、Win+R、Win+E、Win+Enter、Alt+Tab 和 Win+Tab 由一個鍵盤攔截程式監聽，它只在這些選項之一開啟時存在。"
    },
    "cs": {
      settings: "Nastavení",
      one: "Nastavení systému Windows včetně Windows Update a vlastní nastavení KillerShellu jsou v jednom okně Nastavení s kartami na levé straně.",
      folder: "Každá složka se otevře jako nová karta v naposledy použitém okně KillerShellu, a ve vlastním okně tehdy, když ji žádné otevřené okno nemůže převzít.",
      bar: "Panel může být také plovoucí dok a Alt+Tab může ukázat vaše okna jako karusel nebo mřížku.",
      look: "Na kartě <b>Vzhled hlavního panelu</b> <b>Styl</b> nastaví panel na celou šířku nebo jako plovoucí dok a <b>Pořadí</b> přesouvá Start, aplikace, oznamovací oblast a hodiny.",
      menu: "Může se otevřít i uprostřed obrazovky, kde psaní najde také soubory a nastavení a umí počítat.",
      keys: "Na stejné kartě můžete nastavit, aby <b>Win+E</b> otevíralo KillerShell a <b>Win+Enter</b> jeho terminál a aby <b>Alt+Tab</b> a <b>Win+Tab</b> ukazovaly otevřená okna jako karusel nebo mřížku. I tyto klávesy patří Windows, dokud je vpředu okno správce.",
      hook: "Klávesu Windows, Win+R, Win+E, Win+Enter, Alt+Tab a Win+Tab slyší klávesnicový hák, který existuje jen tehdy, když je zapnutá některá z těchto možností."
    },
    "ja": {
      settings: "設定",
      one: "Windows の設定 (Windows Update を含む) と KillerShell の設定は 1 つの「設定」ウィンドウにまとまっていて、タブは左側に並びます。",
      folder: "各フォルダーは最後に使った KillerShell ウィンドウの新しいタブとして開き、受け取れるウィンドウが開いていないときだけ専用のウィンドウで開きます。",
      bar: "バーは浮いたドックにもでき、Alt+Tab でウィンドウをカルーセルやグリッドで表示することもできます。",
      look: "<b>タスク バーの外観</b> タブでは、<b>スタイル</b> でバーを全幅か浮いたドックにでき、<b>並び順</b> でスタート、アプリ、トレイ、時計を動かせます。",
      menu: "画面の中央に開くこともでき、そこでは入力してファイルや設定も探せ、計算もできます。",
      keys: "同じタブで、<b>Win+E</b> で KillerShell を、<b>Win+Enter</b> でそのターミナルを開くようにしたり、<b>Alt+Tab</b> と <b>Win+Tab</b> で開いているウィンドウをカルーセルやグリッドで表示したりできます。管理者のウィンドウが前面にある間は、これらのキーも Windows のものに戻ります。",
      hook: "Windows キー、Win+R、Win+E、Win+Enter、Alt+Tab、Win+Tab は、これらのオプションのどれかがオンの間だけ存在するキーボード フックが検知します。"
    },
    "bn": {
      settings: "সেটিংস",
      one: "Windows Update সহ Windows-এর সেটিংস আর KillerShell-এর নিজের সেটিংস একটিই সেটিংস উইন্ডোতে থাকে, ট্যাবগুলো বাঁ পাশে।",
      folder: "প্রতিটি ফোল্ডার শেষ ব্যবহার করা KillerShell উইন্ডোতে নতুন ট্যাব হিসেবে খোলে, আর খোলা কোনো উইন্ডো সেটি নিতে না পারলে নিজের উইন্ডোতে খোলে।",
      bar: "বারটি একটি ভাসমান ডকও হতে পারে, আর Alt+Tab আপনার উইন্ডোগুলো ক্যারোসেল বা গ্রিড হিসেবে দেখাতে পারে।",
      look: "<b>টাস্কবারের চেহারা</b> ট্যাবে <b>ধরন</b> বারটিকে পূর্ণ প্রস্থ বা ভাসমান ডক করে, আর <b>ক্রম</b> স্টার্ট, অ্যাপ, ট্রে ও ঘড়ি সরায়।",
      menu: "এটি স্ক্রিনের মাঝখানেও খুলতে পারে, সেখানে টাইপ করে ফাইল ও সেটিংসও খুঁজে পাওয়া যায় আর হিসাবও করা যায়।",
      keys: "একই ট্যাবে ঠিক করা যায় যে <b>Win+E</b> KillerShell আর <b>Win+Enter</b> এর টার্মিনাল খুলবে, এবং <b>Alt+Tab</b> ও <b>Win+Tab</b> খোলা উইন্ডোগুলো ক্যারোসেল বা গ্রিড হিসেবে দেখাবে। সামনে অ্যাডমিনিস্ট্রেটরের উইন্ডো থাকলে এই কীগুলোও Windows-এর কাছে ফিরে যায়।",
      hook: "Windows কী, Win+R, Win+E, Win+Enter, Alt+Tab আর Win+Tab শোনে একটি কিবোর্ড হুক, যা কেবল ওই বিকল্পগুলোর একটি চালু থাকলেই থাকে।"
    },
    "it": {
      settings: "Impostazioni",
      one: "Le impostazioni di Windows, Windows Update compreso, e quelle di KillerShell condividono un'unica finestra Impostazioni, con le schede a sinistra.",
      folder: "Ogni cartella si apre come nuova scheda nell'ultima finestra di KillerShell usata, o in una finestra propria quando nessuna di quelle aperte può accoglierla.",
      bar: "La barra può anche essere un dock fluttuante, e Alt+Tab può mostrare le tue finestre come carosello o griglia.",
      look: "Nella scheda <b>Aspetto della barra</b>, <b>Stile</b> la rende a larghezza intera o un dock fluttuante, e <b>Ordine</b> sposta Start, le app, l'area di notifica e l'orologio.",
      menu: "Può aprirsi anche al centro dello schermo, dove scrivendo trovi anche file e impostazioni e puoi fare calcoli.",
      keys: "Nella stessa scheda puoi fare in modo che <b>Win+E</b> apra KillerShell e <b>Win+Enter</b> il suo terminale, e che <b>Alt+Tab</b> e <b>Win+Tab</b> mostrino le finestre aperte come carosello o griglia. Anche questi tasti tornano a Windows quando davanti c'è una finestra di amministratore.",
      hook: "Il tasto Windows, Win+R, Win+E, Win+Enter, Alt+Tab e Win+Tab vengono intercettati da un hook di tastiera che esiste solo finché una di quelle opzioni è attiva."
    },
    "ru": {
      settings: "Параметры",
      one: "Параметры Windows, включая Центр обновления Windows, и параметры самого KillerShell собраны в одном окне «Параметры» с вкладками слева.",
      folder: "Каждая папка открывается новой вкладкой в последнем использованном окне KillerShell, а в собственном окне только тогда, когда ни одно открытое окно не может её принять.",
      bar: "Панель может быть и плавающим доком, а Alt+Tab может показывать окна каруселью или сеткой.",
      look: "На вкладке <b>Вид панели задач</b> параметр <b>Стиль</b> делает панель полной ширины или плавающим доком, а <b>Порядок</b> переставляет «Пуск», приложения, область уведомлений и часы.",
      menu: "Оно может открываться и в центре экрана, где ввод находит ещё файлы и параметры, а также считает.",
      keys: "На той же вкладке можно сделать так, чтобы <b>Win+E</b> открывали KillerShell, <b>Win+Enter</b> его терминал, а <b>Alt+Tab</b> и <b>Win+Tab</b> показывали открытые окна каруселью или сеткой. Эти клавиши тоже возвращаются к Windows, пока на переднем плане окно администратора.",
      hook: "Клавишу Windows, Win+R, Win+E, Win+Enter, Alt+Tab и Win+Tab слышит перехватчик клавиатуры, который существует, только пока включён один из этих параметров."
    },
    "kk": {
      settings: "Параметрлер",
      one: "Windows параметрлері, соның ішінде Windows Update, және KillerShell-дің өз параметрлері бір Параметрлер терезесінде, қойындылары сол жақта.",
      folder: "Әр қалта соңғы қолданылған KillerShell терезесінде жаңа қойынды болып ашылады, ал ашық терезелердің ешқайсысы оны қабылдай алмаса, өз терезесінде ашылады.",
      bar: "Тақта қалқымалы док та бола алады, ал Alt+Tab терезелеріңізді карусель немесе тор түрінде көрсете алады.",
      look: "<b>Тақтаның көрінісі</b> қойындысында <b>Стиль</b> тақтаны толық енді немесе қалқымалы док етеді, ал <b>Реті</b> Бастау түймесін, қолданбаларды, жүйелік науаны және сағатты жылжытады.",
      menu: "Ол экранның ортасында да ашыла алады, онда теру арқылы файлдар мен параметрлерді де табуға және есептеуге болады.",
      keys: "Сол қойындыда <b>Win+E</b> KillerShell-ді, <b>Win+Enter</b> оның терминалын ашатындай, ал <b>Alt+Tab</b> пен <b>Win+Tab</b> ашық терезелерді карусель немесе тор түрінде көрсететіндей етіп қоюға болады. Алда әкімші терезесі тұрғанда бұл пернелер де Windows-қа қайтады.",
      hook: "Windows пернесін, Win+R, Win+E, Win+Enter, Alt+Tab және Win+Tab пернелерін тек осы параметрлердің бірі қосулы кезде ғана болатын пернетақта ілмегі тыңдайды."
    },
    "uk": {
      settings: "Параметри",
      one: "Параметри Windows, разом із Windows Update, і параметри самого KillerShell зібрані в одному вікні «Параметри» з вкладками ліворуч.",
      folder: "Кожна папка відкривається новою вкладкою в останньому використаному вікні KillerShell, а у власному вікні лише тоді, коли жодне відкрите вікно не може її прийняти.",
      bar: "Панель може бути й плаваючим доком, а Alt+Tab може показувати вікна каруселлю або сіткою.",
      look: "На вкладці <b>Вигляд панелі завдань</b> параметр <b>Стиль</b> робить панель на всю ширину або плаваючим доком, а <b>Порядок</b> переставляє «Пуск», програми, область сповіщень і годинник.",
      menu: "Воно може відкриватися й у центрі екрана, де введення знаходить ще файли й параметри, а також рахує.",
      keys: "На тій самій вкладці можна зробити так, щоб <b>Win+E</b> відкривали KillerShell, <b>Win+Enter</b> його термінал, а <b>Alt+Tab</b> і <b>Win+Tab</b> показували відкриті вікна каруселлю або сіткою. Ці клавіші теж повертаються до Windows, поки на передньому плані вікно адміністратора.",
      hook: "Клавішу Windows, Win+R, Win+E, Win+Enter, Alt+Tab і Win+Tab чує перехоплювач клавіатури, який існує, лише поки ввімкнено один із цих параметрів."
    },
    "nb": {
      settings: "Innstillinger",
      one: "Windows-innstillingene, Windows Update medregnet, og KillerShells egne ligger i ett Innstillinger-vindu, med fanene på venstre side.",
      folder: "Hver mappe åpnes som en ny fane i KillerShell-vinduet du brukte sist, eller i et eget vindu når ingen åpne vinduer kan ta imot den.",
      bar: "Linjen kan også være en flytende dokk, og Alt+Tab kan vise vinduene dine som karusell eller rutenett.",
      look: "På fanen <b>Oppgavelinjens utseende</b> setter <b>Stil</b> linjen i full bredde eller som en flytende dokk, og <b>Rekkefølge</b> flytter Start, appene, systemstatusfeltet og klokken.",
      menu: "Den kan også åpnes midt på skjermen, der du kan skrive for å finne filer og innstillinger også, eller regne ut noe.",
      keys: "På den samme fanen kan du la <b>Win+E</b> åpne KillerShell og <b>Win+Enter</b> terminalen, og la <b>Alt+Tab</b> og <b>Win+Tab</b> vise de åpne vinduene som karusell eller rutenett. Disse tastene går også tilbake til Windows mens et administratorvindu er fremst.",
      hook: "Windows-tasten, Win+R, Win+E, Win+Enter, Alt+Tab og Win+Tab høres av en tastaturkrok som bare finnes mens ett av disse valgene er på."
    },
    "pt": {
      settings: "Configurações",
      one: "As configurações do Windows, incluindo o Windows Update, e as do próprio KillerShell ficam em uma única janela Configurações, com as abas à esquerda.",
      folder: "Cada pasta abre como uma nova aba na última janela do KillerShell usada, ou em uma janela própria quando nenhuma janela aberta pode recebê-la.",
      bar: "A barra também pode ser um dock flutuante, e Alt+Tab pode mostrar suas janelas em carrossel ou em grade.",
      look: "Na aba <b>Aparência da barra</b>, <b>Estilo</b> deixa a barra com largura total ou como dock flutuante, e <b>Ordem</b> move Iniciar, os aplicativos, a bandeja e o relógio.",
      menu: "Ele também pode abrir no centro da tela, onde digitar encontra também arquivos e configurações e faz contas.",
      keys: "Na mesma aba, você pode fazer <b>Win+E</b> abrir o KillerShell e <b>Win+Enter</b> o terminal dele, e <b>Alt+Tab</b> e <b>Win+Tab</b> mostrarem as janelas abertas em carrossel ou em grade. Essas teclas também voltam para o Windows enquanto a janela de um administrador está na frente.",
      hook: "A tecla Windows, Win+R, Win+E, Win+Enter, Alt+Tab e Win+Tab são captadas por um hook de teclado que só existe enquanto uma dessas opções estiver ativada."
    },
    "sv": {
      settings: "Inställningar",
      one: "Windows-inställningarna, Windows Update inräknat, och KillerShells egna finns i ett och samma Inställningar-fönster, med flikarna till vänster.",
      folder: "Varje mapp öppnas som en ny flik i det KillerShell-fönster du använde senast, eller i ett eget fönster när inget öppet fönster kan ta emot den.",
      bar: "Fältet kan också vara en flytande docka, och Alt+Tab kan visa dina fönster som karusell eller rutnät.",
      look: "På fliken <b>Aktivitetsfältets utseende</b> visar <b>Stil</b> fältet i full bredd eller som en flytande docka, och <b>Ordning</b> flyttar Start, apparna, systemfältet och klockan.",
      menu: "Den kan också öppnas mitt på skärmen, där du kan skriva för att hitta filer och inställningar också, eller räkna.",
      keys: "På samma flik kan du låta <b>Win+E</b> öppna KillerShell och <b>Win+Enter</b> dess terminal, och låta <b>Alt+Tab</b> och <b>Win+Tab</b> visa de öppna fönstren som karusell eller rutnät. De här tangenterna går också tillbaka till Windows medan ett administratörsfönster ligger överst.",
      hook: "Windows-tangenten, Win+R, Win+E, Win+Enter, Alt+Tab och Win+Tab hörs av en tangentbordskrok som bara finns medan något av de alternativen är på."
    },
    "ko": {
      settings: "설정",
      one: "Windows 업데이트를 포함한 Windows 설정과 KillerShell 자체 설정이 하나의 설정 창에 있으며, 탭은 왼쪽에 있습니다.",
      folder: "각 폴더는 마지막으로 사용한 KillerShell 창에 새 탭으로 열리고, 열린 창 중 받을 수 있는 창이 없을 때는 자체 창에서 열립니다.",
      bar: "표시줄을 떠 있는 독으로 만들 수도 있고, Alt+Tab으로 창을 캐러셀이나 격자로 볼 수도 있습니다.",
      look: "<b>작업 표시줄 모양</b> 탭에서 <b>스타일</b>은 표시줄을 전체 너비나 떠 있는 독으로 만들고, <b>순서</b>는 시작, 앱, 트레이, 시계의 위치를 옮깁니다.",
      menu: "화면 가운데에 열리게 할 수도 있으며, 거기서는 입력해서 파일과 설정도 찾고 계산도 할 수 있습니다.",
      keys: "같은 탭에서 <b>Win+E</b>로 KillerShell을, <b>Win+Enter</b>로 해당 터미널을 열고, <b>Alt+Tab</b>과 <b>Win+Tab</b>으로 열린 창을 캐러셀이나 격자로 표시하도록 설정할 수 있습니다. 관리자 권한 창이 앞에 있는 동안에는 이 키들도 Windows로 돌아갑니다.",
      hook: "Windows 키, Win+R, Win+E, Win+Enter, Alt+Tab, Win+Tab은 이 옵션 중 하나가 켜져 있는 동안에만 존재하는 키보드 후크가 감지합니다."
    },
    "ar": {
      settings: "الإعدادات",
      one: "إعدادات Windows، ومنها Windows Update، وإعدادات KillerShell نفسه تجتمع في نافذة إعدادات واحدة، وعلامات التبويب على جانبها.",
      folder: "ويُفتح كل مجلد كعلامة تبويب جديدة في آخر نافذة KillerShell استخدمتها، أو في نافذة خاصة به حين لا تستطيع أي نافذة مفتوحة استقباله.",
      bar: "ويمكن أن يكون الشريط شريطًا عائمًا أيضًا، ويمكن أن يعرض Alt+Tab نوافذك في عرض دوّار أو شبكة.",
      look: "وفي علامة التبويب <b>مظهر شريط المهام</b> يجعل <b>النمط</b> الشريط بالعرض الكامل أو شريطًا عائمًا، وينقل <b>الترتيب</b> زر ابدأ والتطبيقات وعلبة النظام والساعة.",
      menu: "ويمكن أن تُفتح أيضًا في وسط الشاشة، حيث تجد بالكتابة الملفات والإعدادات كذلك وتجري العمليات الحسابية.",
      keys: "ومن علامة التبويب نفسها يمكنك جعل <b>Win+E</b> يفتح KillerShell و<b>Win+Enter</b> يفتح محطته الطرفية، وجعل <b>Alt+Tab</b> و<b>Win+Tab</b> يعرضان النوافذ المفتوحة في عرض دوّار أو شبكة. وتعود هذه المفاتيح أيضًا إلى Windows ما دامت نافذة مسؤول في المقدمة.",
      hook: "يلتقط مفتاح Windows وWin+R وWin+E وWin+Enter وAlt+Tab وWin+Tab خطّاف لوحة مفاتيح لا يوجد إلا ما دام أحد هذه الخيارات مفعّلًا."
    },
    "he": {
      settings: "הגדרות",
      one: "ההגדרות של Windows, כולל Windows Update, וההגדרות של KillerShell עצמו נמצאות בחלון הגדרות אחד, עם הלשוניות בצד.",
      folder: "כל תיקייה נפתחת כלשונית חדשה בחלון KillerShell האחרון שהיה בשימוש, או בחלון משלה כשאף חלון פתוח לא יכול לקבל אותה.",
      bar: "השורה יכולה להיות גם סרגל צף, ו-Alt+Tab יכול להציג את החלונות שלכם כקרוסלה או כרשת.",
      look: "בלשונית <b>מראה שורת המשימות</b>, <b>סגנון</b> קובע אם השורה תהיה ברוחב מלא או סרגל צף, ו<b>סדר</b> מזיז את התחל, האפליקציות, מגש המערכת והשעון.",
      menu: "הוא יכול להיפתח גם במרכז המסך, ושם ההקלדה מוצאת גם קבצים והגדרות וגם מחשבת.",
      keys: "באותה לשונית אפשר לקבוע ש-<b>Win+E</b> יפתח את KillerShell ו-<b>Win+Enter</b> את המסוף שלו, וש-<b>Alt+Tab</b> ו-<b>Win+Tab</b> יציגו את החלונות הפתוחים כקרוסלה או כרשת. גם המקשים האלה חוזרים אל Windows כשחלון של מנהל מערכת נמצא מלפנים.",
      hook: "מקש Windows, Win+R, Win+E, Win+Enter, Alt+Tab ו-Win+Tab נשמעים על ידי וו מקלדת שקיים רק כל עוד אחת מהאפשרויות האלה פועלת."
    },
    "fa": {
      settings: "تنظیمات",
      one: "تنظیمات Windows، از جمله Windows Update، و تنظیمات خود KillerShell در یک پنجره تنظیمات هستند و زبانه‌ها در کنار آن قرار دارند.",
      folder: "هر پوشه به شکل زبانه‌ای تازه در آخرین پنجره استفاده‌شده KillerShell باز می‌شود، و اگر هیچ پنجره بازی نتواند آن را بگیرد در پنجره‌ای جداگانه.",
      bar: "نوار می‌تواند یک داک شناور هم باشد، و Alt+Tab می‌تواند پنجره‌های شما را به شکل چرخ‌فلک یا شبکه نشان دهد.",
      look: "در زبانه <b>ظاهر نوار وظیفه</b>، <b>سبک</b> نوار را تمام‌عرض یا یک داک شناور می‌کند و <b>ترتیب</b> جای شروع، برنامه‌ها، سینی سیستم و ساعت را عوض می‌کند.",
      menu: "می‌تواند در وسط صفحه هم باز شود، و آنجا با نوشتن فایل‌ها و تنظیمات هم پیدا می‌شوند و می‌توان حساب هم کرد.",
      keys: "در همان زبانه می‌توانید کاری کنید که <b>Win+E</b> خود KillerShell و <b>Win+Enter</b> ترمینال آن را باز کند، و <b>Alt+Tab</b> و <b>Win+Tab</b> پنجره‌های باز را به شکل چرخ‌فلک یا شبکه نشان دهند. تا وقتی پنجره یک مدیر جلو است، این کلیدها هم به Windows برمی‌گردند.",
      hook: "کلید Windows، Win+R، Win+E، Win+Enter، Alt+Tab و Win+Tab را یک قلاب صفحه‌کلید می‌شنود که فقط تا وقتی یکی از آن گزینه‌ها روشن است وجود دارد."
    },
    "ur": {
      settings: "ترتیبات",
      one: "Windows Update سمیت Windows کی ترتیبات اور KillerShell کی اپنی ترتیبات ایک ہی ترتیبات ونڈو میں ہیں، جس کے ٹیب ایک طرف ہیں۔",
      folder: "ہر فولڈر آخری بار استعمال ہونے والی KillerShell ونڈو میں نئے ٹیب کے طور پر کھلتا ہے، اور جب کوئی کھلی ونڈو اسے نہ لے سکے تو اپنی ونڈو میں کھلتا ہے۔",
      bar: "بار ایک تیرتا ہوا ڈاک بھی ہو سکتا ہے، اور Alt+Tab آپ کی ونڈوز کیروسل یا گرڈ کی شکل میں دکھا سکتا ہے۔",
      look: "<b>ٹاسک بار کی شکل</b> ٹیب پر <b>انداز</b> بار کو پوری چوڑائی یا تیرتا ہوا ڈاک بناتا ہے، اور <b>ترتیب</b> اسٹارٹ، ایپس، سسٹم ٹرے اور گھڑی کی جگہ بدلتی ہے۔",
      menu: "یہ اسکرین کے بیچ میں بھی کھل سکتا ہے، جہاں لکھنے سے فائلیں اور ترتیبات بھی ملتی ہیں اور حساب بھی ہوتا ہے۔",
      keys: "اسی ٹیب پر آپ طے کر سکتے ہیں کہ <b>Win+E</b> سے KillerShell اور <b>Win+Enter</b> سے اس کا ٹرمینل کھلے، اور <b>Alt+Tab</b> اور <b>Win+Tab</b> کھلی ونڈوز کیروسل یا گرڈ کی شکل میں دکھائیں۔ جب ایڈمنسٹریٹر کی ونڈو سامنے ہو تو یہ کلیدیں بھی Windows کے پاس واپس چلی جاتی ہیں۔",
      hook: "Windows کلید، Win+R، Win+E، Win+Enter، Alt+Tab اور Win+Tab کو ایک کی بورڈ ہک سنتا ہے جو صرف اسی وقت تک رہتا ہے جب تک ان اختیارات میں سے کوئی آن ہو۔"
    },
    "hi": {
      settings: "सेटिंग",
      one: "Windows Update समेत Windows की सेटिंग और KillerShell की अपनी सेटिंग एक ही सेटिंग विंडो में हैं, जिसके टैब बाईं ओर हैं।",
      folder: "हर फ़ोल्डर आखिरी बार इस्तेमाल की गई KillerShell विंडो में नए टैब के रूप में खुलता है, और जब कोई खुली विंडो उसे न ले सके तो अपनी विंडो में खुलता है।",
      bar: "बार एक तैरता हुआ डॉक भी हो सकता है, और Alt+Tab आपकी विंडो को कैरोसेल या ग्रिड के रूप में दिखा सकता है।",
      look: "<b>टास्कबार का रूप</b> टैब पर <b>शैली</b> बार को पूरी चौड़ाई या तैरता हुआ डॉक बनाती है, और <b>क्रम</b> स्टार्ट, ऐप, ट्रे और घड़ी की जगह बदलता है।",
      menu: "यह स्क्रीन के बीच में भी खुल सकता है, जहाँ टाइप करने पर फ़ाइलें और सेटिंग भी मिलती हैं और हिसाब भी होता है।",
      keys: "उसी टैब पर आप तय कर सकते हैं कि <b>Win+E</b> से KillerShell और <b>Win+Enter</b> से उसका टर्मिनल खुले, और <b>Alt+Tab</b> और <b>Win+Tab</b> खुली विंडो को कैरोसेल या ग्रिड के रूप में दिखाएँ। जब एडमिनिस्ट्रेटर की विंडो सामने हो तो ये कुंजियाँ भी Windows के पास लौट जाती हैं।",
      hook: "Windows कुंजी, Win+R, Win+E, Win+Enter, Alt+Tab और Win+Tab को एक कीबोर्ड हुक सुनता है जो तभी तक रहता है जब तक उन विकल्पों में से कोई चालू है।"
    },
    "id": {
      settings: "Pengaturan",
      one: "Pengaturan Windows, termasuk Windows Update, dan pengaturan KillerShell sendiri berada di satu jendela Pengaturan, dengan tab di sisi kiri.",
      folder: "Setiap folder terbuka sebagai tab baru di jendela KillerShell yang terakhir dipakai, atau di jendelanya sendiri bila tidak ada jendela terbuka yang bisa menerimanya.",
      bar: "Bilah juga bisa menjadi dok mengambang, dan Alt+Tab bisa menampilkan jendela Anda sebagai karusel atau kisi.",
      look: "Di tab <b>Tampilan bilah tugas</b>, <b>Gaya</b> membuat bilah selebar layar atau menjadi dok mengambang, dan <b>Urutan</b> memindahkan Mulai, aplikasi, baki sistem, dan jam.",
      menu: "Menu ini juga bisa terbuka di tengah layar, tempat mengetik juga menemukan file dan pengaturan serta menghitung.",
      keys: "Di tab yang sama, Anda bisa membuat <b>Win+E</b> membuka KillerShell dan <b>Win+Enter</b> membuka terminalnya, serta membuat <b>Alt+Tab</b> dan <b>Win+Tab</b> menampilkan jendela yang terbuka sebagai karusel atau kisi. Tombol-tombol ini juga kembali ke Windows selama jendela administrator ada di depan.",
      hook: "Tombol Windows, Win+R, Win+E, Win+Enter, Alt+Tab, dan Win+Tab didengar oleh hook keyboard yang hanya ada selama salah satu dari opsi itu menyala."
    }
  };
  // The Windows key and Win+R work from a KillerShell taskbar on any monitor, not only the main one.
  var needs = {
    "sl": "Obe potrebujeta vklopljeno opravilno vrstico KillerShell.",
    "vi": "Cả hai cần bật thanh tác vụ KillerShell.",
    "hu": "Mindkettőhöz be kell kapcsolni a KillerShell tálcáját.",
    "pl": "Obie wymagają włączonego paska zadań KillerShell.",
    "es": "Las dos necesitan que la barra de tareas de KillerShell esté activada.",
    "de": "Für beide muss die KillerShell-Taskleiste eingeschaltet sein.",
    "fr": "Les deux nécessitent que la barre des tâches KillerShell soit activée.",
    "tr": "İkisi de KillerShell görev çubuğunun açık olmasını gerektirir.",
    "zh-cn": "两者都需要开启 KillerShell 任务栏。",
    "zh": "兩者都需要開啟 KillerShell 工作列。",
    "cs": "Obě potřebují zapnutý hlavní panel KillerShell.",
    "ja": "どちらも KillerShell のタスク バーがオンになっている必要があります。",
    "bn": "দুটির জন্যই KillerShell টাস্কবার চালু থাকা দরকার।",
    "it": "Entrambe richiedono che la barra delle applicazioni di KillerShell sia attiva.",
    "ru": "Для обоих панель задач KillerShell должна быть включена.",
    "kk": "Екеуіне де KillerShell тапсырмалар тақтасы қосулы болуы керек.",
    "uk": "Для обох панель завдань KillerShell має бути ввімкнена.",
    "nb": "Begge krever at KillerShells oppgavelinje er slått på.",
    "pt": "As duas precisam que a barra de tarefas do KillerShell esteja ativada.",
    "sv": "Båda kräver att KillerShells aktivitetsfält är på.",
    "ko": "둘 다 KillerShell 작업 표시줄이 켜져 있어야 합니다.",
    "ar": "ويحتاج كلاهما إلى أن يكون شريط مهام KillerShell مشغّلًا.",
    "he": "שתיהן דורשות ששורת המשימות של KillerShell תהיה פעילה.",
    "fa": "هر دو به روشن بودن نوار وظیفه KillerShell نیاز دارند.",
    "ur": "دونوں کے لیے KillerShell ٹاسک بار کا آن ہونا ضروری ہے۔",
    "hi": "दोनों के लिए KillerShell टास्कबार का चालू होना ज़रूरी है।",
    "id": "Keduanya memerlukan bilah tugas KillerShell yang menyala."
  };
  // The landing page's card said "in one window", which its new first sentence says now.
  var said = {
    "sl": "V enem oknu spremenite", "zh-cn": "在一个窗口中", "zh": "在一個視窗中", "bn": "একটি উইন্ডোতেই ",
    "he": " בחלון אחד", "ur": "ایک ہی ونڈو میں ", "hi": "एक ही विंडो में ",
    "vi": " ngay trong một cửa sổ", "hu": " egyetlen ablakban", "pl": " w jednym oknie", "es": " en una sola ventana",
    "de": " in einem Fenster", "fr": " dans une seule fenêtre", "tr": " tek bir pencereden", "cs": " v jednom okně",
    "ja": " 1 つのウィンドウで", "it": " in un'unica finestra", "ru": " в одном окне", "kk": " бір терезеде",
    "uk": " в одному вікні", "nb": " i ett vindu", "pt": " em uma única janela", "sv": " i ett och samma fönster",
    "ko": " 창 하나에서", "ar": " في نافذة واحدة", "fa": " در یک پنجره", "id": " dalam satu jendela"
  };
  // Chinese and Japanese put no space between sentences.
  function gap(lang) { return lang === 'zh' || lang === 'zh-cn' || lang === 'ja' ? '' : ' '; }
  for (var lang in words) {
    var dict = I18N[lang], w = words[lang], space = gap(lang);
    if (!dict) continue;
    dict.f_pcset_t = w.settings;
    if (dict.f_pcset_d && said[lang]) dict.f_pcset_d = dict.f_pcset_d.replace(said[lang], lang === 'sl' ? 'Spremenite' : '');
    if (dict.hx_147) dict.hx_147 = dict.hx_147.replace(/^([^.。।۔]+[.。।۔]\s?)[^.。।۔]+[.。।۔]/, function (all, first) { return first + needs[lang]; });
    ['f_pcset_d', 'hx_153', 't_admin_p6'].forEach(function (key) { if (dict[key]) dict[key] = w.one + space + dict[key]; });
    [['f_desk_d', w.bar], ['hx_139', w.look], ['hx_146', w.menu], ['hx_147', w.keys]].forEach(function (add) {
      if (dict[add[0]]) dict[add[0]] += space + add[1];
    });
    if (dict.t_install_p4) dict.t_install_p4 = dict.t_install_p4.replace(/(\s?)[^\s.。।۔][^.。।۔]*<code>--new-window<\/code>[^.。।۔]*[.。।۔]$/, function (all, before) { return before + w.folder; });
    if (dict.t_desk_p4) dict.t_desk_p4 = dict.t_desk_p4.replace(/^[^.。।۔]+[.。।۔]/, function () { return w.hook; });
  }
})();
