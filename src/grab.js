/* TicketWatch page reader. The config placeholder at the end is replaced with {statusRe, keyRe, idRe, pick} before running.
   Returns JSON: {u: url, t: page text, statusRows: [{key, status, cells}], idRows: [{id, cells}], pick: {found, text}} */
(function (cfg) {
  var statusRe = new RegExp(cfg.statusRe, 'i');
  var keyRe = new RegExp(cfg.keyRe);
  var idRe = cfg.idRe ? new RegExp('^(?:' + cfg.idRe + ')$') : null;
  var idAny = cfg.idRe ? new RegExp(cfg.idRe, 'g') : null;
  var SKIP = /^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE|SELECT|OPTION|BUTTON|INPUT|TEXTAREA|LABEL|NAV|HEADER|FOOTER)$/;
  var SKIP_ROLE = /^(button|menuitem|option|tab|navigation|menu|listbox|combobox|banner|contentinfo)$/;

  function clean(s) { return (s || '').replace(/\s+/g, ' ').trim(); }
  function skipped(el) {
    for (var e = el; e && e !== document.body; e = e.parentElement) {
      if (SKIP.test(e.tagName)) return true;
      var r = e.getAttribute && e.getAttribute('role');
      if (r && SKIP_ROLE.test(r)) return true;
      if (e.hidden || (e.getAttribute && e.getAttribute('aria-hidden') === 'true')) return true;
      if (e.style && e.style.display === 'none') return true;
    }
    return false;
  }
  function texts(el) {
    var out = [], w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT, null, false), n;
    while ((n = w.nextNode())) {
      var p = n.parentElement;
      if (p && /^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE)$/.test(p.tagName)) continue;
      var s = clean(n.nodeValue);
      if (s) out.push(s);
    }
    return out;
  }
  function leaves() {
    var out = [], all = document.body ? document.body.getElementsByTagName('*') : [];
    for (var i = 0; i < all.length; i++) {
      var el = all[i];
      if (el.children.length) continue;
      var s = clean(el.textContent);
      if (s && s.length <= 60) out.push({ el: el, s: s });
    }
    return out;
  }
  var DATEISH = /^(?:\d{1,4}[\/.\-]\d{1,2}(?:[\/.\-]\d{1,4})?|[A-Za-z]{3,9}\.? \d{1,2}(?:, \d{4})?|\d{1,2} [A-Za-z]{3,9}\.?(?: \d{4})?)(?:,? \d{1,2}:\d{2}.*)?$/;
  function looksLikeTitle(s) {
    return s.length >= 8 && s.length <= 120 && s.split(' ').length >= 3 && !DATEISH.test(s) && !/\bago\b/i.test(s) && !statusRe.test(s);
  }
  function countIn(el, list) { var c = 0; for (var i = 0; i < list.length; i++) if (el.contains(list[i])) c++; return c; }
  // climb from a leaf to the largest ancestor that contains only this one marker = its row
  function rowOf(el, markers) {
    var row = el;
    for (var d = 0; d < 12 && row.parentElement && row.parentElement !== document.body; d++) {
      var p = row.parentElement;
      if (countIn(p, markers) > 1 || (p.textContent || '').length > 3000) break;
      row = p;
    }
    return row;
  }

  var L = leaves();
  var result = { u: location.href, t: document.body ? document.body.innerText || document.body.textContent || '' : '', statusRows: [], idRows: [], pick: null };

  // 1) status-anchored rows: any short element whose whole text is a status word
  var sl = [];
  for (var i = 0; i < L.length; i++) if (statusRe.test(L[i].s) && !skipped(L[i].el)) sl.push(L[i]);
  var markers = sl.map(function (x) { return x.el; }), usedKeys = {};
  for (var j = 0; j < sl.length; j++) {
    var row = rowOf(sl[j].el, markers), cells = texts(row), key = null;
    var m = cells.join(' | ').match(keyRe);   // join pieces with a separator so words don't run together
    if (m) key = m[0];
    // no ticket number: use the row's title - the first phrase of 3+ words (a label like "Steam Support" isn't a title)
    if (!key) for (var k = 0; k < cells.length; k++) if (cells[k] !== sl[j].s && looksLikeTitle(cells[k])) { key = cells[k].slice(0, 60); break; }
    if (!key) for (var k2 = 0; k2 < cells.length; k2++) if (cells[k2] !== sl[j].s && cells[k2].length > 2) { key = cells[k2].slice(0, 60); break; }
    if (!key) key = 'Ticket';
    var base = key, n = 2;
    while (usedKeys[key]) key = base + ' (' + (n++) + ')';
    usedKeys[key] = 1;
    result.statusRows.push({ key: key, status: sl[j].s, cells: cells });
  }

  // 2) id-anchored rows (only when the site profile knows its ticket number format)
  if (idRe) {
    var seen = {};
    for (var q = 0; q < L.length; q++) {
      var s = L[q].s;
      if (!idRe.test(s) || seen[s] || skipped(L[q].el)) continue;
      seen[s] = 1;
      var r = L[q].el;
      for (var d = 0; d < 12 && r.parentElement && r.parentElement !== document.body; d++) {
        var pt = r.parentElement.textContent || '', ids = pt.match(idAny) || [], u = {}, c = 0;
        for (var z = 0; z < ids.length; z++) if (!u[ids[z]]) { u[ids[z]] = 1; c++; }
        if (c > 1 || pt.length > 3000) break;
        r = r.parentElement;
      }
      result.idRows.push({ id: s, cells: texts(r) });
    }
  }

  // 3) a status the user pointed at
  if (cfg.pick) {
    var el = null;
    try { el = document.querySelector(cfg.pick); } catch (e) { el = null; }
    result.pick = el ? { found: true, text: clean(el.innerText || el.textContent).slice(0, 120) } : { found: false, text: '' };
  }
  return JSON.stringify(result);
})(__CFG__)
