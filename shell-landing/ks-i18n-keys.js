/* KillerShell site translations: the 1.9.0 keys, folder sizes, and the preview pane's one name.
   "same" lists changes that read alike in every language, as [old words, new words] pairs for one text.
   "words" has the rest. In it a string is a whole new text, "+" is a sentence added at the end, and
   anything else is a list of pairs.
   Loaded after the other translation files, because it rewrites what they set. */
(function () {
  var same = {
    hx_040: [["Ctrl+Shift+S", "Ctrl+E"]],
    h_search_p1: [["Ctrl+Shift+S", "Ctrl+E"]],
    hx_046: [["Shift+F7", "Alt+F"]],
    h_pat_p3: [["Shift+F7", "Alt+F"]],
    hx_050: [["Ctrl+Alt+Shift+E", "Ctrl+Shift+S"], ["Ctrl+Alt+E", "Ctrl+S"]],
    hx_051: [["Ctrl+Alt+Shift+E", "Ctrl+Shift+S"], ["Ctrl+Alt+E", "Ctrl+S"]],
    hx_056: [["Ctrl+T/W/Tab,", "Ctrl+T/W/Tab, Ctrl+Shift+T,"]],
    hx_058: [["<b>Ctrl+Alt+T</b>", "<b>Alt+F8</b>"], ["<b>Ctrl+Alt+F</b>", "<b>Ctrl+Shift+P</b>"]],
    hx_069: [[/[;؛] <code>Ctrl\+Alt\+` = Ctrl\+F8<\/code>/, ""]],
    hx_071: [['<span class="kbd">Ctrl+Alt+,</span>', ""]],
    h_term_p3: [[/Ctrl\+Alt\+[^<]+/, "Ctrl+K"]],
    hx_090: [["Shift+F11", "Shift+F9"]],
    hx_091: [["Shift+F11", "Shift+F9"]],
    hx_094: [["Shift+F4", "Shift+F3"]],
    hx_095: [["Shift+F4", "Shift+F3"]],
    f_perf_d: [["Shift+F11", "Shift+F9"]],
    f_storage_d: [["Shift+F4", "Shift+F3"]],
    t_admin_p2: [["Shift+F11", "Shift+F9"]],
    t_admin_p5: [["Shift+F4", "Shift+F3"]]
  };
  var words = {
    "sl": {
      hx_065: "Podokno za predogled",
      hx_067: "<b>Alt+P</b>: Podokno za predogled spodaj &rarr; Podokno za predogled desno &rarr; Izklopi podokno za predogled.<br>Kliknite gumb v orodni vrstici podokna za preklop ali ga kliknite z desnim gumbom in izberite možnost. Povlecite mejo za spremembo velikosti. Vsako podokno si zapomni svoj položaj in velikost.",
      hx_027: [["Podokno s podrobnostmi", "Podokno za predogled"]],
      hx_039: [["Podrobnosti prikazujejo", "Podokno za predogled prikazuje"]],
      hx_059: [["trak s podrobnostmi", "podokno za predogled"]],
      f_preview_d: [["podoknu s podrobnostmi", "podoknu za predogled"]],
      h_start_p3: [[", nato ponudi izhod", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> postavi podokni eno ob drugo, <b>Ctrl+Alt+Up</b> pa eno nad drugo.", "Z desnim klikom na orodno vrstico podokna postavite podokni eno ob drugo ali eno nad drugo."], ["+", "<b>Ctrl+Alt</b> s puščico gre v podokno na tisti strani."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> znova odpre zadnji zaprti zavihek."]]
    },
    "vi": {
      hx_065: "Ngăn xem trước",
      hx_067: "<b>Alt+P</b>: Ngăn xem trước ở dưới &rarr; Ngăn xem trước bên phải &rarr; Ẩn ngăn xem trước.<br>Bấm nút trên thanh công cụ của ngăn để chuyển đổi hoặc bấm chuột phải vào nút đó để chọn. Kéo đường phân cách để đổi kích thước. Mỗi ngăn ghi nhớ vị trí và kích thước riêng.",
      hx_027: [["Dải chi tiết", "Ngăn xem trước"]],
      hx_039: [["ngăn chi tiết", "ngăn xem trước"]],
      hx_059: [["dải chi tiết", "ngăn xem trước"]],
      f_preview_d: [["dải chi tiết", "ngăn xem trước"]],
      h_start_p3: [[", rồi đề nghị thoát ứng dụng", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> đặt các ngăn cạnh nhau và <b>Ctrl+Alt+Up</b> xếp chồng chúng.", "Bấm chuột phải vào thanh công cụ của ngăn để đặt các ngăn cạnh nhau hoặc chồng lên nhau."], ["+", "<b>Ctrl+Alt</b> cùng phím mũi tên chuyển đến ngăn ở phía đó."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> mở lại tab vừa đóng."]]
    },
    "hu": {
      hx_065: "Előnézeti panel",
      hx_067: "<b>Alt+P</b>: Előnézeti panel alul &rarr; Előnézeti panel jobb oldalon &rarr; Előnézeti panel kikapcsolása.<br>A panel eszköztárán lévő gombra kattintva válthat, a jobb gombbal pedig közvetlenül választhat. A határ húzásával méretezhet. Minden panel megjegyzi a saját helyét és méretét.",
      hx_027: [["a részletek sávja", "az előnézeti panel"]],
      hx_039: [["a részletek panel", "az előnézeti panel"]],
      hx_059: [["részletező sávja", "előnézeti panelje"]],
      f_preview_d: [["a részletek sávjában", "az előnézeti panelen"]],
      h_start_p3: [[", majd felajánlja a kilépést", ""]],
      hx_058: [["A <b>Ctrl+Alt+Left</b> egymás mellé, a <b>Ctrl+Alt+Up</b> egymás alá teszi a paneleket.", "A panel eszköztárára jobb gombbal kattintva egymás mellé vagy egymás alá teheti a paneleket."], ["A <b>Ctrl+Alt+T</b>", "Az <b>Alt+F8</b>"], ["+", "A <b>Ctrl+Alt</b> és egy nyíl az arra lévő panelre lép."]],
      h_tabs_p1: [["+", "A <b>Ctrl+Shift+T</b> újra megnyitja az utoljára bezárt lapot."]]
    },
    "pl": {
      hx_065: "Panel podglądu",
      hx_067: "<b>Alt+P</b>: Panel podglądu na dole &rarr; Panel podglądu po prawej &rarr; Ukryj panel podglądu.<br>Kliknij przycisk na pasku narzędzi panelu, aby przełączać, lub kliknij go prawym przyciskiem myszy, aby wybrać. Przeciągnij granicę, aby zmienić rozmiar. Każdy panel pamięta własne położenie i rozmiar.",
      hx_027: [["pasek szczegółów", "panel podglądu"]],
      hx_039: [["panel szczegółów", "panel podglądu"]],
      hx_059: [["pasek szczegółów", "panel podglądu"]],
      f_preview_d: [["panelu szczegółów", "panelu podglądu"]],
      h_start_p3: [[", a na końcu proponuje wyjście", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> ustawia panele obok siebie, a <b>Ctrl+Alt+Up</b> jeden nad drugim.", "Kliknij prawym przyciskiem myszy pasek narzędzi panelu, aby ustawić panele obok siebie lub jeden nad drugim."], ["+", "<b>Ctrl+Alt</b> ze strzałką przechodzi do panelu po tej stronie."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> otwiera ponownie ostatnio zamkniętą kartę."]]
    },
    "es": {
      hx_065: "Panel de vista previa",
      hx_067: "<b>Alt+P</b>: Panel de vista previa abajo &rarr; Panel de vista previa a la derecha &rarr; Ocultar panel de vista previa.<br>Haz clic en el botón de la barra del panel para alternar o haz clic derecho en él para elegir. Arrastra el borde para cambiar el tamaño. Cada panel recuerda su propia posición y tamaño.",
      hx_027: [["la franja de detalles", "el panel de vista previa"]],
      hx_039: [["panel de detalles", "panel de vista previa"]],
      hx_059: [["franja de detalles", "panel de vista previa"]],
      f_preview_d: [["panel de detalles", "panel de vista previa"]],
      h_start_p3: [[", y luego se ofrece a salir", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> pone los paneles en paralelo y <b>Ctrl+Alt+Up</b> los apila.", "Haz clic derecho en la barra de un panel para poner los paneles en paralelo o uno encima de otro."], ["+", "<b>Ctrl+Alt</b> con una flecha va al panel de ese lado."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> vuelve a abrir la última pestaña cerrada."]]
    },
    "de": {
      hx_065: "Vorschaubereich",
      hx_067: "<b>Alt+P</b>: Vorschaubereich unten &rarr; Vorschaubereich rechts &rarr; Vorschaubereich aus.<br>Klicke auf die Schaltfläche in der Leiste des Bereichs zum Wechseln oder mit der rechten Maustaste darauf zur Auswahl. Ziehe die Trennlinie zum Ändern der Größe. Jeder Bereich merkt sich seine eigene Position und Größe.",
      hx_027: [["Der Detailstreifen", "Der Vorschaubereich"]],
      hx_039: [["der Detailbereich", "der Vorschaubereich"]],
      hx_059: [["eigenen Detailstreifen", "eigenen Vorschaubereich"]],
      f_preview_d: [["im Detailbereich", "im Vorschaubereich"]],
      h_start_p3: [["stoppt dann eine laufende Suche und bietet danach das Beenden an", "dann stoppt es eine laufende Suche"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> ordnet Bereiche nebeneinander an, <b>Ctrl+Alt+Up</b> übereinander.", "Klicke mit der rechten Maustaste auf die Leiste eines Bereichs, um die Bereiche nebeneinander oder übereinander anzuordnen."], ["+", "<b>Ctrl+Alt</b> und eine Pfeiltaste wechseln zum Bereich in dieser Richtung."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> öffnet den zuletzt geschlossenen Tab wieder."]]
    },
    "fr": {
      hx_065: "Volet d'aperçu",
      hx_067: "<b>Alt+P</b>: Volet d'aperçu en bas &rarr; Volet d'aperçu à droite &rarr; Masquer le volet d'aperçu.<br>Cliquez sur le bouton de la barre du volet pour changer de position, ou faites un clic droit dessus pour choisir. Faites glisser la séparation pour redimensionner. Chaque volet conserve sa position et sa taille.",
      hx_027: [["la bande de détails", "le volet d'aperçu"]],
      hx_039: [["le volet de détails", "le volet d'aperçu"]],
      hx_059: [["sa bande de détails", "son volet d'aperçu"]],
      f_preview_d: [["le bandeau de détails", "le volet d'aperçu"]],
      h_start_p3: [[", puis propose de quitter", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> place les volets côte à côte et <b>Ctrl+Alt+Up</b> les superpose.", "Faites un clic droit sur la barre d'un volet pour placer les volets côte à côte ou l'un au-dessus de l'autre."], ["+", "<b>Ctrl+Alt</b> avec une flèche va au volet de ce côté."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> rouvre le dernier onglet fermé."]]
    },
    "tr": {
      hx_065: "Önizleme bölmesi",
      hx_067: "<b>Alt+P</b>: Önizleme bölmesi altta &rarr; Önizleme bölmesi sağda &rarr; Önizleme bölmesini gizle.<br>Geçiş yapmak için bölmenin araç çubuğundaki düğmeye tıklayın veya seçim yapmak için ona sağ tıklayın. Boyutu değiştirmek için sınırı sürükleyin. Her bölme kendi konumunu ve boyutunu hatırlar.",
      hx_027: [["ayrıntılar şeridi", "önizleme bölmesi"]],
      hx_039: [["ayrıntı bölmesi", "önizleme bölmesi"]],
      hx_059: [["ayrıntı şeridi", "önizleme bölmesi"]],
      f_preview_d: [["ayrıntı şeridinde", "önizleme bölmesinde"]],
      h_start_p3: [[", sonra çıkmayı önerir", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> bölmeleri yan yana, <b>Ctrl+Alt+Up</b> üst üste koyar.", "Bölmeleri yan yana veya üst üste koymak için bir bölmenin araç çubuğuna sağ tıklayın."], ["+", "<b>Ctrl+Alt</b> ile bir ok tuşu o yöndeki bölmeye gider."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> son kapatılan sekmeyi yeniden açar."]]
    },
    "zh-cn": {
      hx_065: "预览窗格",
      hx_067: "<b>Alt+P</b>: 在底部显示预览窗格 &rarr; 在右侧显示预览窗格 &rarr; 隐藏预览窗格。<br>单击窗格工具栏上的按钮可循环切换，右键单击该按钮可直接选择。拖动分隔线可调整大小。每个窗格分别记住自己的位置和大小。",
      hx_027: [["详细信息栏", "预览窗格"]],
      hx_039: [["详细信息窗格", "预览窗格"]],
      hx_059: [["详细信息栏", "预览窗格"]],
      f_preview_d: [["详细信息栏", "预览窗格"]],
      h_start_p3: [["，然后才提议退出程序", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> 让窗格左右并排，<b>Ctrl+Alt+Up</b> 让窗格上下堆叠。", "右键单击窗格的工具栏，可让窗格左右并排或上下堆叠。"], ["+", "<b>Ctrl+Alt</b> 加方向键转到该方向的窗格。"]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> 重新打开最近关闭的标签页。"]]
    },
    "zh": {
      hx_065: "預覽窗格",
      hx_067: "<b>Alt+P</b>: 在底部顯示預覽窗格 &rarr; 在右側顯示預覽窗格 &rarr; 隱藏預覽窗格。<br>按一下窗格工具列上的按鈕可循環切換，右鍵按一下該按鈕可直接選擇。拖曳分隔線可調整大小。每個窗格會分別記住自己的位置和大小。",
      hx_027: [["詳細資訊列", "預覽窗格"]],
      hx_039: [["詳細資訊窗格", "預覽窗格"]],
      hx_059: [["詳細資料列", "預覽窗格"]],
      f_preview_d: [["詳細資訊列", "預覽窗格"]],
      h_start_p3: [["，然後才提議結束程式", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> 讓窗格左右並排，<b>Ctrl+Alt+Up</b> 讓窗格上下堆疊。", "右鍵按一下窗格的工具列，可讓窗格左右並排或上下堆疊。"], ["+", "<b>Ctrl+Alt</b> 加方向鍵移至該方向的窗格。"]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> 重新開啟最近關閉的分頁。"]]
    },
    "cs": {
      hx_065: "Panel náhledu",
      hx_067: "<b>Alt+P</b>: Panel náhledu dole &rarr; Panel náhledu vpravo &rarr; Vypnout panel náhledu.<br>Kliknutím na tlačítko na liště panelu přepínáte možnosti, pravým tlačítkem na něm vyberete přímo. Tažením hranice změníte velikost. Každý panel si pamatuje vlastní polohu a velikost.",
      hx_027: [["pruh podrobností", "panel náhledu"]],
      hx_039: [["panel podrobností", "panel náhledu"]],
      hx_059: [["pruh podrobností", "panel náhledu"]],
      f_preview_d: [["panelu podrobností", "panelu náhledu"]],
      h_start_p3: [[" a nakonec nabídne ukončení", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> dá panely vedle sebe a <b>Ctrl+Alt+Up</b> nad sebe.", "Kliknutím pravým tlačítkem na lištu panelu dáte panely vedle sebe nebo nad sebe."], ["+", "<b>Ctrl+Alt</b> se šipkou přejde na panel v tom směru."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> znovu otevře naposledy zavřenou kartu."]]
    },
    "ja": {
      hx_065: "プレビュー ペイン",
      hx_067: "<b>Alt+P</b>: プレビュー ペインを下に表示 &rarr; プレビュー ペインを右に表示 &rarr; プレビュー ペインを非表示。<br>ペインのツール バーにあるボタンをクリックして切り替えるか、同じボタンを右クリックして選択します。境界をドラッグしてサイズを変更します。各ペインは自分の位置とサイズを記憶します。",
      hx_027: [["詳細の帯", "プレビュー ペイン"]],
      hx_039: [["詳細ペイン", "プレビュー ペイン"]],
      hx_059: [["詳細ストリップ", "プレビュー ペイン"]],
      f_preview_d: [["詳細の帯", "プレビュー ペイン"]],
      h_start_p3: [["検索を止め、その次に終了を提案します", "検索を止めます"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> は左右に、<b>Ctrl+Alt+Up</b> は上下に並べます。", "ペインのツール バーを右クリックすると、左右または上下に並べられます。"], ["+", "<b>Ctrl+Alt</b> と矢印キーでその方向のペインに移動します。"]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> で最後に閉じたタブを開き直します。"]]
    },
    "bn": {
      hx_065: "প্রিভিউ প্যান",
      hx_067: "<b>Alt+P</b>: নিচে প্রিভিউ প্যান &rarr; ডান দিকে প্রিভিউ প্যান &rarr; প্রিভিউ প্যান বন্ধ।<br>প্যানের টুলবারের বোতামে ক্লিক করে পরিবর্তন করুন বা সেটিতে ডান ক্লিক করে বেছে নিন। আকার বদলাতে সীমানা টানুন। প্রতিটি প্যান নিজের অবস্থান ও আকার মনে রাখে।",
      hx_027: [["বিস্তারিত ফিতাও", "প্রিভিউ প্যানও"]],
      hx_039: [["বিস্তারিত প্যান", "প্রিভিউ প্যান"]],
      hx_059: [["বিবরণ স্ট্রিপ", "প্রিভিউ প্যান"]],
      f_preview_d: [["বিস্তারিত ফিতায়", "প্রিভিউ প্যানে"]],
      h_start_p3: [[", তারপর বেরিয়ে যাওয়ার প্রস্তাব দেয়", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> প্যানগুলো পাশাপাশি এবং <b>Ctrl+Alt+Up</b> উপর-নিচে সাজায়।", "প্যানগুলো পাশাপাশি বা উপর-নিচে সাজাতে প্যানের টুলবারে ডান ক্লিক করুন।"], ["+", "<b>Ctrl+Alt</b> আর একটি তীর চাপলে ওই দিকের প্যানে যাওয়া যায়।"]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> শেষ বন্ধ করা ট্যাবটি আবার খোলে।"]]
    },
    "it": {
      hx_065: "Riquadro di anteprima",
      hx_067: "<b>Alt+P</b>: Riquadro di anteprima in basso &rarr; Riquadro di anteprima a destra &rarr; Nascondi riquadro di anteprima.<br>Fai clic sul pulsante nella barra del riquadro per alternare le posizioni, oppure fai clic destro su di esso per scegliere. Trascina il bordo per ridimensionare. Ogni riquadro ricorda la propria posizione e le proprie dimensioni.",
      hx_027: [["la striscia dei dettagli", "il riquadro di anteprima"]],
      hx_039: [["il pannello dei dettagli", "il riquadro di anteprima"]],
      hx_059: [["la propria striscia dei dettagli", "il proprio riquadro di anteprima"]],
      f_preview_d: [["riquadro dei dettagli", "riquadro di anteprima"]],
      h_start_p3: [[", poi propone di uscire", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> affianca i riquadri e <b>Ctrl+Alt+Up</b> li sovrappone.", "Fai clic destro sulla barra di un riquadro per affiancare i riquadri o sovrapporli."], ["+", "<b>Ctrl+Alt</b> con una freccia passa al riquadro su quel lato."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> riapre l'ultima scheda chiusa."]]
    },
    "ru": {
      hx_065: "Панель предпросмотра",
      hx_067: "<b>Alt+P</b>: Панель предпросмотра снизу &rarr; Панель предпросмотра справа &rarr; Скрыть панель предпросмотра.<br>Нажимайте кнопку на полосе инструментов панели для переключения или щелкните её правой кнопкой мыши для выбора. Перетаскивайте границу для изменения размера. Каждая панель запоминает собственные положение и размер.",
      hx_027: [["полоса сведений", "панель предпросмотра"]],
      hx_039: [["панель сведений", "панель предпросмотра"]],
      hx_059: [["полоса сведений", "панель предпросмотра"]],
      f_preview_d: [["панели сведений", "панели предпросмотра"]],
      h_start_p3: [["затем останавливает идущий поиск, а затем предлагает выйти", "а затем останавливает идущий поиск"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> ставит панели рядом, а <b>Ctrl+Alt+Up</b> друг над другом.", "Щелкните правой кнопкой мыши полосу инструментов панели, чтобы поставить панели рядом или друг над другом."], ["+", "<b>Ctrl+Alt</b> со стрелкой переходит на панель с той стороны."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> снова открывает последнюю закрытую вкладку."]]
    },
    "kk": {
      hx_065: "Алдын ала қарау тақтасы",
      hx_067: "<b>Alt+P</b>: Алдын ала қарау тақтасы төменде &rarr; Алдын ала қарау тақтасы оң жақта &rarr; Алдын ала қарау тақтасын жасыру.<br>Тақтаның құралдар жолағындағы түймені басып ауыстырыңыз немесе оны тінтуірдің оң жақ түймесімен басып таңдаңыз. Өлшемді өзгерту үшін шекараны сүйреңіз. Әр тақта өз орны мен өлшемін сақтайды.",
      hx_027: [["мәліметтер жолағы", "алдын ала қарау тақтасы"]],
      hx_039: [["мәліметтер тақтасы", "алдын ала қарау тақтасы"]],
      hx_059: [["мәліметтер жолағы", "алдын ала қарау тақтасы"]],
      f_preview_d: [["мәліметтер панелінде", "алдын ала қарау тақтасында"]],
      h_start_p3: [[", одан кейін шығуды ұсынады", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> тақталарды қатар, ал <b>Ctrl+Alt+Up</b> бірінің үстіне бірін қояды.", "Тақталарды қатар немесе бірінің үстіне бірін қою үшін тақтаның құралдар жолағын тінтуірдің оң жақ түймесімен басыңыз."], ["+", "<b>Ctrl+Alt</b> пен көрсеткі пернесі сол жақтағы тақтаға өтеді."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> соңғы жабылған қойындыны қайта ашады."]]
    },
    "uk": {
      hx_065: "Панель попереднього перегляду",
      hx_067: "<b>Alt+P</b>: Панель попереднього перегляду внизу &rarr; Панель попереднього перегляду праворуч &rarr; Приховати панель попереднього перегляду.<br>Натискайте кнопку на смузі інструментів панелі для перемикання або клацніть її правою кнопкою миші для вибору. Перетягніть межу, щоб змінити розмір. Кожна панель запам’ятовує власні розташування та розмір.",
      hx_027: [["смуга відомостей", "панель попереднього перегляду"]],
      hx_039: [["панель відомостей", "панель попереднього перегляду"]],
      hx_059: [["смугу подробиць", "панель попереднього перегляду"]],
      f_preview_d: [["панелі відомостей", "панелі попереднього перегляду"]],
      h_start_p3: [["потім зупиняє пошук, що виконується, а потім пропонує вийти", "а потім зупиняє пошук, що виконується"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> ставить панелі поруч, а <b>Ctrl+Alt+Up</b> одну над одною.", "Клацніть правою кнопкою миші смугу інструментів панелі, щоб поставити панелі поруч або одну над одною."], ["+", "<b>Ctrl+Alt</b> зі стрілкою переходить до панелі з того боку."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> знову відкриває останню закриту вкладку."]]
    },
    "nb": {
      hx_065: "Forhåndsvisningsrute",
      hx_067: "<b>Alt+P</b>: Forhåndsvisningsrute nederst &rarr; Forhåndsvisningsrute til høyre &rarr; Skjul forhåndsvisningsruten.<br>Klikk på knappen på rutens verktøylinje for å bytte, eller høyreklikk på den for å velge. Dra i skillelinjen for å endre størrelse. Hver rute husker sin egen plassering og størrelse.",
      hx_027: [["detaljstripen", "forhåndsvisningsruten"]],
      hx_039: [["detaljruten", "forhåndsvisningsruten"]],
      hx_059: [["detaljstripe", "forhåndsvisningsrute"]],
      f_preview_d: [["detaljfeltet", "forhåndsvisningsruten"]],
      h_start_p3: [["deretter stopper den et pågående søk, og så tilbyr den å avslutte", "og deretter stopper den et pågående søk"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> legger ruter side ved side, og <b>Ctrl+Alt+Up</b> stabler dem.", "Høyreklikk på verktøylinjen til en rute for å legge rutene side ved side eller over hverandre."], ["+", "<b>Ctrl+Alt</b> og en piltast går til ruten på den siden."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> åpner den sist lukkede fanen igjen."]]
    },
    "pt": {
      hx_065: "Painel de visualização",
      hx_067: "<b>Alt+P</b>: Painel de visualização embaixo &rarr; Painel de visualização à direita &rarr; Ocultar painel de visualização.<br>Clique no botão da barra do painel para alternar ou clique nele com o botão direito para escolher. Arraste a divisória para redimensionar. Cada painel lembra a própria posição e o próprio tamanho.",
      hx_027: [["a faixa de detalhes", "o painel de visualização"]],
      hx_039: [["painel de detalhes", "painel de visualização"]],
      hx_059: [["faixa de detalhes", "painel de visualização"]],
      f_preview_d: [["painel de detalhes", "painel de visualização"]],
      h_start_p3: [[" e depois oferece para sair", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> coloca os painéis lado a lado e <b>Ctrl+Alt+Up</b> os empilha.", "Clique com o botão direito na barra de um painel para colocar os painéis lado a lado ou um acima do outro."], ["+", "<b>Ctrl+Alt</b> com uma seta vai para o painel daquele lado."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> reabre a última aba fechada."]]
    },
    "sv": {
      hx_065: "Förhandsgranskningspanel",
      hx_067: "<b>Alt+P</b>: Förhandsgranskningspanel nederst &rarr; Förhandsgranskningspanel till höger &rarr; Förhandsgranskningspanel av.<br>Klicka på knappen i panelens verktygsfält för att växla, eller högerklicka på den för att välja. Dra i gränsen för att ändra storlek. Varje panel kommer ihåg sin egen position och storlek.",
      hx_027: [["detaljfältet", "förhandsgranskningspanelen"]],
      hx_039: [["detaljpanelen", "förhandsgranskningspanelen"]],
      hx_059: [["detaljremsa", "förhandsgranskningspanel"]],
      f_preview_d: [["detaljfältet", "förhandsgranskningspanelen"]],
      h_start_p3: [["stoppar sedan en pågående sökning och erbjuder därefter att avsluta", "och stoppar sedan en pågående sökning"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> lägger paneler sida vid sida och <b>Ctrl+Alt+Up</b> staplar dem.", "Högerklicka på en panels verktygsfält för att lägga panelerna sida vid sida eller ovanför varandra."], ["+", "<b>Ctrl+Alt</b> och en piltangent går till panelen åt det hållet."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> öppnar den senast stängda fliken igen."]]
    },
    "ko": {
      hx_065: "미리 보기 창",
      hx_067: "<b>Alt+P</b>: 아래쪽에 미리 보기 창 &rarr; 오른쪽에 미리 보기 창 &rarr; 미리 보기 창 끄기.<br>창의 도구 모음에 있는 단추를 클릭해 순환하거나, 같은 단추를 마우스 오른쪽 단추로 클릭해 선택합니다. 경계를 끌어 크기를 조절합니다. 각 창은 자체 위치와 크기를 기억합니다.",
      hx_027: [["세부 정보 띠", "미리 보기 창"]],
      hx_039: [["세부 정보 창", "미리 보기 창"]],
      hx_059: [["세부 정보 띠가", "미리 보기 창이"]],
      f_preview_d: [["세부 정보 띠", "미리 보기 창"]],
      h_start_p3: [["중지하고, 그다음에는 종료할지 묻습니다", "중지합니다"]],
      hx_058: [["<b>Ctrl+Alt+Left</b>는 창을 좌우로, <b>Ctrl+Alt+Up</b>은 위아래로 놓습니다.", "창의 도구 모음을 마우스 오른쪽 단추로 클릭하면 창을 좌우나 위아래로 놓을 수 있습니다."], ["<b>Ctrl+Alt+T</b>는", "<b>Alt+F8</b>은"], ["+", "<b>Ctrl+Alt</b>와 화살표 키를 누르면 그 방향의 창으로 이동합니다."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b>는 마지막으로 닫은 탭을 다시 엽니다."]]
    },
    "ar": {
      hx_065: "جزء المعاينة",
      hx_067: "<b>Alt+P</b>: جزء المعاينة في الأسفل &rarr; جزء المعاينة على اليسار &rarr; إيقاف جزء المعاينة.<br>انقر الزر في شريط أدوات اللوحة للتبديل بين الأوضاع، أو انقره بزر الماوس الأيمن للاختيار. اسحب الحد لتغيير الحجم. وتتذكر كل لوحة موضعها وحجمها.",
      hx_027: [["شريط التفاصيل", "جزء المعاينة"]],
      hx_039: [["جزء التفاصيل", "جزء المعاينة"]],
      hx_059: [["وشريط تفاصيلها", "وجزء المعاينة الخاص بها"]],
      f_preview_d: [["جزء التفاصيل", "جزء المعاينة"]],
      h_start_p3: [["، ثم يعرض الخروج", ""]],
      hx_058: [["يضع <b>Ctrl+Alt+Left</b> اللوحات جنبًا إلى جنب ويضعها <b>Ctrl+Alt+Up</b> فوق بعضها.", "انقر شريط أدوات اللوحة بزر الماوس الأيمن لوضع اللوحات جنبًا إلى جنب أو فوق بعضها."], ["+", "وينتقل <b>Ctrl+Alt</b> مع سهم إلى اللوحة في ذلك الاتجاه."]],
      h_tabs_p1: [["+", "يعيد <b>Ctrl+Shift+T</b> فتح آخر علامة تبويب مغلقة."]]
    },
    "he": {
      hx_065: "חלונית תצוגה מקדימה",
      hx_067: "<b>Alt+P</b>: חלונית תצוגה מקדימה בתחתית &rarr; חלונית תצוגה מקדימה בצד &rarr; חלונית תצוגה מקדימה כבויה.<br>לוחצים על הכפתור שבסרגל הכלים של החלונית כדי לעבור בין המצבים, או לוחצים עליו לחיצה ימנית כדי לבחור. גוררים את הגבול כדי לשנות גודל. כל חלונית זוכרת את המיקום והגודל שלה.",
      hx_027: [["רצועת הפרטים", "חלונית התצוגה המקדימה"]],
      hx_039: [["ולוח הפרטים מציג", "וחלונית התצוגה המקדימה מציגה"]],
      hx_059: [["ורצועת פרטים משלה", "וחלונית תצוגה מקדימה משלה"]],
      f_preview_d: [["בחלונית הפרטים", "בחלונית התצוגה המקדימה"]],
      h_start_p3: [["אחר כך עוצר חיפוש רץ, ואז מציע לצאת", "ואחר כך עוצר חיפוש רץ"]],
      hx_058: [["<b>Ctrl+Alt+Left</b> מציב את החלוניות זו לצד זו ו-<b>Ctrl+Alt+Up</b> מציב אותן זו מעל זו.", "לוחצים לחיצה ימנית על סרגל הכלים של חלונית כדי להציב את החלוניות זו לצד זו או זו מעל זו."], ["+", "<b>Ctrl+Alt</b> עם חץ עובר לחלונית שבצד הזה."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> פותח מחדש את הלשונית האחרונה שנסגרה."]]
    },
    "fa": {
      hx_065: "قاب پیش‌نمایش",
      hx_067: "<b>Alt+P</b>: قاب پیش‌نمایش در پایین &rarr; قاب پیش‌نمایش در چپ &rarr; قاب پیش‌نمایش خاموش.<br>روی دکمه نوار ابزار پنل کلیک کنید تا بچرخد، یا روی همان راست‌کلیک کنید تا انتخاب کنید. مرز را بکشید تا اندازه عوض شود. هر پنل موقعیت و اندازه خودش را به خاطر می‌سپارد.",
      hx_027: [["نوار جزئیات", "قاب پیش‌نمایش"]],
      hx_039: [["پنل جزئیات", "قاب پیش‌نمایش"]],
      hx_059: [["نوار جزئیات", "قاب پیش‌نمایش"]],
      f_preview_d: [["نوار جزئیات", "قاب پیش‌نمایش"]],
      h_start_p3: [["، بعد پیشنهاد خروج می‌دهد", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> پنل‌ها را کنار هم و <b>Ctrl+Alt+Up</b> زیر هم می‌گذارد.", "برای گذاشتن پنل‌ها کنار هم یا زیر هم، روی نوار ابزار یک پنل راست‌کلیک کنید."], ["+", "<b>Ctrl+Alt</b> همراه با یک کلید جهت به پنلِ آن سمت می‌رود."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> آخرین زبانه بسته‌شده را دوباره باز می‌کند."]]
    },
    "ur": {
      hx_065: "پیش منظر پین",
      hx_067: "<b>Alt+P</b>: پیش منظر پین نیچے &rarr; پیش منظر پین بائیں &rarr; پیش منظر پین بند۔<br>گھمانے کے لیے پین کے ٹول بار کے بٹن پر کلک کریں، یا چننے کے لیے اسی پر رائٹ کلک کریں۔ سائز بدلنے کے لیے حد کو گھسیٹیں۔ ہر پین اپنی جگہ اور سائز یاد رکھتا ہے۔",
      hx_027: [["تفصیلات کی پٹی", "پیش منظر پین"], ["دکھا رہی ہوتی ہے", "دکھا رہا ہوتا ہے"]],
      hx_039: [["تفصیلات کا پین", "پیش منظر پین"]],
      hx_059: [["تفصیلات کی پٹی ہے", "پیش منظر پین ہیں"]],
      f_preview_d: [["تفصیلات کی پٹی", "پیش منظر پین"]],
      h_start_p3: [["، پھر باہر نکلنے کی پیشکش کرتی ہے", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> پینز کو ساتھ ساتھ اور <b>Ctrl+Alt+Up</b> اوپر نیچے رکھتا ہے۔", "پینز کو ساتھ ساتھ یا اوپر نیچے رکھنے کے لیے پین کے ٹول بار پر رائٹ کلک کریں۔"], ["+", "<b>Ctrl+Alt</b> کے ساتھ تیر دبانے سے اس طرف کے پین پر چلے جاتے ہیں۔"]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> آخری بند کیا گیا ٹیب دوبارہ کھولتا ہے۔"]]
    },
    "hi": {
      hx_065: "पूर्वावलोकन पैन",
      hx_067: "<b>Alt+P</b>: नीचे पूर्वावलोकन पैन &rarr; दाईं ओर पूर्वावलोकन पैन &rarr; पूर्वावलोकन पैन बंद।<br>बारी-बारी से बदलने के लिए पैन के टूलबार के बटन पर क्लिक करें, या चुनने के लिए उसी पर राइट-क्लिक करें। आकार बदलने के लिए सीमा खींचें। हर पैन अपनी स्थिति और आकार याद रखता है।",
      hx_027: [["विवरण पट्टी", "पूर्वावलोकन पैन"], ["दिखाती हुई", "दिखाता हुआ"]],
      hx_039: [["विवरण पैन", "पूर्वावलोकन पैन"]],
      hx_059: [["विवरण पट्टी", "पूर्वावलोकन पैन"]],
      f_preview_d: [["विवरण पट्टी", "पूर्वावलोकन पैन"]],
      h_start_p3: [[", फिर बाहर निकलने की पेशकश करती है", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> पैनों को अगल-बगल और <b>Ctrl+Alt+Up</b> ऊपर-नीचे रखता है।", "पैनों को अगल-बगल या ऊपर-नीचे रखने के लिए पैन के टूलबार पर राइट-क्लिक करें।"], ["+", "<b>Ctrl+Alt</b> के साथ तीर दबाने पर उस ओर के पैन पर जाते हैं।"]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> आख़िरी बंद किया गया टैब फिर से खोलता है।"]]
    },
    "id": {
      hx_065: "Panel pratinjau",
      hx_067: "<b>Alt+P</b>: Panel pratinjau di bawah &rarr; Panel pratinjau di kanan &rarr; Panel pratinjau mati.<br>Klik tombol di bilah alat panel untuk bergilir, atau klik kanan tombol itu untuk memilih. Seret batasnya untuk mengubah ukuran. Setiap panel mengingat posisi dan ukurannya sendiri.",
      hx_027: [["strip detail", "panel pratinjau"]],
      hx_039: [["panel detail", "panel pratinjau"]],
      hx_059: [["strip detailnya", "panel pratinjaunya"]],
      f_preview_d: [["panel detail", "panel pratinjau"]],
      h_start_p3: [[", lalu menawarkan untuk keluar", ""]],
      hx_058: [["<b>Ctrl+Alt+Left</b> menaruh panel berdampingan dan <b>Ctrl+Alt+Up</b> menumpuknya.", "Klik kanan bilah alat sebuah panel untuk menaruh panel berdampingan atau bertumpuk."], ["+", "<b>Ctrl+Alt</b> dengan tombol panah berpindah ke panel di arah itu."]],
      h_tabs_p1: [["+", "<b>Ctrl+Shift+T</b> membuka kembali tab yang terakhir ditutup."]]
    }
  };
  // Folder sizes, added at the end of the text about the column headings. The bold words are the app's own menu line.
  var sizes = {
    "sl": "Tam izberite <b>Pokaži velikosti map</b>, če želite videti, koliko prostora zasede posamezna mapa. Na začetku je izklopljeno, ker prebere vse, kar je v vsaki mapi. Podokno za predogled velikost izbrane mape pokaže v vsakem primeru.",
    "vi": "Chọn <b>Hiển thị kích thước thư mục</b> trong menu đó để xem mỗi thư mục chiếm bao nhiêu dung lượng. Ban đầu tùy chọn này tắt vì nó phải đọc mọi thứ bên trong từng thư mục. Ngăn xem trước luôn hiện kích thước của thư mục đang chọn.",
    "hu": "Ugyanitt a <b>Mappák méretének megjelenítése</b> pont megmutatja, mennyi helyet foglalnak az egyes mappák. Kezdetben ki van kapcsolva, mert minden mappa teljes tartalmát beolvassa. Az előnézeti panel a kijelölt mappa méretét enélkül is mutatja.",
    "pl": "Wybierz tam <b>Pokaż rozmiary folderów</b>, aby zobaczyć, ile miejsca zajmuje każdy folder. Na początku jest to wyłączone, bo odczytuje całą zawartość każdego folderu. Panel podglądu pokazuje rozmiar zaznaczonego folderu niezależnie od tego.",
    "es": "Elige ahí <b>Mostrar el tamaño de las carpetas</b> para ver cuánto ocupa cada carpeta. Al principio está desactivado, porque lee todo lo que hay dentro de cada carpeta. El panel de vista previa muestra el tamaño de la carpeta seleccionada en cualquier caso.",
    "de": "Wähle dort <b>Ordnergrößen anzeigen</b>, um zu sehen, wie viel jeder Ordner belegt. Das ist anfangs aus, weil dafür alles in jedem Ordner gelesen wird. Der Vorschaubereich zeigt die Größe eines ausgewählten Ordners in jedem Fall.",
    "fr": "Choisissez-y <b>Afficher la taille des dossiers</b> pour voir la place qu'occupe chaque dossier. L'option est désactivée au départ, car elle lit tout le contenu de chaque dossier. Le volet d'aperçu affiche la taille du dossier sélectionné dans tous les cas.",
    "tr": "Her klasörün ne kadar yer kapladığını görmek için aynı menüden <b>Klasör boyutlarını göster</b> seçeneğini seçin. Her klasörün içindeki her şeyi okuduğu için başlangıçta kapalıdır. Önizleme bölmesi, seçili klasörün boyutunu her durumda gösterir.",
    "zh-cn": "在该菜单中选择<b>显示文件夹大小</b>，即可查看每个文件夹占用多少空间。此项默认关闭，因为它要读取每个文件夹中的全部内容。无论是否开启，预览窗格都会显示所选文件夹的大小。",
    "zh": "在該選單中選擇<b>顯示資料夾大小</b>，即可查看每個資料夾占用多少空間。此項預設為關閉，因為它要讀取每個資料夾中的全部內容。無論是否開啟，預覽窗格都會顯示所選資料夾的大小。",
    "cs": "Volbou <b>Zobrazit velikosti složek</b> v téže nabídce zjistíte, kolik místa zabírá každá složka. Zpočátku je vypnutá, protože čte veškerý obsah každé složky. Panel náhledu ukazuje velikost vybrané složky v každém případě.",
    "ja": "同じメニューの<b>フォルダーのサイズを表示</b>を選ぶと、各フォルダーの使用容量がわかります。各フォルダーの中身をすべて読み取るため、最初はオフになっています。プレビュー ペインには、この設定に関係なく、選択したフォルダーのサイズが表示されます。",
    "bn": "প্রতিটি ফোল্ডার কতটা জায়গা নিচ্ছে তা দেখতে সেখানে <b>ফোল্ডারের আকার দেখান</b> বেছে নিন। শুরুতে এটি বন্ধ থাকে, কারণ এটি প্রতিটি ফোল্ডারের ভেতরের সবকিছু পড়ে। এটি বন্ধ থাকলেও প্রিভিউ প্যান নির্বাচিত ফোল্ডারের আকার দেখায়।",
    "it": "Scegli lì <b>Mostra le dimensioni delle cartelle</b> per vedere quanto spazio occupa ogni cartella. All'inizio è disattivato, perché legge tutto il contenuto di ogni cartella. Il riquadro di anteprima mostra comunque la dimensione della cartella selezionata.",
    "ru": "Выберите там <b>Показывать размер папок</b>, чтобы увидеть, сколько места занимает каждая папка. Сначала это выключено, потому что читается всё содержимое каждой папки. Панель предпросмотра показывает размер выбранной папки в любом случае.",
    "kk": "Әр қалтаның қанша орын алатынын көру үшін сол мәзірден <b>Қалталардың өлшемін көрсету</b> тармағын таңдаңыз. Бастапқыда ол өшірулі, себебі әр қалтаның ішіндегінің бәрін оқиды. Алдын ала қарау тақтасы таңдалған қалтаның өлшемін бәрібір көрсетеді.",
    "uk": "Виберіть там <b>Показувати розмір папок</b>, щоб побачити, скільки місця займає кожна папка. Спочатку це вимкнено, бо читається весь вміст кожної папки. Панель попереднього перегляду показує розмір вибраної папки в будь-якому разі.",
    "nb": "Velg <b>Vis mappestørrelser</b> der for å se hvor mye plass hver mappe tar. Det er av til å begynne med, fordi alt i hver mappe må leses. Forhåndsvisningsruten viser størrelsen på en valgt mappe uansett.",
    "pt": "Escolha ali <b>Mostrar o tamanho das pastas</b> para ver quanto espaço cada pasta ocupa. No início a opção vem desativada, porque lê tudo o que há dentro de cada pasta. O painel de visualização mostra o tamanho da pasta selecionada de qualquer forma.",
    "sv": "Välj <b>Visa mappstorlekar</b> där för att se hur mycket plats varje mapp tar. Det är av från början, eftersom allt i varje mapp måste läsas. Förhandsgranskningspanelen visar storleken på en markerad mapp i vilket fall.",
    "ko": "같은 메뉴에서 <b>폴더 크기 표시</b>를 선택하면 폴더마다 얼마나 차지하는지 볼 수 있습니다. 각 폴더 안의 모든 내용을 읽기 때문에 처음에는 꺼져 있습니다. 미리 보기 창은 이 설정과 관계없이 선택한 폴더의 크기를 표시합니다.",
    "ar": "اختر <b>إظهار أحجام المجلدات</b> من القائمة نفسها لترى المساحة التي يشغلها كل مجلد. يكون هذا الخيار متوقفًا في البداية لأنه يقرأ كل ما في داخل كل مجلد. ويعرض جزء المعاينة حجم المجلد المحدد في كل الأحوال.",
    "he": "בחרו שם ב<b>הצגת גודל התיקיות</b> כדי לראות כמה מקום תופסת כל תיקייה. בהתחלה האפשרות כבויה, כי היא קוראת את כל מה שנמצא בכל תיקייה. חלונית התצוגה המקדימה מציגה את גודל התיקייה שנבחרה בכל מקרה.",
    "fa": "در همان منو <b>نمایش اندازهٔ پوشه‌ها</b> را انتخاب کنید تا ببینید هر پوشه چقدر جا می‌گیرد. این گزینه در ابتدا خاموش است، چون همهٔ محتوای هر پوشه را می‌خواند. قاب پیش‌نمایش در هر حال اندازهٔ پوشهٔ انتخاب‌شده را نشان می‌دهد.",
    "ur": "ہر فولڈر کتنی جگہ لیتا ہے یہ دیکھنے کے لیے اسی مینو میں <b>فولڈرز کا سائز دکھائیں</b> منتخب کریں۔ شروع میں یہ بند ہوتا ہے، کیونکہ یہ ہر فولڈر کے اندر کی ہر چیز پڑھتا ہے۔ پیش منظر پین منتخب فولڈر کا سائز ہر صورت میں دکھاتا ہے۔",
    "hi": "हर फ़ोल्डर कितनी जगह लेता है, यह देखने के लिए उसी मेनू में <b>फ़ोल्डर के आकार दिखाएँ</b> चुनें। शुरू में यह बंद रहता है, क्योंकि यह हर फ़ोल्डर के अंदर की हर चीज़ पढ़ता है। पूर्वावलोकन पैन चुने गए फ़ोल्डर का आकार हर हाल में दिखाता है।",
    "id": "Pilih <b>Tampilkan ukuran folder</b> di menu itu untuk melihat berapa banyak ruang yang dipakai setiap folder. Awalnya opsi ini mati, karena membaca semua isi setiap folder. Panel pratinjau tetap menampilkan ukuran folder yang dipilih.",
    "nl": "Kies daar <b>Mapgroottes tonen</b> om te zien hoeveel ruimte elke map inneemt. Dit staat in het begin uit, omdat alles in elke map wordt gelezen. Het voorbeeldvenster toont de grootte van een geselecteerde map hoe dan ook.",
    "th": "เลือก <b>แสดงขนาดโฟลเดอร์</b> ในเมนูนั้นเพื่อดูว่าแต่ละโฟลเดอร์ใช้พื้นที่เท่าใด ตอนแรกตัวเลือกนี้ปิดอยู่ เพราะต้องอ่านทุกอย่างในแต่ละโฟลเดอร์ บานหน้าต่างตัวอย่างแสดงขนาดของโฟลเดอร์ที่เลือกเสมอ"
  };
  // The rest of 1.9.0 in the guide: the rail's sizes and its free space, the window previews and the bell, each a sentence
  // at the end of its text. The last pair is for the technical page: Performance draws about 20 times a second.
  var guide = {
    "sl": ["V istem meniju so tri velikosti ikon, klik v prazen prostor nad ikonami pa odpre ali zapre drevo map.", "V nastavitvah pod <b>Videz opravilne vrstice</b> izberete velikost teh predogledov ali jih izklopite.", "Meni zvonca odpre tudi stran <b>Ne moti</b> v sistemu Windows.", ["riše po sličicah le", "riše približno 20-krat na sekundo le"]],
    "vi": ["Trình đơn đó cũng có ba cỡ biểu tượng, và bấm vào chỗ trống phía trên các biểu tượng sẽ mở hoặc đóng cây thư mục.", "Trong Cài đặt, mục <b>Giao diện thanh tác vụ</b> cho bạn chọn cỡ các bản xem trước này hoặc tắt chúng.", "Trình đơn của chuông cũng mở trang <b>Không làm phiền</b> của Windows.", ["theo từng khung hình chỉ khi", "khoảng 20 lần mỗi giây, chỉ khi"]],
    "hu": ["Ugyanebben a menüben háromféle ikonméret is van, az ikonok feletti üres helyre kattintva pedig megnyílik vagy bezárul a mappafa.", "A Beállításokban, <b>A tálca megjelenése</b> alatt választható ki ezeknek az előnézeteknek a mérete, és ki is kapcsolhatók.", "A harang menüje a Windows <b>Ne zavarjanak</b> oldalát is megnyitja.", ["képkockánként rajzolva, de csak", "másodpercenként körülbelül 20-szor rajzolva, de csak"]],
    "pl": ["W tym samym menu są trzy rozmiary ikon, a kliknięcie wolnego miejsca nad ikonami otwiera lub zamyka drzewo folderów.", "W Ustawieniach, w części <b>Wygląd paska zadań</b>, wybierzesz rozmiar tych podglądów albo je wyłączysz.", "Menu dzwonka otwiera też stronę <b>Nie przeszkadzać</b> systemu Windows.", ["rysowany klatka po klatce tylko", "rysowany około 20 razy na sekundę tylko"]],
    "es": ["El mismo menú tiene tres tamaños de iconos, y un clic en el espacio libre sobre los iconos abre o cierra el árbol de carpetas.", "En Configuración, en <b>Aspecto de la barra</b>, eliges el tamaño de estas vistas previas o las desactivas.", "El menú de la campana también abre la página <b>No molestar</b> de Windows.", ["dibujado fotograma a fotograma solo", "dibujado unas 20 veces por segundo y solo"]],
    "de": ["Im selben Menü gibt es drei Symbolgrößen, und ein Klick in den freien Platz über den Symbolen öffnet oder schließt den Ordnerbaum.", "In den Einstellungen unter <b>Taskleisten-Aussehen</b> wählst du, wie groß diese Vorschauen sind, oder schaltest sie aus.", "Das Menü der Glocke öffnet auch die Windows-Seite <b>Nicht stören</b>.", ["Bild für Bild gezeichnet, aber nur", "etwa 20 Mal pro Sekunde gezeichnet, aber nur"]],
    "fr": ["Le même menu propose trois tailles d'icônes, et un clic dans l'espace libre au-dessus des icônes ouvre ou ferme l'arborescence.", "Dans les Paramètres, sous <b>Aspect de la barre</b>, vous choisissez la taille de ces aperçus ou vous les désactivez.", "Le menu de la cloche ouvre aussi la page <b>Ne pas déranger</b> de Windows.", ["dessiné image par image seulement", "dessiné environ 20 fois par seconde et seulement"]],
    "tr": ["Aynı menüde üç simge boyutu vardır; simgelerin üstündeki boş alana tıklamak klasör ağacını açar veya kapatır.", "Ayarlarda <b>Görev çubuğu görünümü</b> altında bu önizlemelerin boyutunu seçebilir veya onları kapatabilirsiniz.", "Zilin menüsü Windows'un <b>Rahatsız etmeyin</b> sayfasını da açar.", ["ekrandayken kare kare çizilir", "ekrandayken saniyede yaklaşık 20 kez çizilir"]],
    "zh-cn": ["同一菜单中有三种图标大小；点击图标上方的空白处可打开或关闭文件夹树。", "在设置的<b>任务栏外观</b>中，可以选择这些预览的大小，也可以将其关闭。", "铃铛的菜单还能打开 Windows 的<b>请勿打扰</b>页面。", ["时才逐帧绘制", "时才绘制，每秒约 20 次"]],
    "zh": ["同一選單中有三種圖示大小；按一下圖示上方的空白處可開啟或關閉資料夾樹。", "在設定的<b>工作列外觀</b>中，可以選擇這些預覽的大小，也可以將其關閉。", "鈴鐺的選單還能開啟 Windows 的<b>請勿打擾</b>頁面。", ["時才逐格繪製", "時才繪製，每秒約 20 次"]],
    "cs": ["Ve stejné nabídce jsou tři velikosti ikon a klepnutí do volného místa nad ikonami otevře nebo zavře strom složek.", "V Nastavení v části <b>Vzhled hlavního panelu</b> zvolíte velikost těchto náhledů, nebo je vypnete.", "Nabídka zvonku otevírá také stránku <b>Nerušit</b> systému Windows.", ["vykreslovaný snímek po snímku jen", "vykreslovaný asi 20krát za sekundu, a to jen"]],
    "ja": ["同じメニューでアイコンの大きさを 3 段階から選べます。アイコンの上の空いている場所をクリックすると、フォルダーツリーが開閉します。", "設定の<b>タスク バーの外観</b>で、このプレビューの大きさを選んだり、オフにしたりできます。", "ベルのメニューからは、Windows の<b>応答不可</b>のページも開けます。", ["フレームごとに描くのは", "1 秒に約 20 回描くのは"]],
    "bn": ["একই মেনুতে আইকনের তিনটি আকার আছে, আর আইকনগুলির উপরের খালি জায়গায় ক্লিক করলে ফোল্ডার ট্রি খোলে বা বন্ধ হয়।", "সেটিংসের <b>টাস্কবারের চেহারা</b> অংশে এই প্রিভিউগুলির আকার বেছে নিতে বা সেগুলি বন্ধ করতে পারেন।", "ঘণ্টার মেনু থেকে Windows-এর <b>বিরক্ত করবেন না</b> পৃষ্ঠাও খোলা যায়।", ["ফ্রেম ধরে আঁকা হয় শুধু", "সেকেন্ডে প্রায় ২০ বার আঁকা হয়, শুধু"]],
    "it": ["Lo stesso menu ha tre dimensioni delle icone, e un clic nello spazio libero sopra le icone apre o chiude l'albero delle cartelle.", "Nelle Impostazioni, in <b>Aspetto della barra</b>, scegli la dimensione di queste anteprime o le disattivi.", "Il menu della campanella apre anche la pagina <b>Non disturbare</b> di Windows.", ["disegnato fotogramma per fotogramma solo", "disegnato circa 20 volte al secondo e solo"]],
    "ru": ["В том же меню есть три размера значков, а щелчок по свободному месту над значками открывает или закрывает дерево папок.", "В настройках, в разделе <b>Вид панели задач</b>, можно выбрать размер этих миниатюр или отключить их.", "Меню колокольчика также открывает страницу Windows <b>Не беспокоить</b>.", ["рисуясь покадрово только", "рисуясь около 20 раз в секунду и только"]],
    "kk": ["Сол мәзірде белгішелердің үш өлшемі бар, ал белгішелердің үстіндегі бос жерді басу қалталар ағашын ашады немесе жабады.", "Параметрлердегі <b>Тақтаның көрінісі</b> бөлімінде осы алдын ала қараулардың өлшемін таңдайсыз немесе оларды өшіресіз.", "Қоңырау мәзірі Windows жүйесінің <b>Мазаламау</b> бетін де ашады.", ["ғана кадр сайын сызылады", "ғана секундына шамамен 20 рет сызылады"]],
    "uk": ["У тому самому меню є три розміри піктограм, а клацання вільного місця над піктограмами відкриває або закриває дерево папок.", "У налаштуваннях, у розділі <b>Вигляд панелі завдань</b>, можна вибрати розмір цих мініатюр або вимкнути їх.", "Меню дзвіночка також відкриває сторінку Windows <b>Не турбувати</b>.", ["малюючись покадрово лише", "малюючись близько 20 разів на секунду й лише"]],
    "nb": ["Den samme menyen har tre ikonstørrelser, og et klikk i det ledige området over ikonene åpner eller lukker mappetreet.", "I Innstillinger, under <b>Oppgavelinjens utseende</b>, velger du hvor store disse forhåndsvisningene er, eller slår dem av.", "Menyen til bjellen åpner også Windows-siden <b>Ikke forstyrr</b>.", ["tegnet bilde for bilde bare", "tegnet omtrent 20 ganger i sekundet og bare"]],
    "pt": ["O mesmo menu tem três tamanhos de ícones, e um clique no espaço livre acima dos ícones abre ou fecha a árvore de pastas.", "Nas Configurações, em <b>Aparência da barra</b>, você escolhe o tamanho dessas visualizações ou as desativa.", "O menu do sino também abre a página <b>Não perturbe</b> do Windows.", ["desenhado quadro a quadro só", "desenhado cerca de 20 vezes por segundo e só"]],
    "sv": ["I samma meny finns tre ikonstorlekar, och ett klick i det lediga utrymmet ovanför ikonerna öppnar eller stänger mappträdet.", "I Inställningar, under <b>Aktivitetsfältets utseende</b>, väljer du hur stora de här förhandsvisningarna är eller stänger av dem.", "Klockans meny öppnar också Windows-sidan <b>Stör ej</b>.", ["ritat per bildruta bara", "ritat ungefär 20 gånger i sekunden och bara"]],
    "ko": ["같은 메뉴에서 아이콘 크기를 세 가지 중에서 고를 수 있고, 아이콘 위의 빈 곳을 클릭하면 폴더 트리가 열리거나 닫힙니다.", "설정의 <b>작업 표시줄 모양</b>에서 이 미리 보기의 크기를 고르거나 끌 수 있습니다.", "종 아이콘의 메뉴에서 Windows의 <b>방해 금지</b> 페이지도 열 수 있습니다.", ["동안에만 프레임마다 그려집니다", "동안에만 1초에 약 20번 그려집니다"]],
    "ar": ["وفي القائمة نفسها ثلاثة أحجام للأيقونات، والنقر في المساحة الفارغة فوق الأيقونات يفتح شجرة المجلدات أو يغلقها.", "ومن الإعدادات، ضمن <b>مظهر شريط المهام</b>، تختار حجم هذه المعاينات أو توقفها.", "وتفتح قائمة الجرس أيضًا صفحة <b>عدم الإزعاج</b> في Windows.", ["ويُرسم في كل إطار فقط", "ويُرسم نحو 20 مرة في الثانية فقط"]],
    "he": ["באותו תפריט יש שלושה גדלים של סמלים, ולחיצה בשטח הפנוי מעל הסמלים פותחת או סוגרת את עץ התיקיות.", "בהגדרות, תחת <b>מראה שורת המשימות</b>, בוחרים את גודל התצוגות המקדימות האלה או מכבים אותן.", "התפריט של הפעמון פותח גם את הדף <b>נא לא להפריע</b> של Windows.", ["מצויר בכל פריים רק", "מצויר כ-20 פעמים בשנייה ורק"]],
    "fa": ["همان منو سه اندازه برای نمادها دارد، و کلیک روی فضای خالی بالای نمادها درخت پوشه‌ها را باز یا بسته می‌کند.", "در تنظیمات، زیر <b>ظاهر نوار وظیفه</b>، اندازهٔ این پیش‌نمایش‌ها را انتخاب می‌کنید یا آن‌ها را خاموش می‌کنید.", "منوی زنگ صفحهٔ <b>مزاحم نشوید</b> ویندوز را هم باز می‌کند.", ["در هر فریم کشیده می‌شود", "حدود ۲۰ بار در ثانیه کشیده می‌شود"]],
    "ur": ["اسی مینو میں آئیکنز کے تین سائز ہیں، اور آئیکنز کے اوپر خالی جگہ پر کلک کرنے سے فولڈر ٹری کھلتا یا بند ہوتا ہے۔", "سیٹنگز میں <b>ٹاسک بار کی شکل</b> کے تحت آپ ان پیش مناظر کا سائز چنتے ہیں یا انہیں بند کرتے ہیں۔", "گھنٹی کا مینو Windows کا <b>پریشان نہ کریں</b> صفحہ بھی کھولتا ہے۔", ["فریم بہ فریم صرف تب بنتا ہے", "سیکنڈ میں تقریباً 20 بار صرف تب بنتا ہے"]],
    "hi": ["उसी मेनू में आइकन के तीन आकार हैं, और आइकनों के ऊपर की ख़ाली जगह पर क्लिक करने से फ़ोल्डर ट्री खुलता या बंद होता है।", "सेटिंग में <b>टास्कबार का रूप</b> के नीचे आप इन पूर्वावलोकनों का आकार चुनते हैं या उन्हें बंद करते हैं।", "घंटी का मेनू Windows का <b>परेशान न करें</b> पेज भी खोलता है।", ["प्रति फ़्रेम तभी बनाया जाता है", "सेकंड में लगभग 20 बार तभी बनाया जाता है"]],
    "id": ["Menu yang sama punya tiga ukuran ikon, dan klik di ruang kosong di atas ikon membuka atau menutup pohon folder.", "Di Pengaturan, pada <b>Tampilan bilah tugas</b>, Anda memilih ukuran pratinjau ini atau mematikannya.", "Menu lonceng juga membuka halaman <b>Jangan ganggu</b> milik Windows.", ["digambar per bingkai hanya", "digambar sekitar 20 kali per detik dan hanya"]],
    "nl": ["Hetzelfde menu heeft drie pictogramgroottes, en een klik in de vrije ruimte boven de pictogrammen opent of sluit de mappenstructuur.", "In Instellingen kies je onder <b>Uiterlijk taakbalk</b> hoe groot deze voorbeelden zijn, of zet je ze uit.", "Het menu van de bel opent ook de Windows-pagina <b>Niet storen</b>.", ["per frame getekend en alleen", "ongeveer 20 keer per seconde getekend en alleen"]],
    "th": ["เมนูเดียวกันมีขนาดไอคอนให้เลือกสามขนาด และการคลิกที่ว่างเหนือไอคอนจะเปิดหรือปิดแผนผังโฟลเดอร์", "ในการตั้งค่า ใต้ <b>รูปลักษณ์แถบงาน</b> คุณเลือกขนาดของตัวอย่างเหล่านี้หรือปิดได้", "เมนูของกระดิ่งเปิดหน้า <b>ห้ามรบกวน</b> ของ Windows ได้ด้วย", ["วาดทีละเฟรมเฉพาะ", "วาดประมาณ 20 ครั้งต่อวินาทีเฉพาะ"]]
  };
  // The storage card on the front page also says that the file list can show folder sizes.
  var listed = {
    "sl": "Tudi seznam datotek lahko pokaže velikost vsake mape.",
    "vi": "Danh sách tệp cũng có thể hiện kích thước của từng thư mục.",
    "hu": "A fájllista is meg tudja mutatni az egyes mappák méretét.",
    "pl": "Lista plików też może pokazywać rozmiar każdego folderu.",
    "es": "La lista de archivos también puede mostrar el tamaño de cada carpeta.",
    "de": "Auch die Dateiliste kann die Größe jedes Ordners anzeigen.",
    "fr": "La liste des fichiers peut aussi afficher la taille de chaque dossier.",
    "tr": "Dosya listesi de her klasörün boyutunu gösterebilir.",
    "zh-cn": "文件列表也能显示每个文件夹的大小。",
    "zh": "檔案清單也能顯示每個資料夾的大小。",
    "cs": "Velikost každé složky může ukázat i seznam souborů.",
    "ja": "ファイル一覧にも各フォルダーのサイズを表示できます。",
    "bn": "ফাইলের তালিকাতেও প্রতিটি ফোল্ডারের আকার দেখানো যায়।",
    "it": "Anche l'elenco dei file può mostrare la dimensione di ogni cartella.",
    "ru": "Список файлов тоже может показывать размер каждой папки.",
    "kk": "Файлдар тізімі де әр қалтаның өлшемін көрсете алады.",
    "uk": "Список файлів теж може показувати розмір кожної папки.",
    "nb": "Fillisten kan også vise størrelsen på hver mappe.",
    "pt": "A lista de arquivos também pode mostrar o tamanho de cada pasta.",
    "sv": "Fillistan kan också visa storleken på varje mapp.",
    "ko": "파일 목록에도 각 폴더의 크기를 표시할 수 있습니다.",
    "ar": "ويمكن لقائمة الملفات أيضًا أن تعرض حجم كل مجلد.",
    "he": "גם רשימת הקבצים יכולה להציג את הגודל של כל תיקייה.",
    "fa": "فهرست فایل‌ها هم می‌تواند اندازهٔ هر پوشه را نشان دهد.",
    "ur": "فائلوں کی فہرست بھی ہر فولڈر کا سائز دکھا سکتی ہے۔",
    "hi": "फ़ाइलों की सूची भी हर फ़ोल्डर का आकार दिखा सकती है।",
    "id": "Daftar file juga bisa menampilkan ukuran setiap folder.",
    "nl": "Ook de bestandslijst kan de grootte van elke map tonen.",
    "th": "รายการไฟล์ก็แสดงขนาดของแต่ละโฟลเดอร์ได้เช่นกัน"
  };
  for (var card in listed) if (I18N[card]) apply(I18N[card], 'f_storage_d', [['+', listed[card]]]);
  function apply(dict, key, change) {
    if (typeof dict[key] !== 'string') return;
    if (typeof change === 'string') { dict[key] = change; return; }
    change.forEach(function (pair) {
      dict[key] = pair[0] === '+' ? dict[key] + (/。$/.test(dict[key]) ? '' : ' ') + pair[1] : dict[key].split(pair[0]).join(pair[1]);
    });
  }
  for (var site in sizes) if (I18N[site]) apply(I18N[site], 'hx_019', [['+', sizes[site]]]);
  for (var tongue in guide) if (I18N[tongue]) {
    var said = I18N[tongue], more = guide[tongue], close = /^(zh|zh-cn|ja)$/.test(tongue) ? '' : ' ';
    apply(said, 'hx_183', [['+', more[0]]]);
    apply(said, 'hx_149', [['+', more[2]]]);
    apply(said, 't_admin_p2b', [more[3]]);
    // The first sentence ends with the live preview, so its size comes right after that. Thai has no full stop.
    if (typeof said.hx_144 === 'string') said.hx_144 = said.hx_144.replace(tongue === 'th' ? /ตัวอย่างสด/ : /[.。।۔]/, function (end) { return end + close + more[1]; });
  }
  // Where the tabs sit has no keys any more. Each is what goes: the words before the first key, between
  // the two and after them, and what stands there now if that isn't nothing.
  var unkeyed = {
    "sl": [" ali pritisnite ", " ali ", ""],
    "vi": [", hoặc nhấn ", " hay ", ""],
    "hu": [", vagy nyomja meg az ", " vagy az ", " billentyűkombinációt"],
    "pl": [", albo naciśnij ", " lub ", ""],
    "es": [", o pulsa ", " o ", ""],
    "de": [", oder drücke ", " bzw. ", ""],
    "fr": [", ou appuyez sur ", " ou ", ""],
    "tr": [" ya da ", " veya ", " tuşlarına basın"],
    "zh-cn": ["，也可以按 ", " 或 ", ""],
    "zh": ["，也可以按 ", " 或 ", ""],
    "cs": [", nebo stiskněte ", " či ", ""],
    "ja": ["選ぶか、", " または ", " を押してください", "選んでください"],
    "bn": [", অথবা ", " বা ", " চাপুন"],
    "it": [", oppure premi ", " o ", ""],
    "ru": [", или нажмите ", " либо ", ""],
    "kk": [" немесе ", " не ", " басыңыз"],
    "uk": [", або натисніть ", " чи ", ""],
    "nb": [", eller trykk ", " eller ", ""],
    "pt": [", ou pressione ", " ou ", ""],
    "sv": [", eller tryck på ", " eller ", ""],
    "ko": ["고르거나 ", " 또는 ", "을 누르세요", "고르세요"],
    "ar": ["، أو اضغط ", " أو ", ""],
    "he": [", או לוחצים ", " או ", ""],
    "fa": ["، یا ", " یا ", " را بزنید"],
    "ur": ["، یا ", " یا ", " دبائیں"],
    "hi": [", या ", " या ", " दबाएँ"],
    "id": [", atau tekan ", " atau ", ""],
    "nl": [", of druk op ", " of ", ""],
    "th": [" หรือกด ", " หรือ ", ""]
  };
  for (var place in unkeyed) if (I18N[place]) {
    var part = unkeyed[place];
    apply(I18N[place], 'hx_135', [[part[0] + '<b>Alt+Shift+Up</b>' + part[1] + '<b>Alt+Shift+Down</b>' + part[2], part[3] || '']]);
  }
  if (I18N.fa) apply(I18N.fa, 't_admin_p2b', [["پیوستهمی‌لغزد", "پیوسته می‌لغزد"]]);
  // The words first: some of them name a whole sentence with its old key in it.
  for (var lang in words) {
    var dict = I18N[lang];
    if (!dict) continue;
    for (var key in words[lang]) apply(dict, key, words[lang][key]);
    for (var shared in same) apply(dict, shared, same[shared]);
    // The undo keys go in brackets at the end of the first sentence.
    if (typeof dict.hx_154 === 'string') dict.hx_154 = dict.hx_154.replace(/[.。।۔]/, function (stop) { return ' (<b>Ctrl+Z</b> / <b>Ctrl+Y</b>)' + stop; });
  }
})();
