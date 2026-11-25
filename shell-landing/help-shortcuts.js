/* Replace the checked-in fallback with the table generated from the app's KsAll source. */
(function () {
  var host = document.getElementById('ksListView'), rows = window.KS_SHORTCUTS, meta = window.KS_SHORTCUT_META || {};
  if (!host || !Array.isArray(rows)) return;
  var scopeOrder = ['Global','Files','Terminal','Editor','Processes','Events','Registry','Storage'];
  var catOrder = ['Search','Nav','Tabs','View','File','Edit','Help'];
  function localized(value, lang) { return value && (value[lang] || value.en) || ''; }
  function render(lang) {
   var listButton = document.getElementById('ksListBtn'), keyboardButton = document.getElementById('ksKbBtn');
   if (listButton) listButton.textContent = localized(meta.views && meta.views.List, lang) || 'LIST';
   if (keyboardButton) keyboardButton.textContent = localized(meta.views && meta.views.Keyboard, lang) || 'KEYBOARD';
   host.textContent = '';
   scopeOrder.forEach(function (scope) {
    var scoped = rows.filter(function (r) { return r.scope === scope && r.keys; });
    if (!scoped.length) return;
    var heading = document.createElement('h3'); heading.className = 'kbd-scope';
    heading.textContent = localized(meta.scopes && meta.scopes[scope], lang) || scope; host.appendChild(heading);
    var cols = document.createElement('div'); cols.className = 'kbd-cols';
    var col = document.createElement('div'); col.className = 'kbd-col'; cols.appendChild(col);
    catOrder.forEach(function (cat) {
      var grouped = scoped.filter(function (r) { return r.category === cat; });
      if (!grouped.length) return;
      var group = document.createElement('div'); group.className = 'kbd-group';
      var title = document.createElement('h4'); title.textContent = localized(meta.categories && meta.categories[cat], lang).toUpperCase() || cat.toUpperCase();
      group.appendChild(title);
      grouped.forEach(function (binding) {
        var row = document.createElement('div'); row.className = 'kbd-row';
        var key = document.createElement('span'); key.className = 'k'; key.textContent = binding.keys;
        var desc = document.createElement('span'); desc.className = 'd'; desc.textContent = localized(binding.label, lang);
        row.appendChild(key); row.appendChild(desc); group.appendChild(row);
      });
      col.appendChild(group);
    });
    host.appendChild(cols);
   });
  }
  function currentLanguage() {
    var lang = document.documentElement.getAttribute('lang') || 'en';
    return lang === 'zh-Hant' ? 'zh' : lang === 'zh-Hans' ? 'zh-cn' : lang;
  }
  render(currentLanguage());
  window.addEventListener('ks-language-changed', function (e) { render(e.detail && e.detail.lang || currentLanguage()); });
})();
