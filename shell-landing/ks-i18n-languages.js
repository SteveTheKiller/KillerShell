/* KillerShell site translations: thirty languages, with Dutch and Thai at the end of the list.
   Each language: the end of the list before and after, then the number's [old words, new words] pairs.
   Applied to the four texts that count the languages. Loaded after the other translation files that set them. */
(function () {
  var keys = ['f_lang_t', 'f_lang_d', 'h_look_p4', 't_themes_p3'];
  var words = {
    "ar": ["والهندية والإندونيسية", "والهندية والإندونيسية والهولندية والتايلاندية", ["ثمانٍ وعشرون", "ثلاثون"], ["ثماني وعشرون", "ثلاثون"], ["ثماني وعشرين", "ثلاثين"]],
    "bn": ["হিন্দি এবং ইন্দোনেশীয়", "হিন্দি, ইন্দোনেশীয়, ডাচ এবং থাই", ["আটাশটি", "ত্রিশটি"], ["হিন্দি আর ইন্দোনেশীয়", "হিন্দি, ইন্দোনেশীয়, ডাচ আর থাই"]],
    "cs": ["hindština a indonéština", "hindština, indonéština, nizozemština a thajština", ["Osmadvacet ", "Třicet "], ["osmadvaceti", "třiceti"]],
    "de": ["Hindi und Indonesisch", "Hindi, Indonesisch, Niederländisch und Thailändisch", ["Achtundzwanzig", "Dreißig"], ["achtundzwanzig", "dreißig"]],
    "es": ["hindi e indonesio", "hindi, indonesio, neerlandés y tailandés", ["Veintiocho", "Treinta"], ["veintiocho", "treinta"]],
    "fa": ["هندی و اندونزیایی", "هندی، اندونزیایی، هلندی و تایلندی", ["بیست و هشت", "سی"]],
    "fr": ["hindi et indonésien", "hindi, indonésien, néerlandais et thaï", ["Vingt-huit", "Trente"], ["vingt-huit", "trente"]],
    "he": ["הינדי ואינדונזית", "הינדי, אינדונזית, הולנדית ותאית", ["עשרים ושמונה", "שלושים"]],
    "hi": ["हिंदी और इंडोनेशियाई", "हिंदी, इंडोनेशियाई, डच और थाई", ["अट्ठाईस", "तीस"]],
    "hu": ["hindi és indonéz", "hindi, indonéz, holland és thai", ["Huszonnyolc", "Harminc"], ["huszonnyolc", "harminc"]],
    "id": ["Hindi, dan Indonesia", "Hindi, Indonesia, Belanda, dan Thai", ["Dua puluh delapan", "Tiga puluh"], ["dua puluh delapan", "tiga puluh"]],
    "it": ["hindi e indonesiano", "hindi, indonesiano, olandese e thailandese", ["Ventotto", "Trenta"], ["ventotto", "trenta"]],
    "ja": ["インドネシア語", "インドネシア語、オランダ語、タイ語", ["28 言語", "30 言語"]],
    "kk": ["хинди және индонезия", "хинди, индонезия, нидерланд және тай", ["Жиырма сегіз", "Отыз"], ["жиырма сегіз", "отыз"]],
    "ko": ["인도네시아어", "인도네시아어, 네덜란드어, 태국어", ["28개", "30개"]],
    "nb": ["hindi og indonesisk", "hindi, indonesisk, nederlandsk og thai", ["Tjueåtte", "Tretti"], ["tjueåtte", "tretti"]],
    "pl": ["hindi oraz indonezyjski", "hindi, indonezyjski, niderlandzki oraz tajski", ["Dwadzieścia osiem", "Trzydzieści"], ["28 języków", "30 języków"]],
    "pt": ["híndi e indonésio", "híndi, indonésio, holandês e tailandês", ["Vinte e oito", "Trinta"], ["vinte e oito", "trinta"]],
    "ru": ["хинди и индонезийский", "хинди, индонезийский, нидерландский и тайский", ["Двадцать восемь", "Тридцать"], ["двадцать восемь", "тридцать"]],
    "sl": ["hindijščino in indonezijščino", "hindijščino, indonezijščino, nizozemščino in tajščino", ["Osemindvajset", "Trideset"], ["osemindvajset", "trideset"]],
    "sv": ["hindi och indonesiska", "hindi, indonesiska, nederländska och thailändska", ["Tjugoåtta", "Trettio"], ["tjugoåtta", "trettio"]],
    "tr": ["Hintçe ve Endonezce", "Hintçe, Endonezce, Felemenkçe ve Tayca", ["Yirmi sekiz", "Otuz"], ["yirmi sekiz", "otuz"]],
    "uk": ["гінді та індонезійська", "гінді, індонезійська, нідерландська та тайська", ["Двадцять вісім", "Тридцять"], ["двадцятьма вісьмома", "тридцятьма"]],
    "ur": ["ہندی اور انڈونیشین", "ہندی، انڈونیشین، ڈچ اور تھائی", ["اٹھائیس", "تیس"]],
    "vi": ["tiếng Hindi và tiếng Indonesia", "tiếng Hindi, tiếng Indonesia, tiếng Hà Lan và tiếng Thái", ["Hai mươi tám", "Ba mươi"], ["hai mươi tám", "ba mươi"], ["Hindi và Indonesia", "Hindi, Indonesia, Hà Lan và Thái"]],
    "zh-cn": ["印地语和印度尼西亚语", "印地语、印度尼西亚语、荷兰语和泰语", ["二十八", "三十"]],
    "zh": ["印地語與印尼語", "印地語、印尼語、荷蘭語與泰語", ["二十八", "三十"]]
  };
  for (var lang in words) {
    var dict = I18N[lang];
    if (!dict) continue;
    var pairs = [words[lang].slice(0, 2)].concat(words[lang].slice(2));
    keys.forEach(function (key) {
      if (typeof dict[key] !== 'string') return;
      pairs.forEach(function (pair) { dict[key] = dict[key].split(pair[0]).join(pair[1]); });
    });
  }
})();
