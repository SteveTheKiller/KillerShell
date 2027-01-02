/* KillerShell site - shared chrome behavior (theme, accent, language, easter egg).
   Page-specific behavior (screenshot strip, outline scroll-spy) stays inline per page. */
(function () {
  var root = document.documentElement;
  var chromeEnglish = {"site_ui_theme":"Theme","site_ui_choose_theme":"Choose theme","site_ui_accent":"Accent color","site_ui_close":"Close","site_ui_language":"Language","site_ui_copy":"Copy to clipboard","site_ui_copied":"Copied","site_ui_click":"Click me","site_ui_home":"Home","site_ui_shortcuts":"Shortcut view","site_ui_screenshot":"Screenshot","site_ui_red":"Red","site_ui_orange":"Orange","site_ui_yellow":"Yellow","site_ui_green":"Green","site_ui_teal":"Teal","site_ui_blue":"Blue","site_ui_purple":"Purple","site_ui_magenta":"Magenta","site_ui_expand":"Expand section","site_ui_collapse":"Collapse section","site_ui_family":"Part of","footer_src":"Source on GitHub"};
  chromeEnglish.site_ui_more = 'More';
  chromeEnglish.site_ui_store = 'Get KillerShell from the Microsoft Store';
  chromeEnglish.index_title = 'Free Windows Shell';
  function chromeText(key) {
    var lang = root.getAttribute('lang') || 'en';
    if (lang === 'zh-Hant') lang = 'zh';
    if (lang === 'zh-Hans') lang = 'zh-cn';
    var dict = window.I18N && window.I18N[lang];
    return dict && dict[key] != null ? dict[key] : chromeEnglish[key] || (EN && EN[key]);
  }
  function localizeChrome() {
    var lang = root.getAttribute('lang') || 'en';
    if (lang === 'zh-Hant') lang = 'zh';
    if (lang === 'zh-Hans') lang = 'zh-cn';
    var themeDict = (window.I18N && window.I18N[lang]) || {};
    document.querySelectorAll('.swatch[data-theme]').forEach(function (swatch) {
      if (!swatch.hasAttribute('data-en-theme-title')) swatch.setAttribute('data-en-theme-title', swatch.title);
      var title = themeDict['theme_' + swatch.getAttribute('data-theme')] || swatch.getAttribute('data-en-theme-title');
      swatch.title = title;
      swatch.setAttribute('aria-label', title);
    });
    function label(selector, key, attribute) {
      document.querySelectorAll(selector).forEach(function (element) { element.setAttribute(attribute, chromeText(key)); });
    }
    label('.tb-store', 'site_ui_store', 'title');
    label('.theme-toggle', 'site_ui_theme', 'title');
    label('.theme-toggle', 'site_ui_choose_theme', 'aria-label');
    label('.tgrp', 'site_ui_theme', 'aria-label');
    label('#accentToggle', 'site_ui_accent', 'title');
    label('#accentToggle, #accentPop, .accent-bar', 'site_ui_accent', 'aria-label');
    label('.accent-bar .x', 'site_ui_close', 'aria-label');
    label('#langToggle', 'site_ui_language', 'title');
    label('#langToggle, .lang-switch', 'site_ui_language', 'aria-label');
    label('.tb-home', 'site_ui_home', 'title');
    label('#verEgg', 'site_ui_click', 'title');
    label('.ks-viewtoggle', 'site_ui_shortcuts', 'aria-label');
    label('#lightbox', 'site_ui_screenshot', 'aria-label');
    label('#lightboxClose', 'site_ui_close', 'aria-label');
    label('#lightboxClose', 'site_ui_close', 'title');
    ['red','orange','yellow','green','teal','blue','purple','magenta'].forEach(function (color) {
      label('.acc[data-accent="' + color + '"]', 'site_ui_' + color, 'title');
      label('.acc[data-accent="' + color + '"]', 'site_ui_' + color, 'aria-label');
    });
    var accentLabel = document.querySelector('.accent-bar .lbl');
    if (accentLabel) {
      var lang = root.getAttribute('lang');
      if (lang === 'zh-Hant') lang = 'zh';
      if (lang === 'zh-Hans') lang = 'zh-cn';
      accentLabel.textContent = window.I18N && window.I18N[lang] ? window.I18N[lang].accent_label : 'accent:';
    }
  }

  function localizeExtras() {
    document.querySelectorAll('.ol-chev').forEach(function (button) { button.setAttribute('aria-label', chromeText('site_ui_expand')); });
    // Legacy fact labels without explicit translation keys retain their English fallback.
    document.querySelectorAll('.hero-info .row .k:not([data-i18n]), .b-facts .row .k:not([data-i18n])').forEach(function (label) {
      if (!label.hasAttribute('data-en-label')) label.setAttribute('data-en-label', label.textContent.trim());
      var english = label.getAttribute('data-en-label');
      var text = chromeText('ui_' + english);
      label.textContent = text != null ? text : english;
    });
    [['data-i18n-title', 'title'], ['data-i18n-aria', 'aria-label']].forEach(function (pair) {
      document.querySelectorAll('[' + pair[0] + ']').forEach(function (element) {
        var english = 'data-en-' + pair[1];
        if (!element.hasAttribute(english)) element.setAttribute(english, element.getAttribute(pair[1]) || '');
        var text = chromeText(element.getAttribute(pair[0]));
        element.setAttribute(pair[1], text != null ? String(text).replace(/&amp;/g, '&') : element.getAttribute(english));
      });
    });
    document.querySelectorAll('.statusbar .left').forEach(function (footer) {
      var sourceLink = footer.querySelector('a[href*="github.com/SteveTheKiller/KillerShell"]');
      if (sourceLink) sourceLink.textContent = chromeText('footer_src');
      [].slice.call(footer.childNodes).forEach(function (node) {
        if (node.nodeType !== 3) return;
        if (!node._familyEnglish && node.nodeValue.indexOf('Part of') >= 0) node._familyEnglish = node.nodeValue;
        if (node._familyEnglish) node.nodeValue = node._familyEnglish.replace('Part of', chromeText('site_ui_family'));
      });
    });
    document.querySelectorAll('.sb-thumb').forEach(function (button) {
      var image = button.querySelector('img');
      if (!image) return;
      if (!button.dataset.englishDescription) button.dataset.englishDescription = image.alt;
      var description = screenshotDescription(+button.dataset.idx, button.dataset.englishDescription);
      button.title = description; button.setAttribute('aria-label', description);
      image.alt = description; image.title = description;
    });
    // Landing hero and feature-tab screenshots: each image carries its own number in data-idx.
    document.querySelectorAll('.shotfade img[data-idx], .fx-shot img[data-idx]').forEach(function (image) {
      if (!image.dataset.englishDescription) {
        if (!image.alt) return;
        image.dataset.englishDescription = image.alt;
      }
      var description = screenshotDescription(+image.dataset.idx, image.dataset.englishDescription);
      image.alt = description; image.title = description;
      var shot = image.closest('.fx-shot');
      if (shot) shot.setAttribute('aria-label', description);
    });
    var preview = document.getElementById('lightboxImg');
    if (preview && preview.dataset.englishDescription) {
      var match = preview.src.match(/(\d+)\.png(?:[?#].*)?$/);
      if (match) {
        var description = screenshotDescription(+match[1], preview.dataset.englishDescription);
        preview.alt = description; preview.title = description;
        var caption = document.getElementById('lightboxCaption');
        if (caption) caption.textContent = description;
      }
    }
    document.querySelectorAll('svg text[data-max-width]').forEach(function (text) {
      text.removeAttribute('textLength');
      if (text.getComputedTextLength && text.getComputedTextLength() > +text.dataset.maxWidth) {
        text.setAttribute('textLength', text.dataset.maxWidth);
        text.setAttribute('lengthAdjust', 'spacingAndGlyphs');
      }
    });
    var heading = document.querySelector('.page-hero .page-title, .help-hero .page-title, .hero .tagline');
    var intro = document.querySelector('.page-hero p[data-i18n], .hero p[data-i18n], .help-hero p[data-i18n]');
    if (heading) {
      var titleKey = document.querySelector('[data-i18n="t_hero_kicker"]') ? 'nav_tech' : document.querySelector('[data-i18n="h_hero_kicker"]') ? 'nav_howto' : document.querySelector('[data-i18n="about_kicker"]') ? 'nav_about' : null;
      document.title = 'KillerShell | ' + (titleKey ? chromeText(titleKey) : heading.textContent.trim());
      document.querySelectorAll('meta[property="og:title"], meta[name="twitter:title"]').forEach(function (meta) { meta.content = document.title; });
    } else if (document.querySelector('.hero2 [data-i18n="tagline"]')) {
      document.title = 'KillerShell | ' + chromeText('index_title');
      document.querySelectorAll('meta[property="og:title"], meta[name="twitter:title"]').forEach(function (meta) { meta.content = document.title; });
    }
    if (intro) document.querySelectorAll('meta[name="description"], meta[property="og:description"], meta[name="twitter:description"]').forEach(function (meta) { meta.content = intro.textContent.trim(); });
  }
  // The app's own title for its Settings window (Str_Sys_Settings), for the screenshot captions.
  var SETTINGS = {
    ar: 'الإعدادات', bn: 'সেটিংস', cs: 'Nastavení', de: 'Einstellungen', es: 'Configuración',
    fa: 'تنظیمات', fr: 'Paramètres', he: 'הגדרות', hi: 'सेटिंग', hu: 'Beállítások',
    id: 'Pengaturan', it: 'Impostazioni', ja: '設定', kk: 'Параметрлер', ko: '설정',
    nb: 'Innstillinger', pl: 'Ustawienia', pt: 'Configurações', ru: 'Параметры', sl: 'Nastavitve',
    sv: 'Inställningar', tr: 'Ayarlar', uk: 'Параметри', ur: 'ترتیبات', vi: 'Cài đặt',
    'zh-cn': '设置', zh: '設定', nl: 'Instellingen', th: 'การตั้งค่า'
  };
  function screenshotDescription(index, english) {
    var lang = root.getAttribute('lang') || 'en';
    if (lang === 'zh-Hant') lang = 'zh';
    if (lang === 'zh-Hans') lang = 'zh-cn';
    var dict = window.I18N && window.I18N[lang];
    if (!dict) return english;
    var settings = SETTINGS[lang] || 'Settings';
    var captions = [
      dict.theme_dark + ', ' + dict.site_ui_green + ', ' + dict.f_desk_t + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_browse_t + ', ' + dict.f_term_t,
      dict.theme_dark + ', ' + dict.site_ui_purple + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_browse_t,
      dict.theme_light + ', ' + dict.site_ui_blue + ', ' + dict.f_desk_t + ': ' + settings + ' (Ctrl+,), ' + dict.f_fname_t,
      dict.theme_sepulchre + ', ' + dict.f_desk_t + ': ' + dict.f_clip_t + ', ' + dict.f_fname_t,
      'Exposure, ' + dict.site_ui_orange + ', ' + dict.f_desk_t + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_term_t,
      dict.theme_hc + ', ' + dict.site_ui_magenta + ': ' + dict.f_storage_t,
      dict.theme_bruised + ', ' + dict.site_ui_green + ': ' + settings + ' (Ctrl+,), ' + dict.f_desk_t + ', ' + dict.f_fname_t,
      dict.theme_bruised + ', ' + dict.site_ui_red + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_browse_t,
      dict.theme_dark + ', ' + dict.site_ui_orange + ': ' + dict.f_fname_t + ', ' + dict.f_term_t,
      dict.theme_hc + ', ' + dict.site_ui_teal + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_browse_t + ', ' + dict.f_term_t,
      dict.theme_delirium + ', ' + dict.site_ui_teal + ', ' + dict.f_desk_t + ': ' + settings + ' (Ctrl+,), ' + dict.f_fname_t,
      dict.theme_98se + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_browse_t,
      dict.theme_bruised + ', ' + dict.site_ui_blue + ': ' + dict.f_remote_t,
      'Trash Polka, ' + dict.site_ui_yellow + ', ' + dict.f_desk_t + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_term_t,
      'العربية, ' + dict.theme_dark + ', ' + dict.site_ui_teal + ': ' + dict.f_panes_t + ', ' + dict.f_fname_t + ', ' + dict.f_browse_t
    ];
    // Demo is a fixed command-line mode; feature and theme names use the site locale.
    var caption = captions[index - 1];
    return caption ? 'KillerShell --demo: ' + caption.replace(/&amp;/g, '&') : english;
  }
  window.ksLocalizeChrome = function () { localizeChrome(); localizeExtras(); };
  // The marker strokes and the open tabs, the same file on every site.
  document.head.appendChild(document.createElement('script')).src = new URL('landing-ink.js?v=4', document.currentScript.src).href;
  // The names of the top bar's icons, also the same file on every site.
  document.head.appendChild(document.createElement('script')).src = new URL('landing-bar.js?v=2', document.currentScript.src).href;
  var THEMES = ['dark','light','hc','trashpolka','exposure','bruised','mourning','delirium','sepulchre','decay'];
  // Themes that take an accent. Trash Polka, Exposure, Bruised, Mourning, Delirium and Sepulchre each keep their own, stored apart from the others.
  var NEUTRAL = ['dark','light','hc','trashpolka','exposure'];
  // These take one too, but as a whole palette in landing-paper.css, picked by data-bruised, data-mourning, data-delirium and data-sepulchre.
  var WHOLE = ['bruised','mourning','delirium','sepulchre'];
  var PICKED = NEUTRAL.concat(WHOLE);
  var OWN = { trashpolka: { key: 'kshell-tp-accent', first: 'red' }, exposure: { key: 'kshell-ex-accent', first: 'orange' }, bruised: { key: 'kshell-br-accent', first: 'red' }, mourning: { key: 'kshell-mo-accent', first: 'purple' }, delirium: { key: 'kshell-de-accent', first: 'red' }, sepulchre: { key: 'kshell-se-accent', first: 'teal' } };
  // Three of Bruised's colors and Delirium's teal and purple once were themes of their own, and a visitor who saved one keeps it.
  var OLD_THEMES = { blood: ['bruised','red'], greed: ['bruised','green'], cyanotic: ['bruised','blue'], malaise: ['delirium','teal'], ectoplasm: ['delirium','purple'] };
  function accentKey(t) { return OWN[t] ? OWN[t].key : 'kshell-accent'; }
  var THEMED = ['decay'];  // fixed-color wordmark art
  // Per-family palette copied from the app: [ Accent (bright: text/links/logo/outlines), SelectionBg (darker fill: solid buttons, selected tab edges) ].
  var ACCENTS = {
    dark:  { red:['#FF7C77','#5E1C1C'], orange:['#E8962C','#F29A28'], yellow:['#EAD900','#F2E500'], green:['#22BB56','#1C5E38'], teal:['#1FB8A8','#1C5E5C'], blue:['#50AEE8','#1C3B5E'], purple:['#C08FE6','#411C5E'], magenta:['#FF6CD1','#F664CB'] },
    light: { red:['#FF6F61','#FF6F61'], orange:['#FF9F33','#FF9F33'], yellow:['#FFE81A','#FFE81A'], green:['#6BE45C','#6BE45C'], teal:['#38DCCB','#38DCCB'], blue:['#5CC4FF','#5CC4FF'], purple:['#BB80FF','#BB80FF'], magenta:['#FF7AD0','#FF7AD0'] },
    hc:    { red:['#FF3131','#FF2929'], orange:['#FF910A','#FF910A'], yellow:['#FFEB00','#FFEB00'], green:['#00FF66','#00FF66'], teal:['#0AFFE7','#0AFFE7'], blue:['#298DFF','#298DFF'], purple:['#C34AFF','#BD37FF'], magenta:['#FF2BBD','#FF2BBD'] },
    // Trash Polka: hover and pressed stay on the base color, like the app.
    trashpolka: { red:['#D7263D','#D7263D'], orange:['#EE7B22','#EE7B22'], yellow:['#EED500','#EED500'], green:['#7A9A3A','#7A9A3A'], teal:['#1E9A96','#1E9A96'], blue:['#3A6FD0','#3A6FD0'], purple:['#8A4CC2','#8A4CC2'], magenta:['#E4588E','#E4588E'] },
    // Exposure: the bright tone is for what is thin, and what is filled is dark, except in yellow. Red and magenta are a little lighter than the app's #E64843 and #EB50A2, for small text.
    exposure: { red:['#F06661','#57070A'], orange:['#F26727','#662108'], yellow:['#EAD900','#B09F00'], green:['#46B855','#0B381A'], teal:['#39BDB8','#053C40'], blue:['#50A2EB','#082852'], purple:['#B770E0','#3C154C'], magenta:['#F068B0','#540A2D'] }
  };
  ACCENTS.bruised = ACCENTS.mourning = ACCENTS.delirium = ACCENTS.sepulchre = ACCENTS.dark;   // only the names count, landing-paper.css paints these themes' buttons over them
  // SelectionBg (muted accent) for inactive tab/card edges; brightens to accent on hover. Mirrors KillerTools themes.ts.
  var SEL = {
    dark:  { red:'#5E1C1C', orange:'#5E3B16', yellow:'#2A2908', green:'#1C5E38', teal:'#1C5E5C', blue:'#1C3B5E', purple:'#411C5E', magenta:'#2A0D24' },
    light: { red:'#FF6F61', orange:'#FF9F33', yellow:'#FFE81A', green:'#6BE45C', teal:'#38DCCB', blue:'#5CC4FF', purple:'#BB80FF', magenta:'#FF7AD0' },
    hc:    { red:'#380000', orange:'#4E2900', yellow:'#2E2B00', green:'#003314', teal:'#003832', blue:'#0A2C50', purple:'#250038', magenta:'#2E0022' },
    trashpolka: { red:'#4A1218', orange:'#55300E', yellow:'#EED500', green:'#303A1D', teal:'#153A39', blue:'#1D2D4A', purple:'#352346', magenta:'#502636' },
    exposure: { red:'#422021', orange:'#42291F', yellow:'#3B361E', green:'#26412D', teal:'#213F41', blue:'#222F41', purple:'#3B2741', magenta:'#422230' }
  };
  function famFor(t) { return t === 'light' || t === 'hc' || OWN[t] ? t : 'dark'; }
  // Text on an accent fill uses white or near-black, whichever contrasts more with that fill.
  // Three accents are drawn lighter as text, for contrast. Swatches and filled buttons use the app's own color.
  var FILL = { '#FF7C77': '#EA524C', '#FF3131': '#FF2929', '#C34AFF': '#BD37FF',
    '#F06661': '#57070A', '#F26727': '#662108', '#46B855': '#0B381A', '#39BDB8': '#053C40', '#50A2EB': '#082852', '#B770E0': '#3C154C', '#F068B0': '#540A2D' };
  // Exposure's yellow is Dark's too, and only Exposure fills with a darker one.
  function fillOf(hex) { return hex === '#EAD900' && root.getAttribute('data-theme') === 'exposure' ? '#B09F00' : FILL[String(hex).toUpperCase()] || hex; }
  function readableOn(hex) {
    var lum = function (h) { var c = [1, 3, 5].map(function (i) { var v = parseInt(h.substr(i, 2), 16) / 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]; };
    var l = lum(hex), dark = lum('#1e1f22');
    return (1.05 / (l + 0.05)) >= ((l + 0.05) / (dark + 0.05)) ? '#ffffff' : '#1e1f22';
  }

  var swatches = [].slice.call(document.querySelectorAll('.swatch'));
  var accDots  = [].slice.call(document.querySelectorAll('.acc'));
  var accentSwitch = document.getElementById('accentSwitch');
  var accToggle = document.getElementById('accentToggle');
  var accPop = document.getElementById('accentPop');
  var curAccent = 'blue';

  function buildThemeFlyout() {
    var group = document.querySelector('.topbar .tgrp');
    if (!group || !group.parentNode) return;
    var toggle = document.createElement('button');
    toggle.type = 'button';
    toggle.className = 'theme-toggle';
    toggle.title = chromeText('site_ui_theme');
    toggle.setAttribute('aria-label', chromeText('site_ui_choose_theme'));
    toggle.setAttribute('aria-haspopup', 'true');
    toggle.setAttribute('aria-expanded', 'false');
    var preview = document.createElement('span');
    preview.setAttribute('aria-hidden', 'true');
    toggle.appendChild(preview);
    group.parentNode.insertBefore(toggle, group);
    function closeFlyout(focusToggle) {
      group.classList.remove('open');
      toggle.setAttribute('aria-expanded', 'false');
      if (focusToggle) toggle.focus();
    }
    function syncPreview(name) {
      var active = group.querySelector('.swatch[data-theme="' + name + '"]') || group.querySelector('.swatch');
      if (active) { preview.className = active.className; preview.style.cssText = active.style.cssText; }   // the accent stands in the style
      preview.removeAttribute('aria-pressed');
    }
    toggle.addEventListener('click', function (e) {
      e.stopPropagation();
      var opening = !group.classList.contains('open');
      group.classList.toggle('open', opening);
      toggle.setAttribute('aria-expanded', opening ? 'true' : 'false');
    });
    group.addEventListener('click', function (e) {
      var swatch = e.target.closest('.swatch[data-theme]');
      if (!swatch) return;
      syncPreview(swatch.getAttribute('data-theme'));
      closeFlyout(false);
    });
    document.addEventListener('click', function (e) {
      if (!group.contains(e.target) && !toggle.contains(e.target)) closeFlyout(false);
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && group.classList.contains('open')) closeFlyout(true);
    });
    syncPreview(root.getAttribute('data-theme') || 'dark');
  }
  buildThemeFlyout();

  function applyAccent(name) {
    var theme = root.getAttribute('data-theme');
    var fam = famFor(theme);
    if (!ACCENTS[fam][name]) name = 'blue';
    NEUTRAL.forEach(function (neutralTheme) {
      if (accentKey(neutralTheme) !== accentKey(fam)) return;
      var preview = ACCENTS[neutralTheme][name];
      if (preview) document.querySelectorAll('.sw-' + neutralTheme).forEach(function (dot) {
        dot.style.setProperty('--sw-accent', fillOf(preview[0]));
      });
    });
    curAccent = name;
    var pair = ACCENTS[fam][name];
    var neutral = NEUTRAL.indexOf(theme) >= 0;
    if (WHOLE.indexOf(theme) >= 0) root.setAttribute('data-' + theme, name);
    root.toggleAttribute('data-yellow-outline', neutral && fam === 'light');
    if (neutral) {
      root.style.setProperty('--accent', pair[0]);
      root.style.setProperty('--btn', pair[1]);
      root.style.setProperty('--sel', (SEL[fam] && SEL[fam][name]) || pair[1]);
      root.style.setProperty('--btn-text', readableOn(pair[1]));
      root.style.setProperty('--accent-text', readableOn(pair[0]));
      try { localStorage.setItem('kshell-av', pair[0] + '|' + pair[1]); } catch (e) {}
    } else {
      root.style.removeProperty('--accent');
      root.style.removeProperty('--btn');
      root.style.removeProperty('--sel');
      root.style.removeProperty('--btn-text');
      root.style.removeProperty('--accent-text');
    }
    accDots.forEach(function (d) {
      var p = ACCENTS[fam][d.dataset.accent];
      if (p) { d.style.background = fillOf(p[0]); d.style.color = fillOf(p[0]); }
      d.setAttribute('aria-pressed', d.dataset.accent === name ? 'true' : 'false');
    });
    if (accToggle) { accToggle.style.background = fillOf(pair[0]); accToggle.title = chromeText('site_ui_accent'); }
    try { localStorage.setItem(accentKey(fam), name); } catch (e) {}
    if (window.TrashPolka) { if (fam === 'trashpolka') window.TrashPolka.apply(pair[0]); else window.TrashPolka.clear(); }
    if (window.Exposure) { if (fam === 'exposure') window.Exposure.apply(pair[0]); else window.Exposure.clear(); }
    updateLogos();
  }
  function updateLogos() {
    var theme = root.getAttribute('data-theme');
    var src;
    if (THEMED.indexOf(theme) >= 0) {
      // Fixed-color themes carry their own wordmark art, colored with the same PrimaryBrush
      // used by the app's live title-bar wordmark (make-logo-svgs.py --themes).
      src = '-' + theme + '.svg';
    } else if (WHOLE.indexOf(theme) >= 0) {
      src = '-' + theme + '-' + curAccent + '.svg';
    } else {
      // Trash Polka has no wordmark art of its own yet, so it uses the Black one in its accent. Exposure's has light letters.
      var variant = theme === 'light' || theme === 'exposure' ? theme : (theme === 'hc' || theme === 'trashpolka') ? 'black' : 'dark';
      var color = (NEUTRAL.indexOf(theme) >= 0) ? curAccent : 'blue';
      src = '-' + variant + '-' + color + '.svg';
    }
    // The icon and the name in one piece, or only the name: in a phone's top bar, and beside KillerMCP's icon (mcp.html).
    var imgs = document.querySelectorAll('img.wm-logo');
    for (var i = 0; i < imgs.length; i++) {
      imgs[i].src = 'brand/killershell-' + (imgs[i].getAttribute('src').indexOf('-whole-') >= 0 ? 'whole' : 'logo') + src;
    }
  }

  function setTheme(name) {
    if (THEMES.indexOf(name) < 0) name = 'dark';
    if (accentKey(name) !== accentKey(root.getAttribute('data-theme'))) {
      var stored = null;
      try { stored = localStorage.getItem(accentKey(name)); } catch (e) {}
      curAccent = stored || (OWN[name] ? OWN[name].first : 'blue');
    }
    root.setAttribute('data-theme', name);
    try { localStorage.setItem('kshell-theme', name); } catch (e) {}
    swatches.forEach(function (s) { s.setAttribute('aria-pressed', s.dataset.theme === name ? 'true' : 'false'); });
    if (accentSwitch) accentSwitch.hidden = PICKED.indexOf(name) < 0;
    applyAccent(curAccent);
  }

  swatches.forEach(function (s) { s.addEventListener('click', function () { setTheme(s.dataset.theme); if (PICKED.indexOf(s.dataset.theme) >= 0) showAccentBar(); else hideAccentBar(); }); });
  // Right-to-left languages mirror the page: the toolbar's buttons and the content scrollbar move to the left.
  function isRtl() { return root.getAttribute('dir') === 'rtl'; }
  // Build a drop-down accent bar under the toolbar (moves the swatches out of the small header popup).
  var accentBar = null;
  var topbarEl = document.querySelector('.topbar');
  if (topbarEl && accDots.length) {
    accentBar = document.createElement('div');
    accentBar.className = 'accent-bar';
    var pill = document.createElement('div'); pill.className = 'pill';
    var grip = document.createElement('span'); grip.className = 'grip'; grip.setAttribute('aria-hidden', 'true');
    pill.appendChild(grip);
    var blbl = document.createElement('span'); blbl.className = 'lbl'; blbl.textContent = 'accent:';
    pill.appendChild(blbl);
    accDots.forEach(function (d) { pill.appendChild(d); });
    var bx = document.createElement('button'); bx.className = 'x'; bx.setAttribute('aria-label', chromeText('site_ui_close')); bx.innerHTML = '&times;';
    bx.addEventListener('click', hideAccentBar);
    pill.appendChild(bx);
    accentBar.appendChild(pill);
    topbarEl.parentNode.insertBefore(accentBar, topbarEl.nextSibling);
    if (accPop) accPop.remove();

    // Drag the strip sideways by its grip, clamped so it stays inside the content pane (the frame).
    var dragDx = 0, dragging = false, dragged = false, placedRtl = null, dragStartX = 0, dragStartDx = 0;
    function dragClamp(v) {
      var vw = window.innerWidth, pw = pill.offsetWidth, pad = 6, left = 8, right = vw - 8;
      var f = document.querySelector('.content');
      // Extra inset on the scrollbar's side so the pill clears the content scrollbar at its max position.
      if (f) { var fr = f.getBoundingClientRect(); if (fr.width > 0) { left = fr.left + pad + (isRtl() ? 12 : 0); right = fr.right - pad - (isRtl() ? 0 : 12); } }
      var centerLeft = vw / 2 - pw / 2, min = left - centerLeft, max = right - pw - centerLeft;
      if (min > max) return 0;
      return Math.max(min, Math.min(max, v));
    }
    grip.addEventListener('mousedown', function (e) {
      dragging = true; dragStartX = e.clientX; dragStartDx = dragDx;
      document.body.style.userSelect = 'none'; e.preventDefault();
    });
    window.addEventListener('mousemove', function (e) {
      if (!dragging) return;
      dragged = true;
      dragDx = dragClamp(dragStartDx + e.clientX - dragStartX);
      pill.style.transform = 'translateX(' + dragDx + 'px)';
    });
    window.addEventListener('mouseup', function () {
      if (!dragging) return; dragging = false; document.body.style.userSelect = '';
    });
    function dockAccentBar() {
      var contentPane = document.querySelector('.content');
      if (contentPane) accentBar.style.top = Math.round(contentPane.getBoundingClientRect().top) + 'px';
    }
    window.addEventListener('resize', function () { dockAccentBar(); dragDx = dragClamp(dragDx); pill.style.transform = 'translateX(' + dragDx + 'px)'; });
    // Default position: the top corner nearest the theme picker, right, or left in a right-to-left language
    // (still draggable from there). It changes sides with the language, unless the visitor has dragged it.
    function placeAccentBar() {
      if (dragged || placedRtl === isRtl()) return;
      placedRtl = isRtl();
      dragDx = dragClamp(placedRtl ? -1e6 : 1e6);
      pill.style.transform = 'translateX(' + dragDx + 'px)';
    }
    requestAnimationFrame(function () {
      placeAccentBar();
      new MutationObserver(placeAccentBar).observe(root, { attributes: true, attributeFilter: ['dir'] });
    });
  }
  function showAccentBar() { if (accentBar && PICKED.indexOf(root.getAttribute('data-theme')) >= 0) { var contentPane = document.querySelector('.content'); if (contentPane) accentBar.style.top = Math.round(contentPane.getBoundingClientRect().top) + 'px'; accentBar.classList.add('show'); if (accToggle) accToggle.setAttribute('aria-expanded', 'true'); } }
  function hideAccentBar() { if (accentBar) { accentBar.classList.remove('show'); if (accToggle) accToggle.setAttribute('aria-expanded', 'false'); } }
  accDots.forEach(function (d) { d.addEventListener('click', function () { applyAccent(d.dataset.accent); }); });
  if (accToggle) {
    accToggle.addEventListener('click', function (e) { e.stopPropagation(); if (accentBar && accentBar.classList.contains('show')) hideAccentBar(); else showAccentBar(); });
  }
  document.addEventListener('click', function (e) { if (accentBar && accentBar.classList.contains('show') && !e.target.closest('.accent-bar') && !e.target.closest('#accentToggle')) hideAccentBar(); });

  // ---- i18n (English in the HTML; all eleven translated dictionaries are complete) ----
  var I18N = (typeof window !== 'undefined' && window.I18N) ? window.I18N : {};
  var EN = {};
  document.querySelectorAll('[data-i18n]').forEach(function (n) { EN[n.getAttribute('data-i18n')] = n.innerHTML; });
  var LANGS = ['en','es','de','fr','it','tr','vi','zh','zh-cn','bn','hu','pl','cs','ja','ru','uk','nb','pt','kk','sl','sv','ko','ar','he','fa','ur','hi','id','nl','th'];
  // These four read right to left: applyLang sets dir="rtl" on <html> and the page mirrors.
  var RTL = { ar: 1, he: 1, fa: 1, ur: 1 };
  var FLAGS = {
    sv: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#006aa7"/><rect x="7" width="4" height="24" fill="#fecc00"/><rect y="10" width="24" height="4" fill="#fecc00"/></svg>',
    // Taegeuk in the middle, a trigram in each corner; solid bars are one rect, broken bars two.
    ko: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><g transform="rotate(34 12 12)"><circle cx="12" cy="12" r="5.2" fill="#0047a0"/><path d="M6.8 12a5.2 5.2 0 0 1 10.4 0a2.6 2.6 0 0 0-5.2 0a2.6 2.6 0 0 1-5.2 0Z" fill="#cd2e3a"/></g><g fill="#000"><g transform="translate(4.3 4.3) rotate(-45)"><rect x="-1.8" y="-1.75" width="3.6" height=".7"/><rect x="-1.8" y="-.35" width="3.6" height=".7"/><rect x="-1.8" y="1.05" width="3.6" height=".7"/></g><g transform="translate(4.3 19.7) rotate(45)"><rect x="-1.8" y="-1.75" width="3.6" height=".7"/><rect x="-1.8" y="-.35" width="1.5" height=".7"/><rect x=".3" y="-.35" width="1.5" height=".7"/><rect x="-1.8" y="1.05" width="3.6" height=".7"/></g><g transform="translate(19.7 4.3) rotate(45)"><rect x="-1.8" y="-1.75" width="1.5" height=".7"/><rect x=".3" y="-1.75" width="1.5" height=".7"/><rect x="-1.8" y="-.35" width="3.6" height=".7"/><rect x="-1.8" y="1.05" width="1.5" height=".7"/><rect x=".3" y="1.05" width="1.5" height=".7"/></g><g transform="translate(19.7 19.7) rotate(-45)"><rect x="-1.8" y="-1.75" width="1.5" height=".7"/><rect x=".3" y="-1.75" width="1.5" height=".7"/><rect x="-1.8" y="-.35" width="1.5" height=".7"/><rect x=".3" y="-.35" width="1.5" height=".7"/><rect x="-1.8" y="1.05" width="1.5" height=".7"/><rect x=".3" y="1.05" width="1.5" height=".7"/></g></g></svg>',
    sl: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#fff"/><rect y="8" width="24" height="8" fill="#005da4"/><rect y="16" width="24" height="8" fill="#ed1c24"/><path d="M4 4h7v6c0 3-3.5 5-3.5 5S4 13 4 10Z" fill="#005da4" stroke="#ed1c24" stroke-width=".5"/><path d="m5 10 1.5-2 1 1 1-1 1.5 2v1H5Z" fill="#fff"/></svg>',
    en: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><g fill="#b22234"><rect width="24" height="1.85"/><rect y="3.7" width="24" height="1.85"/><rect y="7.4" width="24" height="1.85"/><rect y="11.1" width="24" height="1.85"/><rect y="14.8" width="24" height="1.85"/><rect y="18.5" width="24" height="1.85"/><rect y="22.2" width="24" height="1.8"/></g><rect width="11" height="12.95" fill="#3c3b6e"/></svg>',
    cs: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#fff"/><rect y="12" width="24" height="12" fill="#d7141a"/><polygon points="0,0 12,12 0,24" fill="#11457e"/></svg>',
    pl: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#fff"/><rect y="12" width="24" height="12" fill="#dc143c"/></svg>',
    es: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#c60b1e"/><rect y="6" width="24" height="12" fill="#ffc400"/></svg>',
    de: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#000"/><rect y="8" width="24" height="8" fill="#dd0000"/><rect y="16" width="24" height="8" fill="#ffce00"/></svg>',
    fr: '<svg viewBox="0 0 24 24"><rect width="8" height="24" fill="#0055a4"/><rect x="8" width="8" height="24" fill="#fff"/><rect x="16" width="8" height="24" fill="#ef4135"/></svg>',
    it: '<svg viewBox="0 0 24 24"><rect width="8" height="24" fill="#009246"/><rect x="8" width="8" height="24" fill="#fff"/><rect x="16" width="8" height="24" fill="#ce2b37"/></svg>',
    ja: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><circle cx="12" cy="12" r="7" fill="#bc002d"/></svg>',
    tr: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#e30a17"/><circle cx="9.5" cy="12" r="5" fill="#fff"/><circle cx="11" cy="12" r="4" fill="#e30a17"/><polygon points="15.5,9.4 16.12,11.15 17.97,11.2 16.5,12.32 17.03,14.1 15.5,13.05 13.97,14.1 14.5,12.32 13.03,11.2 14.88,11.15" fill="#fff"/></svg>',
    vi: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#da251d"/><polygon points="12,4.5 13.76,9.93 19.47,9.93 14.86,13.28 16.62,18.72 12,15.36 7.38,18.72 9.14,13.28 4.53,9.93 10.24,9.93" fill="#ff0"/></svg>',
    zh: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fe0000"/><rect width="12" height="12" fill="#000095"/><polygon points="6,3 7.2,6.6 11,6.6 7.9,8.8 9.1,12.4 6,10.2 2.9,12.4 4.1,8.8 1,6.6 4.8,6.6" fill="#fff"/></svg>',
    'zh-cn': '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#de2910"/><polygon points="4,3 4.9,5.6 7.6,5.6 5.4,7.3 6.2,9.9 4,8.3 1.8,9.9 2.6,7.3 0.4,5.6 3.1,5.6" fill="#ffde00"/></svg>',
    bn: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#006a4e"/><circle cx="10.5" cy="12" r="6" fill="#f42a41"/></svg>',
    hu: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ce2939"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#477050"/></svg>',
    ru: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#fff"/><rect y="8" width="24" height="8" fill="#0039a6"/><rect y="16" width="24" height="8" fill="#d52b1e"/></svg>',
    uk: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#0057b7"/><rect y="12" width="24" height="12" fill="#ffd700"/></svg>',
    nb: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#ba0c2f"/><rect x="6" width="6" height="24" fill="#fff"/><rect y="9" width="24" height="6" fill="#fff"/><rect x="7.5" width="3" height="24" fill="#00205b"/><rect y="10.5" width="24" height="3" fill="#00205b"/></svg>',
    pt: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#009c3b"/><polygon points="12,3.5 21.5,12 12,20.5 2.5,12" fill="#ffdf00"/><circle cx="12" cy="12" r="4.6" fill="#002776"/></svg>',
    kk: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#00afca"/><circle cx="12" cy="12" r="4.5" fill="#f6d34a"/><g stroke="#f6d34a" stroke-width="1"><path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M18.4 5.6l-2.1 2.1M7.7 16.3l-2.1 2.1"/></g></svg>',
    ar: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#007a3d"/><text x="12" y="12.5" text-anchor="middle" dominant-baseline="central" font-family="Segoe UI, Tahoma, sans-serif" font-size="16" fill="#fff">ع</text></svg>',
    he: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#fff"/><rect y="3.5" width="24" height="3" fill="#0038b8"/><rect y="17.5" width="24" height="3" fill="#0038b8"/><path d="M12 8.2 15.3 13.9 8.7 13.9Z M12 15.8 8.7 10.1 15.3 10.1Z" fill="none" stroke="#0038b8" stroke-width="1"/></svg>',
    fa: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#239f40"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#da0000"/><path d="M12 9.2v5.6M10.4 9.8a2.4 2.4 0 0 0 0 4.4M13.6 9.8a2.4 2.4 0 0 1 0 4.4" fill="none" stroke="#da0000" stroke-width=".9"/></svg>',
    ur: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#01411c"/><rect width="6" height="24" fill="#fff"/><circle cx="14.6" cy="12.4" r="5" fill="#fff"/><circle cx="16" cy="11.2" r="4.3" fill="#01411c"/><polygon points="18,7.9 18.38,8.97 19.52,9.01 18.62,9.7 18.94,10.79 18,10.15 17.06,10.79 17.38,9.7 16.48,9.01 17.62,8.97" fill="#fff"/></svg>',
    hi: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ff9933"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#138808"/><circle cx="12" cy="12" r="2.8" fill="none" stroke="#000080" stroke-width=".7"/><path d="M12 9.2v5.6M9.2 12h5.6M10 10l4 4M14 10l-4 4" stroke="#000080" stroke-width=".4"/></svg>',
    id: '<svg viewBox="0 0 24 24"><rect width="24" height="12" fill="#ce1126"/><rect y="12" width="24" height="12" fill="#fff"/></svg>',
    nl: '<svg viewBox="0 0 24 24"><rect width="24" height="8" fill="#ae1c28"/><rect y="8" width="24" height="8" fill="#fff"/><rect y="16" width="24" height="8" fill="#21468b"/></svg>',
    th: '<svg viewBox="0 0 24 24"><rect width="24" height="24" fill="#a51931"/><rect y="4" width="24" height="16" fill="#f4f5f8"/><rect y="8" width="24" height="8" fill="#2d2a4a"/></svg>'
  };
  // Each menu row leads with the same round flag the toggle shows and ends with the locale
  // tag, matching killertools.net. Keys are lowercase: zh is Traditional, zh-cn Simplified.
  var LANG_CODES = { en: 'en-US', bn: 'bn-BD', cs: 'cs-CZ', de: 'de-DE', es: 'es-ES', fr: 'fr-FR', hu: 'hu-HU', it: 'it-IT', ja: 'ja-JP', kk: 'kk-KZ', ko: 'ko-KR', nb: 'nb-NO', pl: 'pl-PL', pt: 'pt-BR', ru: 'ru-RU', sl: 'sl-SI', sv: 'sv-SE', tr: 'tr-TR', uk: 'uk-UA', vi: 'vi-VN', zh: 'zh-TW', 'zh-tw': 'zh-TW', 'zh-cn': 'zh-CN', ar: 'ar', he: 'he-IL', fa: 'fa-IR', ur: 'ur-PK', hi: 'hi-IN', id: 'id-ID', nl: 'nl-NL', th: 'th-TH' };
  [].forEach.call(document.querySelectorAll('.lang-item[data-lang]'), function (b) {
    var f = FLAGS[b.dataset.lang];
    if (f && !b.querySelector('.lang-flag')) b.insertAdjacentHTML('afterbegin', '<span class="lang-flag" aria-hidden="true">' + f + '</span>');
    var c = LANG_CODES[String(b.getAttribute('data-lang')).toLowerCase()];
    if (c && !b.querySelector('.lang-code')) b.insertAdjacentHTML('beforeend', '<span class="lang-code">' + c + '</span>');
  });
  // The language menu matches killertools.net row for row: the same native names in the
  // same order (English first, then by locale code). The one in use is a selected piece.
  var LANG_NAMES = { en: 'English', bn: 'বাংলা', cs: 'Čeština', de: 'Deutsch', es: 'Español', fr: 'Français', hu: 'Magyar', it: 'Italiano', ja: '日本語', kk: 'Қазақша', ko: '한국어', nb: 'Norsk', pl: 'Polski', pt: 'Português', ru: 'Русский', sl: 'Slovenščina', sv: 'Svenska', tr: 'Türkçe', uk: 'Українська', vi: 'Tiếng Việt', 'zh-cn': '简体中文', zh: '繁體中文', 'zh-tw': '繁體中文', ar: 'العربية', he: 'עברית', fa: 'فارسی', ur: 'اردو', hi: 'हिन्दी', id: 'Bahasa Indonesia', nl: 'Nederlands', th: 'ไทย' };
  var LANG_ORDER = ['en', 'ar', 'bn', 'cs', 'de', 'es', 'fa', 'fr', 'he', 'hi', 'hu', 'id', 'it', 'ja', 'kk', 'ko', 'nb', 'nl', 'pl', 'pt', 'ru', 'sl', 'sv', 'th', 'tr', 'uk', 'ur', 'vi', 'zh-cn', 'zh', 'zh-tw'];
  (function () {
    var menu = document.getElementById('langMenu');
    if (!menu) return;
    var key = function (b) { return String(b.getAttribute('data-lang')).toLowerCase(); };
    var rows = [].slice.call(menu.querySelectorAll('.lang-item[data-lang]'));
    rows.forEach(function (b) {
      var name = LANG_NAMES[key(b)];
      if (!name || b.querySelector('.lang-name')) return;
      [].slice.call(b.childNodes).forEach(function (n) { if (n.nodeType === 3) b.removeChild(n); });
      var span = document.createElement('span');
      span.className = 'lang-name';
      span.textContent = name;
      var flag = b.querySelector('.lang-flag');
      b.insertBefore(span, flag ? flag.nextSibling : b.firstChild);
    });
    rows.sort(function (a, b) { return LANG_ORDER.indexOf(key(a)) - LANG_ORDER.indexOf(key(b)); });
    rows.forEach(function (b) { menu.appendChild(b); });
  })();
  var langItems = [].slice.call(document.querySelectorAll('.lang-item'));
  var langToggle = document.getElementById('langToggle');
  var langMenu = document.getElementById('langMenu');

  function applyLang(lang) {
    if (LANGS.indexOf(lang) < 0) lang = 'en';
    root.setAttribute('lang', lang === 'zh' ? 'zh-Hant' : (lang === 'zh-cn' ? 'zh-Hans' : lang));
    if (RTL[lang]) root.setAttribute('dir', 'rtl'); else root.removeAttribute('dir');
    var dict = (lang === 'en') ? EN : (I18N[lang] || {});
    document.querySelectorAll('[data-i18n]').forEach(function (n) {
      var k = n.getAttribute('data-i18n');
      n.innerHTML = (dict && dict[k] != null) ? dict[k] : EN[k];
    });
    localizeChrome();
    localizeExtras();
    langItems.forEach(function (b) { b.setAttribute('aria-pressed', b.dataset.lang === lang ? 'true' : 'false'); });
    if (langToggle) langToggle.innerHTML = FLAGS[lang] || FLAGS.en;
    try { localStorage.setItem('kshell-lang', lang); } catch (e) {}
    try { window.dispatchEvent(new CustomEvent('ks-language-changed', { detail: { lang: lang } })); } catch (e) {}
  }
  function closeLangMenu() { if (langMenu) { langMenu.hidden = true; langToggle.setAttribute('aria-expanded', 'false'); } }
  if (langToggle && langMenu) {
    langToggle.addEventListener('click', function (e) {
      e.stopPropagation();
      var willOpen = langMenu.hidden;
      langMenu.hidden = !willOpen;
      langToggle.setAttribute('aria-expanded', willOpen ? 'true' : 'false');
    });
    langItems.forEach(function (b) { b.addEventListener('click', function () { applyLang(b.dataset.lang); closeLangMenu(); }); });
    document.addEventListener('click', function (e) { if (!langMenu.hidden && !e.target.closest('.lang-switch')) closeLangMenu(); });
  }

  // ---- Easter egg: click the version number ----
  // A small rotating set instead of one static line (2026-08-03), so clicking it more than
  // once is still worth doing. Picked without immediately repeating the line just shown.
  var eggLines = [
    'Explorer, cmd and Notepad walk into one window. Only one walks out.',
    "Task Manager called. It wants its process list back.",
    'Four tools walked into a tab strip. KillerShell walked out wearing all of them.',
    'PowerShell, Registry Editor and a text editor, cornered in one exe. Nobody called for backup.',
    "It's called KillerShell because “FileManagerButAlsoATerminalAndAlsoAnEditor.exe” didn't fit on the icon.",
    "One exe, no installer, no subscription - the only thing dying here is your Explorer.exe habit."
  ];
  var lastEggLine = -1;
  function nextEggLine() {
    if (eggLines.length < 2) return eggLines[0];
    var i;
    do { i = Math.floor(Math.random() * eggLines.length); } while (i === lastEggLine);
    lastEggLine = i;
    return chromeText('site_egg_' + i) || eggLines[i];
  }

  var verEgg = document.getElementById('verEgg');
  var eggToast = document.getElementById('eggToast');
  if (verEgg) verEgg.addEventListener('click', function () {
    for (var i = 0; i < 18; i++) {
      var d = document.createElement('span');
      d.className = 'drip';
      d.style.left = (Math.random() * 100) + '%';
      d.style.height = (18 + Math.random() * 64) + 'px';
      d.style.opacity = (0.6 + Math.random() * 0.4).toFixed(2);
      var dur = 1.1 + Math.random() * 1.6;
      d.style.animation = 'dripfall ' + dur + 's linear forwards';
      d.style.animationDelay = (Math.random() * 0.5) + 's';
      document.body.appendChild(d);
      (function (el) { setTimeout(function () { el.remove(); }, (dur + 0.8) * 1000); })(d);
    }
    if (eggToast) {
      eggToast.textContent = nextEggLine();
      eggToast.classList.add('show');
      clearTimeout(verEgg._t);
      verEgg._t = setTimeout(function () { eggToast.classList.remove('show'); }, 2800);
    }
  });

  // ---- Init ----
  var savedTheme = 'dark', savedAccent = 'blue', savedLang = 'en';
  try {
    savedTheme  = localStorage.getItem('kshell-theme')  || savedTheme;
    savedAccent = localStorage.getItem('kshell-accent') || savedAccent;
    savedLang   = localStorage.getItem('kshell-lang')   || savedLang;
  } catch (e) {}
  if (OLD_THEMES[savedTheme]) {
    var now = OLD_THEMES[savedTheme];
    try { localStorage.setItem(OWN[now[0]].key, now[1]); } catch (e) {}
    savedTheme = now[0];
  }
  if (OWN[savedTheme]) {
    try { savedAccent = localStorage.getItem(accentKey(savedTheme)); } catch (e) { savedAccent = null; }
    savedAccent = savedAccent || OWN[savedTheme].first;
  }
  curAccent = savedAccent;
  setTheme(savedTheme);
  applyLang(savedLang);
})();
/* Top bar fit: the bar never wraps. When it runs out of room, the navigation links move into a More
   menu from the end, then the Download button drops its label, and last the icons after it join the
   menu from the end. Android's goes only after everything has moved closer together, and the Store's is the
   last one to leave. Re-measured on resize, font load and language changes. */
(function () {
  var bar = document.querySelector('.topbar');
  if (!bar || !window.MutationObserver) return;
  var nav = bar.querySelector('.tb-nav');
  var more = document.createElement('div');
  more.className = 'tb-more';
  more.hidden = true;
  var btn = document.createElement('button');
  btn.type = 'button';
  btn.className = 'tb-more-toggle';
  btn.setAttribute('aria-haspopup', 'true');
  btn.setAttribute('aria-expanded', 'false');
  btn.setAttribute('aria-label', 'More');
  btn.setAttribute('data-i18n-aria', 'site_ui_more');
  btn.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="5" cy="12" r="2"/><circle cx="12" cy="12" r="2"/><circle cx="19" cy="12" r="2"/></svg>';
  var menu = document.createElement('div');
  menu.className = 'lang-menu tb-more-menu';
  menu.hidden = true;
  more.appendChild(btn);
  more.appendChild(menu);
  if (nav && nav.parentNode === bar) bar.insertBefore(more, nav.nextSibling); else bar.appendChild(more);
  if (window.ksLocalizeChrome) window.ksLocalizeChrome();

  function mark(el) {
    if (!el) return null;
    var m = document.createComment('tb-slot');
    el.parentNode.insertBefore(m, el.nextSibling);
    return { el: el, slot: m };
  }
  var links = nav ? [].slice.call(nav.children).map(mark) : [];
  var extras = [].slice.call(bar.querySelectorAll('.tb-store, .tb-linux, .tb-android, .tb-mcp-link')).filter(function (e) { return e.parentNode === bar; }).map(mark);
  // The Store button is the last to leave the bar, and on a phone Android's icon the last before it.
  function named(name) { return extras.filter(function (m) { return m.el.classList.contains(name); })[0]; }
  var android = named('tb-android'), store = named('tb-store');
  var all = links.concat(extras);
  var busy = false;

  // The items are measured against the bar's own padding. A bar that is too full spills over on both sides
  // on a phone, and scrollWidth counts only one of them and, in Chrome, none of the padding.
  function over() {
    var box = bar.getBoundingClientRect(), style = getComputedStyle(bar), scale = box.width / bar.offsetWidth || 1;
    var left = box.left + parseFloat(style.paddingLeft) * scale - 1, right = box.right - parseFloat(style.paddingRight) * scale + 1;
    return [].some.call(bar.children, function (c) {
      var r = c.getBoundingClientRect();
      // An open menu hangs under the bar and takes no room in it.
      return r.width > 0 && (r.left < left || r.right > right) && getComputedStyle(c).position !== 'absolute';
    });
  }
  function close() { menu.hidden = true; btn.setAttribute('aria-expanded', 'false'); }
  function fit() {
    busy = true;
    close();
    all.forEach(function (m) { m.slot.parentNode.insertBefore(m.el, m.slot); });
    bar.classList.remove('tb-dl-icon', 'tb-tight');
    more.hidden = true;
    if (over()) {
      more.hidden = false;
      for (var i = links.length - 1; i >= 0 && over(); i--) menu.insertBefore(links[i].el, menu.firstChild);
      if (over()) bar.classList.add('tb-dl-icon');
      for (var j = extras.length - 1; j >= 0 && over(); j--) if (extras[j] !== android && extras[j] !== store) menu.appendChild(extras[j].el);
      if (over()) bar.classList.add('tb-tight');
      if (android && over()) menu.appendChild(android.el);
      if (store && over()) menu.appendChild(store.el);
      extras.forEach(function (m) { if (m.el.parentNode === menu) menu.appendChild(m.el); });
      if (!menu.children.length) more.hidden = true;
    }
    observer.takeRecords();
    busy = false;
  }
  var queued = false;
  function queue() {
    if (queued) return;
    queued = true;
    requestAnimationFrame(function () { queued = false; fit(); });
  }
  var observer = new MutationObserver(function () { if (!busy) queue(); });
  observer.observe(bar, { subtree: true, childList: true, characterData: true });
  window.addEventListener('resize', queue);
  // Logos, flags and fonts change widths without a DOM change, so watch every item's size too.
  if (window.ResizeObserver) {
    // What is in the More menu gets its size when the menu opens, and measuring again would close it.
    var sizes = new ResizeObserver(function (seen) { if (!busy && seen.some(function (s) { return !menu.contains(s.target); })) queue(); });
    sizes.observe(bar);
    [].forEach.call(bar.children, function (c) { sizes.observe(c); });
  }
  window.addEventListener('load', queue);
  if (document.fonts && document.fonts.ready) document.fonts.ready.then(queue);
  btn.addEventListener('click', function (e) {
    e.stopPropagation();
    var open = menu.hidden;
    menu.hidden = !open;
    btn.setAttribute('aria-expanded', open ? 'true' : 'false');
  });
  document.addEventListener('click', function (e) { if (!menu.hidden && !more.contains(e.target)) close(); });
  document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !menu.hidden) { close(); btn.focus(); } });
  fit();
})();
/* Film Grain: the same switch as the app's theme menu and KillerTools, on the family Alt+Shift+G chord.
   On by default; off sets data-grain="off", which empties --grain on every grained surface. */
(function () {
  'use strict';
  var root = document.documentElement;
  var KEY = 'film-grain';
  var LABELS = {
    en: 'Film Grain', bn: 'ফিল্ম গ্রেইন', cs: 'Filmové zrno', de: 'Filmkorn', es: 'Grano de película',
    fr: 'Grain de film', hu: 'Filmszemcse', it: 'Grana pellicola', ja: 'フィルムグレイン',
    kk: 'Пленка түйіршігі', nb: 'Filmkorn', no: 'Filmkorn', pl: 'Ziarno filmowe', pt: 'Granulação de filme',
    ru: 'Зернистость плёнки', sl: 'Filmska zrnatost', tr: 'Film greni', uk: 'Зернистість плівки',
    vi: 'Hạt phim', 'zh-hant': '底片顆粒', 'zh-hans': '胶片颗粒', sv: 'Filmkorn', ko: '필름 그레인',
    ar: 'حبيبات الفيلم', he: 'גרגר פילם', fa: 'دانه فیلم', ur: 'فلمی دانے', hi: 'फ़िल्म ग्रेन', id: 'Butiran Film',
    nl: 'Filmkorrel', th: 'เม็ดฟิล์ม'
  };
  var box = null, text = null;
  function apply(on) {
    root.setAttribute('data-grain', on ? 'on' : 'off');
    if (box) box.checked = on;
  }
  function set(on) {
    apply(on);
    try { localStorage.setItem(KEY, on ? 'on' : 'off'); } catch (e) {}
  }
  function label() {
    var lang = (root.getAttribute('lang') || 'en').toLowerCase();
    if (lang.indexOf('zh') === 0) lang = /hant|tw|hk/.test(lang) ? 'zh-hant' : 'zh-hans';
    else lang = lang.split('-')[0];
    return LABELS[lang] || LABELS.en;
  }
  function localize() {
    if (!text) return;
    text.textContent = label();
    text.parentNode.title = label() + ' (Alt+Shift+G)';
  }
  var saved = 'on';
  try { saved = localStorage.getItem(KEY) || 'on'; } catch (e) {}
  apply(saved !== 'off');

  var group = document.querySelector('.topbar .tgrp');
  if (group) {
    var sep = document.createElement('div');
    sep.className = 'tgrp-sep';
    sep.setAttribute('aria-hidden', 'true');
    var row = document.createElement('label');
    row.className = 'tgrp-grain';
    box = document.createElement('input');
    box.type = 'checkbox';
    box.checked = saved !== 'off';
    box.addEventListener('change', function () { set(box.checked); });
    text = document.createElement('span');
    row.appendChild(box);
    row.appendChild(text);
    group.appendChild(sep);
    group.appendChild(row);
    localize();
    new MutationObserver(localize).observe(root, { attributes: true, attributeFilter: ['lang'] });
  }
  document.addEventListener('keydown', function (e) {
    if (e.altKey && e.shiftKey && !e.ctrlKey && !e.metaKey && e.code === 'KeyG') {
      e.preventDefault();
      if (!e.repeat) set(root.getAttribute('data-grain') === 'off');
    }
  });
})();
