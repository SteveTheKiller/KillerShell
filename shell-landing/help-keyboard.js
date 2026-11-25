/* Visual keyboard map, ported from KillerShell/Shell/KeyboardMapOverlay.cs. The row/key layout is
   KbRows from that file; the bindings are KsAll from Shell/ShortcutsOverlay.cs, which is the one
   table both of the app's own views read. The board draws one SCOPE at a time, the way the app
   draws the scope of the tab you are on, and resolves it the same way KbLit does: the scope's own
   bindings take their keycaps first and Everywhere fills whatever is left. Category colors are the
   KsCat* hex values from Themes/Dark.xaml (see the --kc-* variables above), not re-picked. */
(function(){
  var U = 42; // px per key unit (KeyboardMapOverlay.cs uses 46 in-app; 42 fits the page width)

  var KB_ROWS = [
    [["Esc","Esc",1],["","",0.8],["F1","F1",1],["F2","F2",1],["F3","F3",1],["F4","F4",1],["","",0.6],
     ["F5","F5",1],["F6","F6",1],["F7","F7",1],["F8","F8",1],["","",0.6],
     ["F9","F9",1],["F10","F10",1],["F11","F11",1],["F12","F12",1]],
    [["Grave","`",1],["D1","1",1],["D2","2",1],["D3","3",1],["D4","4",1],["D5","5",1],["D6","6",1],
     ["D7","7",1],["D8","8",1],["D9","9",1],["D0","0",1],["Minus","-",1],["Equals","=",1],["Back","⌫",2],
     ["","",0.6],["Ins","Ins",1],["Home","Home",1],["PgUp","PgUp",1]],
    [["Tab","Tab",1.5],["Q","Q",1],["W","W",1],["E","E",1],["R","R",1],["T","T",1],["Y","Y",1],["U","U",1],
     ["I","I",1],["O","O",1],["P","P",1],["LBr","[",1],["RBr","]",1],["Bslash","\\",1.5],
     ["","",0.6],["Del","Del",1],["End","End",1],["PgDn","PgDn",1]],
    [["Caps","Caps",1.8],["A","A",1],["S","S",1],["D","D",1],["F","F",1],["G","G",1],["H","H",1],["J","J",1],
     ["K","K",1],["L","L",1],["Semi",";",1],["Quote","'",1],["Enter","Enter",2.2]],
    [["Shift","Shift",2.3],["Z","Z",1],["X","X",1],["C","C",1],["V","V",1],["B","B",1],["N","N",1],["M","M",1],
     ["Comma",",",1],["Period",".",1],["Slash","/",1],["RShift","Shift",2.7],
     ["","",1.6],["Up","↑",1]],
    [["Ctrl","Ctrl",1.5],["Win","Win",1.2],["Alt","Alt",1.5],["Space","",6.8],["RAlt","Alt",1.5],["Menu","☰",1],["RCtrl","Ctrl",1.5],
     ["","",0.6],["Left","←",1],["Down","↓",1],["Right","→",1]]
  ];

  // Both shortcut views read the generated app registry.
  var KB_SCOPES = {};
  function guideLanguage() {
    var lang = document.documentElement.getAttribute('lang') || 'en';
    return lang === 'zh-Hant' ? 'zh' : lang === 'zh-Hans' ? 'zh-cn' : lang;
  }
  function guideText(value) { return value && (value[guideLanguage()] || value.en) || ''; }
  function updateBindings() {
    KB_SCOPES = {};
    window.KS_SHORTCUTS.forEach(function (row) {
      var scope = row.scope.toLowerCase(), category = row.category.toLowerCase();
      var layers = KB_SCOPES[scope] || (KB_SCOPES[scope] = {});
      var caps = layers[row.layer] || (layers[row.layer] = {});
      row.caps.forEach(function (id) { caps[id] = [category, guideText(row.label), guideText(row.label)]; });
    });
  }
  updateBindings();

  // Performance has no scoped shortcuts and uses the global bindings.
  var SCOPES = [["global","EVERYWHERE"],["files","FILE BROWSER"],["terminal","TERMINAL"],
                ["editor","EDITOR"],["processes","PROCESSES/SERVICES"],["events","EVENT VIEWER"],
                ["registry","REGISTRY EDITOR"],["storage","STORAGE ANALYZER"]];
  var SCOPE_LABEL = {};
  SCOPES.forEach(function(s){ SCOPE_LABEL[s[0]] = s[1]; });

  var LAYERS = [["base","BASE"],["ctrl","CTRL"],["ctrlshift","CTRL+SHIFT"],["shift","SHIFT"],["alt","ALT"],["altshift","ALT+SHIFT"],["ctrlalt","CTRL+ALT"],["ctrlaltshift","CTRL+ALT+SHIFT"]];
  var LAYER_MODS = { base:[], ctrl:["Ctrl","RCtrl"], ctrlshift:["Ctrl","RCtrl","Shift","RShift"],
                      shift:["Shift","RShift"], alt:["Alt","RAlt"], altshift:["Alt","RAlt","Shift","RShift"],
                      ctrlalt:["Ctrl","RCtrl","Alt","RAlt"], ctrlaltshift:["Ctrl","RCtrl","Alt","RAlt","Shift","RShift"] };
  var CAT_LABEL = { search:"SEARCH", nav:"NAVIGATION", tabs:"TABS", view:"VIEW", file:"FILE", edit:"EDITING", help:"HELP" };

  var kbBuilt = false, curLayer = "base", curScope = "global", curLit = {};
  var keyEls = {}, detailEl, layerBtns = {}, scopeBtns = {};
  function uiText(key, fallback) {
    var dictionary = window.I18N && window.I18N[guideLanguage()];
    return dictionary && dictionary[key] || fallback;
  }
  function detailHint() { return uiText('site_kb_detail_hint', 'Hover a highlighted key to see its action.'); }
  function localizeKeyboard() {
    updateBindings();
    Object.keys(window.KS_SHORTCUT_META.scopes).forEach(function (scope) {
      SCOPE_LABEL[scope.toLowerCase()] = guideText(window.KS_SHORTCUT_META.scopes[scope]);
    });
    Object.keys(window.KS_SHORTCUT_META.categories).forEach(function (category) {
      CAT_LABEL[category.toLowerCase()] = guideText(window.KS_SHORTCUT_META.categories[category]);
    });
    if (!kbBuilt) return;
    Object.keys(scopeBtns).forEach(function (scope) { scopeBtns[scope].textContent = SCOPE_LABEL[scope]; });
    layerBtns.base.textContent = uiText('site_kb_base', 'BASE');
    document.querySelector('#kbScopes .kb-hint').textContent = uiText('site_kb_scope_hint', 'The board shows one tab at a time.');
    document.querySelector('#kbLayers .kb-hint').textContent = uiText('site_kb_layer_hint', 'Hold Ctrl, Shift or Alt to preview that layer.');
    paintBoard();
  }

  // The scope's own bindings are laid down first and Everywhere fills only the caps they left, so
  // a scoped binding wins its key outright. Same resolution as KbLit in KeyboardMapOverlay.cs.
  function litMap(scope, layer){
    var lit = {}, own = (KB_SCOPES[scope] || {})[layer] || {}, k;
    for (k in own) lit[k] = { b: own[k], scoped: scope !== "global" };
    if (scope !== "global") {
      var g = KB_SCOPES.global[layer] || {};
      for (k in g) if (!(k in lit)) lit[k] = { b: g[k], scoped: false };
    }
    return lit;
  }

  function buildScopeButtons(){
    var host = document.getElementById('kbScopes');
    SCOPES.forEach(function(s){
      var b = document.createElement('button');
      b.type = 'button'; b.textContent = s[1];
      b.addEventListener('click', function(){ setScope(s[0]); });
      scopeBtns[s[0]] = b;
      host.appendChild(b);
    });
    var hint = document.createElement('span');
    hint.className = 'kb-hint';
    hint.textContent = 'the board draws one tab at a time';
    host.appendChild(hint);
  }

  function buildLayerButtons(){
    var host = document.getElementById('kbLayers');
    LAYERS.forEach(function(l){
      var b = document.createElement('button');
      b.type = 'button'; b.textContent = l[1];
      b.addEventListener('click', function(){ setLayer(l[0]); });
      layerBtns[l[0]] = b;
      host.appendChild(b);
    });
    var hint = document.createElement('span');
    hint.className = 'kb-hint';
    hint.textContent = 'each tab previews that modifier layer';
    host.appendChild(hint);
  }

  function buildBoard(){
    var board = document.getElementById('kbBoard');
    KB_ROWS.forEach(function(row){
      var r = document.createElement('div');
      r.className = 'kb-row';
      row.forEach(function(k){
        var id = k[0], cap = k[1], w = k[2];
        var el = document.createElement('div');
        el.className = 'kb-key' + (id ? '' : ' spacer');
        el.style.width = (U * w - 4) + 'px';
        if (id) {
          var capEl = document.createElement('div');
          capEl.textContent = cap;
          el.appendChild(capEl);
          var actEl = document.createElement('div');
          actEl.className = 'act';
          var barEl = document.createElement('div');
          barEl.className = 'bar';
          el.appendChild(actEl);
          el.appendChild(barEl);
          el.addEventListener('mouseenter', function(){ showDetail(id); });
          el.addEventListener('mouseleave', function(){ detailEl.textContent = detailHint(); });
          keyEls[id] = { el: el, act: actEl, bar: barEl };
        }
        r.appendChild(el);
      });
      board.appendChild(r);
    });
  }

  function showDetail(id){
    var e = curLit[id];
    if (!e) { detailEl.textContent = detailHint(); return; }
    // A scoped binding names its tab here as well as on the button row above the board: the row
    // says what the board as a whole is showing, this says which key under the pointer is the one
    // that only exists on that tab.
    detailEl.textContent = (e.scoped ? SCOPE_LABEL[curScope] + ' :: ' : '') + CAT_LABEL[e.b[0]] + ' :: ' + e.b[2];
  }

  function paintBoard(){
    curLit = litMap(curScope, curLayer);
    Object.keys(keyEls).forEach(function(id){
      var k = keyEls[id], e = curLit[id], b = e && e.b;
      if (b) {
        var color = 'var(--kc-' + b[0] + ')';
        k.el.classList.add('bound');
        k.el.style.borderColor = color;
        k.act.textContent = b[1];
        k.act.style.color = color;
        k.bar.style.background = color;
      } else {
        k.el.classList.remove('bound');
        k.el.style.borderColor = '';
        k.act.textContent = '';
        k.bar.style.background = '';
      }
    });
    var mods = LAYER_MODS[curLayer];
    ["Ctrl","RCtrl","Shift","RShift","Alt","RAlt"].forEach(function(m){
      if (keyEls[m]) keyEls[m].el.classList.toggle('mod-on', mods.indexOf(m) >= 0);
    });
    Object.keys(layerBtns).forEach(function(l){ layerBtns[l].classList.toggle('on', l === curLayer); });
    Object.keys(scopeBtns).forEach(function(s){ scopeBtns[s].classList.toggle('on', s === curScope); });
    detailEl.textContent = detailHint();
  }

  function setLayer(layer){ curLayer = layer; paintBoard(); }
  function setScope(scope){ curScope = scope; paintBoard(); }

  function buildKeyboard(){
    if (kbBuilt) return;
    kbBuilt = true;
    detailEl = document.getElementById('kbDetail');
    buildScopeButtons();
    buildLayerButtons();
    buildBoard();
    localizeKeyboard();
  }

  var listBtn = document.getElementById('ksListBtn'), kbBtn = document.getElementById('ksKbBtn');
  var listView = document.getElementById('ksListView'), kbView = document.getElementById('ksKbView');
  if (listBtn && kbBtn) {
    listBtn.addEventListener('click', function(){
      listBtn.classList.add('on'); kbBtn.classList.remove('on');
      listView.style.display = ''; kbView.style.display = 'none';
    });
    kbBtn.addEventListener('click', function(){
      kbBtn.classList.add('on'); listBtn.classList.remove('on');
      listView.style.display = 'none'; kbView.style.display = '';
      buildKeyboard();
    });
  }
  localizeKeyboard();
  window.addEventListener('ks-language-changed', localizeKeyboard);
})();
