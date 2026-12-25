/* KillerShell site translations: the guide's sentences about the icons of files, the 98SE set and the two settings for them.
   Loaded after the other translation files, because it changes texts they set.
   A text's key, then the old words and the new ones. */
(function () {
  var places = {
    "de": {
      hx_173: ["<b>Symbolfarbe</b> in den Einstellungen gibt den Symbolen der Ordner und der Dateien, die KillerShell öffnet, eine von acht Farben außer Schwarz.", "<b>Symbolfarbe</b> in den Einstellungen gibt den Symbolen von Ordnern, Dateien und Papierkorb eine von acht Farben außer Schwarz. Ist <b>Killer-Symbole</b> direkt darüber ausgeschaltet, erscheinen stattdessen die Symbole von Windows."],
      hx_116: ["Die Dateien, die KillerShell öffnet, haben ein Symbol für ihre Art: Text, Markdown, Konfiguration, Tabellen und Skripte.", "31 Arten von Dateien haben ein eigenes Symbol, egal welches Programm sie öffnet, etwa Text, Tabellen, Skripte, PDFs, Bilder, Musik, Videos und Archive."],
      hx_117: ["Diese Grafiken stammen aus Chicago95, mit Nächster-Nachbar-Skalierung vergrößert, damit die Pixel Pixel bleiben, und jedes Symbol", "Die meisten Grafiken stammen aus Chicago95, die übrigen sind passend dazu gezeichnet. Für jede Größe gibt es eine eigene Zeichnung, damit die Pixel bei jeder Windows-Skalierung scharf bleiben, und jedes Symbol"]
    },
    "es": {
      hx_173: ["da a los iconos de las carpetas y de los archivos que abre KillerShell uno de ocho colores además del negro.", "da a los iconos de las carpetas, los archivos y la Papelera de reciclaje uno de ocho colores además del negro. Con <b>Iconos Killer</b>, justo encima, desactivado, se ven los de Windows."],
      hx_116: ["Los archivos que abre KillerShell tienen un icono según su tipo: texto, Markdown, configuración, tablas y scripts.", "31 tipos de archivo tienen un icono propio, sea cual sea el programa que los abra, como texto, tablas, scripts, PDF, imágenes, música, vídeos y archivos comprimidos."],
      hx_117: ["Ese arte es Chicago95, ampliado con vecino más cercano para que los píxeles sigan siendo píxeles, y cada icono tiene", "La mayor parte de ese arte es Chicago95 y el resto está dibujado a juego, con un dibujo para cada tamaño, así los píxeles se ven nítidos con cualquier escala de Windows. Cada icono tiene"]
    },
    "fr": {
      hx_173: ["donne aux icônes des dossiers et des fichiers qu'ouvre KillerShell l'une de huit couleurs en plus du noir.", "donne aux icônes des dossiers, des fichiers et de la Corbeille l'une de huit couleurs en plus du noir. Quand <b>Icônes Killer</b>, juste au-dessus, est désactivé, ce sont celles de Windows qui s'affichent."],
      hx_116: ["Les fichiers que KillerShell ouvre ont une icône propre à leur type : texte, Markdown, configuration, tableaux et scripts.", "31 types de fichiers ont une icône à eux, quel que soit le programme qui les ouvre, par exemple le texte, les tableaux, les scripts, les PDF, les images, la musique, les vidéos et les archives."],
      hx_117: ["Ces dessins viennent de Chicago95, agrandis au plus proche voisin pour que les pixels restent des pixels, et chaque icône", "La plupart de ces dessins viennent de Chicago95 et les autres sont dans le même style, avec un dessin pour chaque taille, pour que les pixels restent nets quelle que soit la mise à l'échelle de Windows. Chaque icône"]
    },
    "it": {
      hx_173: ["dà alle icone delle cartelle e dei file che KillerShell apre uno di otto colori oltre al nero.", "dà alle icone delle cartelle, dei file e del Cestino uno di otto colori oltre al nero. Con <b>Icone Killer</b>, subito sopra, disattivato, si vedono quelle di Windows."],
      hx_116: ["I file che KillerShell apre hanno un'icona in base al tipo: testo, Markdown, configurazione, tabelle e script.", "31 tipi di file hanno un'icona propria, qualunque programma li apra, come testo, tabelle, script, PDF, immagini, musica, video e archivi."],
      hx_117: ["Quella grafica è Chicago95, ingrandita con nearest-neighbor così i pixel restano pixel, e ogni icona", "La maggior parte di quella grafica è Chicago95 e il resto è disegnato nello stesso stile, con un disegno per ogni dimensione, così i pixel restano nitidi con qualsiasi ridimensionamento di Windows. Ogni icona"]
    },
    "pt": {
      hx_173: ["dá aos ícones das pastas e dos arquivos que o KillerShell abre uma de oito cores além do preto.", "dá aos ícones das pastas, dos arquivos e da Lixeira uma de oito cores além do preto. Com <b>Ícones Killer</b>, logo acima, desativado, aparecem os do Windows."],
      hx_116: ["Os arquivos que o KillerShell abre têm um ícone conforme o tipo: texto, Markdown, configuração, tabelas e scripts.", "31 tipos de arquivo têm um ícone próprio, seja qual for o programa que os abre, como texto, tabelas, scripts, PDFs, imagens, música, vídeos e arquivos compactados."],
      hx_117: ["Essa arte é o Chicago95, ampliada com vizinho mais próximo para que os pixels continuem sendo pixels, e cada ícone", "A maior parte dessa arte é o Chicago95 e o resto foi desenhado no mesmo estilo, com um desenho para cada tamanho, para que os pixels fiquem nítidos em qualquer escala do Windows. Cada ícone"]
    },
    "sv": {
      hx_173: ["ger ikonerna för mappar och för filerna som KillerShell öppnar en av åtta färger förutom svart.", "ger ikonerna för mappar, filer och Papperskorgen en av åtta färger förutom svart. När <b>Killer-ikoner</b> precis ovanför är avstängt visas ikonerna från Windows i stället."],
      hx_116: ["Filerna som KillerShell öppnar har en ikon efter sin typ: text, Markdown, inställningar, tabeller och skript.", "31 sorters filer har en egen ikon, vilket program som än öppnar dem, till exempel text, tabeller, skript, PDF-filer, bilder, musik, videor och arkiv."],
      hx_117: ["Den grafiken kommer från Chicago95, uppskalad med närmaste granne så att pixlarna förblir pixlar, och varje ikon", "Det mesta av grafiken kommer från Chicago95 och resten är tecknad i samma stil, med en teckning för varje storlek, så att pixlarna är skarpa i alla skalningar i Windows. Varje ikon"]
    },
    "nb": {
      hx_173: ["gir ikonene til mapper og til filene KillerShell åpner, en av åtte farger i tillegg til svart.", "gir ikonene til mapper, filer og Papirkurv en av åtte farger i tillegg til svart. Når <b>Killer-ikoner</b> rett over er slått av, vises ikonene fra Windows i stedet."],
      hx_116: ["Filene KillerShell åpner, har et ikon etter typen: tekst, Markdown, konfigurasjon, tabeller og skript.", "31 typer filer har sitt eget ikon, uansett hvilket program som åpner dem, for eksempel tekst, tabeller, skript, PDF-er, bilder, musikk, videoer og arkiver."],
      hx_117: ["Den grafikken er Chicago95, oppskalert med nærmeste nabo så pikslene forblir piksler, og hvert ikon", "Det meste av grafikken er Chicago95, og resten er tegnet i samme stil, med én tegning for hver størrelse, så pikslene er skarpe ved enhver skalering i Windows. Hvert ikon"]
    },
    "pl": {
      hx_173: ["nadaje ikonom folderów i plików otwieranych przez KillerShell jeden z ośmiu kolorów poza czarnym.", "nadaje ikonom folderów, plików i Kosza jeden z ośmiu kolorów poza czarnym. Gdy <b>Ikony Killer</b> tuż nad nim są wyłączone, widać ikony systemu Windows."],
      hx_116: ["Pliki otwierane przez KillerShell mają ikonę zależną od rodzaju: tekst, Markdown, ustawienia, tabele i skrypty.", "31 rodzajów plików ma własną ikonę, niezależnie od programu, który je otwiera, na przykład tekst, tabele, skrypty, pliki PDF, obrazy, muzyka, filmy i archiwa."],
      hx_117: ["Rysunki pochodzą z Chicago95, powiększone metodą najbliższego sąsiada, aby piksele zostały pikselami, a każda ikona", "Większość rysunków pochodzi z Chicago95, a reszta jest narysowana w tym samym stylu, z osobnym rysunkiem dla każdego rozmiaru, więc piksele są ostre przy każdym skalowaniu Windows. Każda ikona"]
    },
    "cs": {
      hx_173: ["dá ikonám složek a souborů, které KillerShell otevírá, jednu z osmi barev kromě černé.", "dá ikonám složek, souborů a Koše jednu z osmi barev kromě černé. Když jsou <b>Ikony Killer</b> hned nad ní vypnuté, zobrazují se ikony systému Windows."],
      hx_116: ["Soubory, které KillerShell otevírá, mají ikonu podle svého druhu: text, Markdown, nastavení, tabulky a skripty.", "31 druhů souborů má vlastní ikonu, ať je otevírá kterýkoli program, například text, tabulky, skripty, PDF, obrázky, hudba, videa a archivy."],
      hx_117: ["Kresby pocházejí z Chicago95, zvětšené metodou nejbližšího souseda, aby pixely zůstaly pixely, a každá ikona", "Většina kreseb pochází z Chicago95 a zbytek je nakreslený ve stejném stylu, s vlastní kresbou pro každou velikost, takže pixely zůstávají ostré při každém měřítku Windows. Každá ikona"]
    },
    "sl": {
      hx_173: ["da ikonam map in datotek, ki jih odpira KillerShell, eno od osmih barv poleg črne.", "da ikonam map, datotek in Koša eno od osmih barv poleg črne. Ko so <b>Ikone Killer</b> tik nad njo izklopljene, se prikazujejo ikone sistema Windows."],
      hx_116: ["Datoteke, ki jih KillerShell odpira, imajo ikono glede na vrsto: besedilo, Markdown, nastavitve, tabele in skripti.", "31 vrst datotek ima svojo ikono, ne glede na to, kateri program jih odpira, na primer besedilo, tabele, skripti, datoteke PDF, slike, glasba, videoposnetki in arhivi."],
      hx_117: ["Uporabljena je zbirka Chicago95, povečana z najbližjim sosedom, da pike ostanejo ostre.", "Večina ikon je iz zbirke Chicago95, druge so narisane v istem slogu, za vsako velikost pa je svoja risba, zato so pike ostre pri vsaki povečavi sistema Windows."]
    },
    "hu": {
      hx_173: ["a mappák és a KillerShell által megnyitott fájlok ikonjainak a feketén kívül nyolc szín egyikét adja.", "a mappák, a fájlok és a Lomtár ikonjainak a feketén kívül nyolc szín egyikét adja. Ha a közvetlenül fölötte lévő <b>Killer-ikonok</b> ki van kapcsolva, a Windows saját ikonjai látszanak."],
      hx_116: ["A KillerShell által megnyitott fájloknak a típusuk szerinti ikonjuk van: szöveg, Markdown, beállítások, táblázatok és szkriptek.", "31 fájlfajtának van saját ikonja, bármelyik program nyitja is meg, például a szövegnek, a táblázatoknak, a szkripteknek, a PDF-eknek, a képeknek, a zenének, a videóknak és az archívumoknak."],
      hx_117: ["Ezek a rajzok a Chicago95-ből származnak, legközelebbi szomszéd módszerrel nagyítva, hogy a pixelek pixelek maradjanak, és minden ikon", "A rajzok többsége a Chicago95-ből származik, a többi ugyanebben a stílusban készült, minden mérethez külön rajzzal, így a pixelek a Windows minden méretezésénél élesek. Minden ikon"]
    },
    "tr": {
      hx_173: ["klasörlerin ve KillerShell'in açtığı dosyaların simgelerine siyah dışında sekiz renkten birini verir.", "klasörlerin, dosyaların ve Geri Dönüşüm Kutusu'nun simgelerine siyah dışında sekiz renkten birini verir. Hemen üstündeki <b>Killer simgeleri</b> kapalıyken Windows'un kendi simgeleri görünür."],
      hx_116: ["KillerShell'in açtığı dosyaların da türüne göre bir simgesi vardır: metin, Markdown, ayarlar, tablolar ve betikler.", "31 tür dosyanın, hangi program açarsa açsın, kendi simgesi vardır: örneğin metin, tablolar, betikler, PDF'ler, resimler, müzik, videolar ve arşivler."],
      hx_117: ["Bu çizimler Chicago95'ten gelir, pikseller piksel kalsın diye en yakın komşu yöntemiyle büyütülmüştür ve her simge", "Bu çizimlerin çoğu Chicago95'ten gelir, kalanı aynı tarzda çizilmiştir ve her boyut için ayrı bir çizim vardır, böylece pikseller her Windows ölçeklemesinde keskin kalır. Her simge"]
    },
    "vi": {
      hx_173: ["cho biểu tượng của thư mục và của các tệp mà KillerShell mở một trong tám màu ngoài màu đen.", "cho biểu tượng của thư mục, tệp và Thùng rác một trong tám màu ngoài màu đen. Khi tắt <b>Biểu tượng Killer</b> ngay phía trên, biểu tượng của Windows sẽ hiện ra thay thế."],
      hx_116: ["Các tệp mà nó mở có biểu tượng theo loại: văn bản, Markdown, tệp cài đặt, bảng và tập lệnh.", "31 loại tệp có biểu tượng riêng, dù chương trình nào mở chúng, chẳng hạn như văn bản, bảng, tập lệnh, PDF, hình ảnh, nhạc, video và tệp nén."],
      hx_117: ["Hình minh họa này đến từ Chicago95, được phóng to bằng phương pháp điểm ảnh lân cận gần nhất để các điểm ảnh vẫn giữ nguyên hình dạng, đồng thời nguồn của mọi biểu tượng", "Phần lớn hình minh họa này đến từ Chicago95, phần còn lại được vẽ theo cùng phong cách, mỗi kích thước có một hình vẽ riêng, nên các điểm ảnh luôn sắc nét ở mọi tỷ lệ của Windows. Nguồn của mọi biểu tượng"]
    },
    "id": {
      hx_173: ["memberi ikon folder dan ikon file yang dibuka KillerShell satu dari delapan warna selain hitam.", "memberi ikon folder, file, dan Recycle Bin satu dari delapan warna selain hitam. Jika <b>Ikon Killer</b> tepat di atasnya dimatikan, ikon Windows yang tampil."],
      hx_116: ["File yang dibukanya punya ikon sesuai jenisnya: teks, Markdown, pengaturan, tabel, dan skrip.", "31 jenis file punya ikon sendiri, program apa pun yang membukanya, misalnya teks, tabel, skrip, PDF, gambar, musik, video, dan arsip."],
      hx_117: ["Seni itu adalah Chicago95, diperbesar dengan nearest-neighbor agar piksel tetap piksel, dan setiap ikon", "Sebagian besar gambarnya berasal dari Chicago95 dan sisanya digambar dengan gaya yang sama, dengan satu gambar untuk setiap ukuran, jadi pikselnya tetap tajam di setiap skala Windows. Setiap ikon"]
    },
    "ru": {
      hx_173: ["даёт значкам папок и файлов, которые открывает KillerShell, один из восьми цветов, кроме чёрного.", "даёт значкам папок, файлов и Корзины один из восьми цветов, кроме чёрного. Если выключить <b>Значки Killer</b> прямо над ним, будут значки Windows."],
      hx_116: ["У файлов, которые открывает KillerShell, есть значок по их типу: текст, Markdown, настройки, таблицы и скрипты.", "У 31 вида файлов есть свой значок, какая бы программа их ни открывала, например у текста, таблиц, скриптов, PDF, изображений, музыки, видео и архивов."],
      hx_117: ["Эта графика - Chicago95, увеличенная методом ближайшего соседа, чтобы пиксели остались пикселями, и каждый значок", "Большая часть этой графики взята из Chicago95, остальное нарисовано в том же стиле, и для каждого размера есть свой рисунок, поэтому пиксели остаются чёткими при любом масштабе Windows. Каждый значок"]
    },
    "uk": {
      hx_173: ["дає піктограмам папок і файлів, які відкриває KillerShell, один із восьми кольорів, окрім чорного.", "дає піктограмам папок, файлів і Кошика один із восьми кольорів, окрім чорного. Якщо вимкнути <b>Значки Killer</b> просто над ним, будуть піктограми Windows."],
      hx_116: ["Файли, які відкриває KillerShell, мають піктограму відповідно до свого типу: текст, Markdown, налаштування, таблиці та скрипти.", "31 вид файлів має власну піктограму, хоч би яка програма їх відкривала, наприклад текст, таблиці, скрипти, PDF, зображення, музика, відео та архіви."],
      hx_117: ["Ця графіка - Chicago95, збільшена методом найближчого сусіда, щоб пікселі лишалися пікселями, і кожна піктограма", "Більшість цієї графіки взято з Chicago95, решту намальовано в тому самому стилі, і для кожного розміру є свій малюнок, тому пікселі лишаються чіткими за будь-якого масштабу Windows. Кожна піктограма"]
    },
    "kk": {
      hx_173: ["қалталардың және KillerShell ашатын файлдардың таңбашаларына қарадан басқа сегіз түстің бірін береді.", "қалталардың, файлдардың және Себеттің таңбашаларына қарадан басқа сегіз түстің бірін береді. Дәл үстіндегі <b>Killer белгішелері</b> өшірулі болса, Windows таңбашалары көрінеді."],
      hx_116: ["KillerShell ашатын файлдардың әр түрінің өз таңбашасы бар: мәтін, Markdown, параметрлер, кестелер және скрипттер.", "Қай бағдарлама ашса да, файлдардың 31 түрінің өз таңбашасы бар, мысалы мәтін, кестелер, скрипттер, PDF, суреттер, музыка, бейнелер және мұрағаттар."],
      hx_117: ["Ол суреттер - Chicago95, ең жақын көрші әдісімен ұлғайтылған, сондықтан пиксельдер пиксель болып қала береді, әрі әр таңбашаның", "Ол суреттердің көбі Chicago95 жинағынан алынған, қалғаны сол стильде салынған, әрі әр өлшемнің өз суреті бар, сондықтан пиксельдер Windows-тың кез келген масштабында анық болып қалады. Әр таңбашаның"]
    },
    "ja": {
      hx_173: ["フォルダーと KillerShell で開くファイルのアイコンに黒のほか 8 色のうち 1 色を付けられます。", "フォルダー、ファイル、ごみ箱のアイコンに黒のほか 8 色のうち 1 色を付けられます。すぐ上の <b>Killer アイコン</b> をオフにすると、Windows のアイコンが表示されます。"],
      hx_116: ["KillerShell で開くファイルには、テキスト、Markdown、設定ファイル、表、スクリプトといった種類ごとのアイコンがあります。", "どのプログラムで開くファイルでも、テキスト、表、スクリプト、PDF、画像、音楽、動画、アーカイブなど 31 種類に専用のアイコンがあります。"],
      hx_117: ["絵柄は Chicago95 のもので、ピクセルがピクセルのまま残るよう最近傍法で拡大しており、各アイコンの出典は", "絵柄の多くは Chicago95 のもので、残りは同じ雰囲気で描いています。サイズごとに 1 枚ずつ描いてあるので、Windows のどの拡大率でもピクセルがくっきり見えます。各アイコンの出典は"]
    },
    "ko": {
      hx_173: ["폴더와 KillerShell이 여는 파일의 아이콘에 검정 외에 여덟 가지 색 중 하나를 줍니다.", "폴더, 파일, 휴지통의 아이콘에 검정 외에 여덟 가지 색 중 하나를 줍니다. 바로 위의 <b>Killer 아이콘</b>을 끄면 Windows 아이콘이 표시됩니다."],
      hx_116: ["KillerShell이 여는 파일에는 텍스트, Markdown, 설정, 표, 스크립트 등 종류별 아이콘이 있습니다.", "어떤 프로그램으로 여는 파일이든 텍스트, 표, 스크립트, PDF, 사진, 음악, 동영상, 압축 파일 등 31가지 종류에 고유한 아이콘이 있습니다."],
      hx_117: ["이 그림은 Chicago95의 것이며, 픽셀이 픽셀로 남도록 최근접 이웃 방식으로 확대했고, 모든 아이콘의", "그림 대부분은 Chicago95의 것이고 나머지는 같은 스타일로 그렸으며, 크기마다 따로 그려서 Windows의 어떤 배율에서도 픽셀이 선명합니다. 모든 아이콘의"]
    },
    "zh-cn": {
      hx_173: ["为文件夹以及 KillerShell 所打开文件的图标提供黑色之外的八种颜色之一。", "为文件夹、文件和回收站的图标提供黑色之外的八种颜色之一。关闭它上方的<b>Killer 图标</b>后，显示的是 Windows 自带的图标。"],
      hx_116: ["它打开的文件按种类各有图标：文本、Markdown、设置、表格和脚本。", "31 种文件有自己的图标，无论用哪个程序打开，例如文本、表格、脚本、PDF、图片、音乐、视频和压缩包。"],
      hx_117: ["这些图形来自 Chicago95，用最近邻方式放大，让像素保持像素，每个图标都", "这些图形大多来自 Chicago95，其余按同样的风格绘制，每种大小各画一张，所以在 Windows 的任何缩放比例下像素都很清晰。每个图标都"]
    },
    "zh": {
      hx_173: ["為資料夾以及 KillerShell 所開啟檔案的圖示提供黑色之外的八種顏色之一。", "為資料夾、檔案和資源回收筒的圖示提供黑色之外的八種顏色之一。關閉它上方的<b>Killer 圖示</b>後，顯示的是 Windows 內建的圖示。"],
      hx_116: ["它開啟的檔案依種類各有圖示：文字、Markdown、設定、表格和指令碼。", "31 種檔案有自己的圖示，無論用哪個程式開啟，例如文字、表格、指令碼、PDF、圖片、音樂、影片和壓縮檔。"],
      hx_117: ["這些圖形來自 Chicago95，用最近鄰方式放大，讓畫素保持畫素，每個圖示都", "這些圖形大多來自 Chicago95，其餘依同樣的風格繪製，每種大小各畫一張，所以在 Windows 的任何縮放比例下畫素都很清晰。每個圖示都"]
    },
    "bn": {
      hx_173: ["ফোল্ডার আর KillerShell যেসব ফাইল খোলে সেগুলোর আইকনকে কালো ছাড়া আটটি রঙের একটি দেয়।", "ফোল্ডার, ফাইল আর রিসাইকেল বিনের আইকনকে কালো ছাড়া আটটি রঙের একটি দেয়। ঠিক ওপরের <b>Killer আইকন</b> বন্ধ থাকলে Windows-এর নিজের আইকন দেখা যায়।"],
      hx_116: ["KillerShell যেসব ফাইল খোলে, ধরন অনুযায়ী সেগুলোর আইকন আছে: টেক্সট, Markdown, সেটিংস, টেবিল ও স্ক্রিপ্ট।", "যে প্রোগ্রামেই খোলা হোক, ৩১ ধরনের ফাইলের নিজস্ব আইকন আছে, যেমন টেক্সট, টেবিল, স্ক্রিপ্ট, PDF, ছবি, গান, ভিডিও ও আর্কাইভ।"],
      hx_117: ["এই নকশাগুলো Chicago95 থেকে নেওয়া, পিক্সেল যাতে পিক্সেলই থাকে সেজন্য নিকটতম প্রতিবেশী পদ্ধতিতে বড় করা, আর প্রতিটি আইকনের", "এই নকশার বেশির ভাগ Chicago95 থেকে নেওয়া, বাকিটা একই ধাঁচে আঁকা, আর প্রতিটি আকারের জন্য আলাদা আঁকা আছে, তাই Windows-এর যেকোনো স্কেলিংয়ে পিক্সেল স্পষ্ট থাকে। প্রতিটি আইকনের"]
    },
    "hi": {
      hx_173: ["फ़ोल्डरों और KillerShell में खुलने वाली फ़ाइलों के आइकन को काले के अलावा आठ रंगों में से एक देता है।", "फ़ोल्डरों, फ़ाइलों और रीसायकल बिन के आइकन को काले के अलावा आठ रंगों में से एक देता है। ठीक ऊपर का <b>Killer आइकन</b> बंद होने पर Windows के अपने आइकन दिखते हैं।"],
      hx_116: ["जो फ़ाइलें यह खोलता है उनके प्रकार के हिसाब से आइकन होता है: टेक्स्ट, Markdown, सेटिंग, तालिकाएँ और स्क्रिप्ट।", "31 तरह की फ़ाइलों का अपना आइकन है, चाहे उन्हें कोई भी प्रोग्राम खोले, जैसे टेक्स्ट, तालिकाएँ, स्क्रिप्ट, PDF, तस्वीरें, संगीत, वीडियो और आर्काइव।"],
      hx_117: ["वह कला Chicago95 है, नियरेस्ट-नेबर से बड़ी की गई ताकि पिक्सेल पिक्सेल ही रहें, और हर आइकन", "उस कला का ज़्यादातर हिस्सा Chicago95 है और बाकी उसी शैली में बनाया गया है, हर आकार के लिए अलग चित्र के साथ, इसलिए Windows की हर स्केलिंग पर पिक्सेल साफ़ दिखते हैं। हर आइकन"]
    },
    "ur": {
      hx_173: ["فولڈرز کے اور KillerShell میں کھلنے والی فائلوں کے آئیکنز کو سیاہ کے علاوہ آٹھ رنگوں میں سے ایک دیتا ہے۔", "فولڈرز، فائلوں اور ریسائیکل بن کے آئیکنز کو سیاہ کے علاوہ آٹھ رنگوں میں سے ایک دیتا ہے۔ اس کے بالکل اوپر <b>Killer آئیکن</b> بند ہو تو Windows کے اپنے آئیکن نظر آتے ہیں۔"],
      hx_116: ["جو فائلیں یہ کھولتا ہے ان کی قسم کے مطابق آئیکن ہوتا ہے: متن، Markdown، ترتیبات، جدولیں اور اسکرپٹس۔", "31 قسم کی فائلوں کا اپنا آئیکن ہے، چاہے انہیں کوئی بھی پروگرام کھولے، جیسے متن، جدولیں، اسکرپٹس، PDF، تصاویر، موسیقی، ویڈیوز اور آرکائیوز۔"],
      hx_117: ["وہ آرٹ Chicago95 ہے، nearest-neighbor سے بڑی کی گئی تاکہ پکسل پکسل ہی رہیں، اور ہر آئیکن", "اس آرٹ کا زیادہ تر حصہ Chicago95 ہے اور باقی اسی انداز میں بنایا گیا ہے، ہر سائز کے لیے الگ ڈرائنگ کے ساتھ، اس لیے Windows کی ہر اسکیلنگ پر پکسل صاف رہتے ہیں۔ ہر آئیکن"]
    },
    "ar": {
      hx_173: ["أيقونات المجلدات والملفات التي يفتحها KillerShell لونًا من ثمانية ألوان غير الأسود.", "أيقونات المجلدات والملفات وسلة المحذوفات لونًا من ثمانية ألوان غير الأسود. وعند إيقاف <b>أيقونات Killer</b> فوقه مباشرة تظهر أيقونات Windows."],
      hx_116: ["وللملفات التي يفتحها أيقونة بحسب نوعها: النصوص وMarkdown والإعدادات والجداول والبرامج النصية.", "وهناك 31 نوعًا من الملفات لكل منها أيقونة خاصة أيًّا كان البرنامج الذي يفتحها، مثل النصوص والجداول والبرامج النصية وملفات PDF والصور والموسيقى والفيديو والأرشيفات."],
      hx_117: ["ذلك الفن من Chicago95، مكبَّر بأقرب جار لتبقى البكسلات بكسلات، وكل أيقونة", "ومعظم ذلك الفن من Chicago95، والباقي مرسوم بالأسلوب نفسه، ولكل حجم رسم خاص به، فتبقى البكسلات واضحة عند أي تكبير في Windows. وكل أيقونة"]
    },
    "he": {
      hx_173: ["נותן לסמלים של תיקיות ושל קבצים ש-KillerShell פותחת אחד משמונה צבעים מלבד שחור.", "נותן לסמלים של תיקיות, קבצים וסל המחזור אחד משמונה צבעים מלבד שחור. כאשר <b>סמלי Killer</b>, ממש מעליו, כבוי, מוצגים במקומם הסמלים של Windows."],
      hx_116: ["לקבצים שהיא פותחת יש סמל לפי הסוג שלהם: טקסט, Markdown, הגדרות, טבלאות וסקריפטים.", "ל-31 סוגי קבצים יש סמל משלהם, לא משנה איזו תוכנה פותחת אותם, למשל טקסט, טבלאות, סקריפטים, PDF, תמונות, מוזיקה, סרטונים וארכיונים."],
      hx_117: ["האמנות הזאת היא Chicago95, מוגדלת בשכן הקרוב ביותר כך שהפיקסלים נשארים פיקסלים, וכל סמל", "רוב האמנות הזאת היא Chicago95 והשאר מצויר באותו סגנון, עם ציור נפרד לכל גודל, כך שהפיקסלים חדים בכל קנה מידה של Windows. כל סמל"]
    },
    "fa": {
      hx_173: ["به نمادهای پوشه‌ها و فایل‌هایی که KillerShell باز می‌کند یکی از هشت رنگ غیر از سیاه را می‌دهد.", "به نمادهای پوشه‌ها، فایل‌ها و سطل بازیافت یکی از هشت رنگ غیر از سیاه را می‌دهد. اگر <b>نمادهای Killer</b> درست بالای آن خاموش باشد، نمادهای خود Windows نشان داده می‌شود."],
      hx_116: ["فایل‌هایی که باز می‌کند بسته به نوعشان نماد دارند: متن، Markdown، تنظیمات، جدول‌ها و اسکریپت‌ها.", "۳۱ نوع فایل نماد خودشان را دارند، هر برنامه‌ای که بازشان کند، مانند متن، جدول‌ها، اسکریپت‌ها، PDF، تصویرها، موسیقی، ویدیوها و بایگانی‌ها."],
      hx_117: ["آن هنر Chicago95 است که با نزدیک‌ترین همسایه بزرگ شده تا پیکسل‌ها پیکسل بمانند، و هر نماد", "بیشتر آن هنر Chicago95 است و بقیه به همان سبک کشیده شده، برای هر اندازه یک طرح جدا، پس پیکسل‌ها در هر مقیاس Windows واضح می‌مانند. هر نماد"]
    }
  };
  Object.keys(places).forEach(function (lang) {
    var dict = I18N[lang];
    if (!dict) return;
    Object.keys(places[lang]).forEach(function (key) {
      if (typeof dict[key] === 'string') dict[key] = dict[key].split(places[lang][key][0]).join(places[lang][key][1]);
    });
  });
})();
