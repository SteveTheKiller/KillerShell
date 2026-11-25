(function () {
  // Screenshot strip: tries screenshots/01.png .. NN.png, drops any that 404, and shows a
  // placeholder until at least one loads. Drop real screenshots into screenshots/ to populate it.
  var descriptions = [
    "KillerShell Trash Polka theme at 125% app size with the tabs along the bottom: a PowerShell script in the editor beside the terminal in its repo.",
    "KillerShell Cyanotic theme with side-by-side panes: a PowerShell terminal on the left and Processes on the right.",
    "KillerShell Light theme with the teal accent: a PowerShell script open in the text editor.",
    "KillerShell Delirium theme with side-by-side panes: Registry Editor on the left and Processes on the right, with fabricated demo data.",
    "KillerShell Greed theme with side-by-side panes and the folder tree: Registry Editor on the left and Processes on the right.",
    "KillerShell Trash Polka theme with the orange accent: Event Viewer stacked above Processes, with the folder tree on the right.",
    "KillerShell Ectoplasm theme with the tabs along the bottom: a network triage PowerShell session stacked above Processes.",
    "KillerShell Black theme with the blue accent: the Storage Analyzer treemap of C:\\Program Files, colored by file type.",
    "KillerShell Dark theme with the magenta accent: a PowerShell script in the editor stacked above the Performance Monitor graphs.",
    "KillerShell 98SE theme showing invoice search results in the details view, with the tabs along the bottom.",
    "KillerShell Blood theme at 125% app size with the tabs along the bottom: a PowerShell script in the editor beside the terminal in its repo.",
    "KillerShell Sepulchre theme showing invoice search results with the file card open on invoice_2026-01.pdf.",
    "KillerShell Trash Polka theme with the purple accent: Event Viewer stacked above Registry Editor.",
    "KillerShell Decay theme: the About dialog with the version, publisher, signing thumbprint and EXE SHA-256, over the Demo profile folder.",
    "KillerShell Mourning theme with stacked panes: invoice search results above the Documents folder in the details view.",
    "KillerShell Malaise theme: a PowerShell terminal running a network triage session.",
    "KillerShell Trash Polka theme with side-by-side panes: the Performance Monitor wrapped to a narrow pane beside This PC with drive usage bars."
  ];
  var MAX = descriptions.length;
  var sbThumbs = document.getElementById('sbThumbs');
  var empty = sbThumbs.querySelector('.sb-empty');
  var lightbox = document.getElementById('lightbox');
  var lightboxImg = document.getElementById('lightboxImg');
  var lightboxCaption = document.getElementById('lightboxCaption');
  var lightboxClose = document.getElementById('lightboxClose');
  var lastLightboxTrigger = null;
  var lightboxBackground = [];
  var loaded = 0;

  function openLightbox(src, description, trigger) {
    if (!lightbox.classList.contains('show')) {
      lightboxBackground = Array.from(document.body.children).filter(function (element) {
        return element !== lightbox && !/^(SCRIPT|STYLE|LINK)$/.test(element.tagName);
      }).map(function (element) {
        var previous = element.inert;
        element.inert = true;
        return { element: element, previous: previous };
      });
    }
    lastLightboxTrigger = trigger;
    lightboxImg.src = src;
    lightboxImg.dataset.englishDescription = trigger.dataset.englishDescription || description;
    lightboxImg.alt = description;
    lightboxImg.title = description;
    lightboxCaption.textContent = description;
    lightbox.setAttribute('aria-hidden', 'false');
    lightbox.inert = false;
    lightbox.classList.add('show');
    lightboxClose.focus();
  }
  function closeLightbox() {
    if (!lightbox.classList.contains('show')) return;
    lightboxBackground.forEach(function (state) { state.element.inert = state.previous; });
    lightboxBackground = [];
    if (lastLightboxTrigger && lastLightboxTrigger.isConnected) lastLightboxTrigger.focus();
    lastLightboxTrigger = null;
    lightbox.inert = true;
    lightbox.classList.remove('show');
    lightbox.setAttribute('aria-hidden', 'true');
  }
  lightbox.addEventListener('click', closeLightbox);
  document.addEventListener('keydown', function (e) {
    if (e.key === 'Tab' && lightbox.classList.contains('show')) {
      lightboxClose.focus();
      e.preventDefault();
    }
    if (e.key === 'Escape' && lightbox.classList.contains('show')) {
      closeLightbox();
      e.preventDefault();
    }
  });

  for (var i = 1; i <= MAX; i++) {
    (function (n) {
      var src = 'screenshots/' + (n < 10 ? '0' + n : '' + n) + '.png?v=1.6.0-6';
      var img = new Image();
      img.onload = function () {
        if (empty) { empty.remove(); empty = null; }
        var b = document.createElement('button');
        var description = descriptions[n - 1];
        b.className = 'sb-thumb'; b.title = description; b.dataset.idx = n;
        b.setAttribute('aria-label', description);
        b.appendChild(img);
        b.addEventListener('click', function () { openLightbox(src, b.getAttribute('aria-label'), b); });
        // Insert in numeric order regardless of which image finishes loading first.
        var next = null, kids = sbThumbs.children;
        for (var k = 0; k < kids.length; k++) {
          if (kids[k].dataset && +kids[k].dataset.idx > n) { next = kids[k]; break; }
        }
        sbThumbs.insertBefore(b, next);
        if (window.ksLocalizeChrome) window.ksLocalizeChrome();
        loaded++;
        updateFade();
      };
      img.alt = descriptions[n - 1];
      img.title = descriptions[n - 1];
      img.src = src;
    })(i);
  }

  // Fade the bottom of the strip while it overflows and isn't scrolled to the last shot,
  // matching the app sidebar (no fade once the last screenshot is in view).
  var fadeTop = document.querySelector('.sb-fade-top');
  var fadeBottom = document.querySelector('.sb-fade-bottom');
  function updateFade() {
    var scrolledDown = sbThumbs.scrollTop > 2;
    var more = sbThumbs.scrollHeight - sbThumbs.clientHeight - sbThumbs.scrollTop > 2;
    if (fadeTop) fadeTop.classList.toggle('on', scrolledDown);
    if (fadeBottom) fadeBottom.classList.toggle('on', more);
  }
  sbThumbs.addEventListener('scroll', updateFade, { passive: true });
  window.addEventListener('resize', updateFade);
  updateFade();
})();
