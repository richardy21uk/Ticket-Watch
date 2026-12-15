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
  var DATEISH = /^(?:\d{1,4}[\/.\-]\d{1,2}(?:[\/.\-]\d{1,4})?\.?|[^\s\d]{3,12}\.? \d{1,2}(?:, \d{4})?|\d{1,2}\.? [^\s\d]{3,12}\.?(?: \d{4})?|(?:\d{4}\s*[年년.]\s*)?\d{1,2}\s*[月월.]\s*\d{1,2}\s*[日일.]?)(?:,? \d{1,2}:\d{2}.*)?$/;
  var AGO = /\bago\b|назад|тому|önce|前$|전$|\bfa$|temu|geleden|\bvor\b|il y a|\bhace\b|\bhá\b/i;
  function looksLikeTitle(s) {
    var wordy = s.split(' ').length >= 3 || (NOSPACE.test(s) && s.length >= 6);   // CJK/Thai titles have no spaces
    return s.length >= (NOSPACE.test(s) ? 6 : 8) && s.length <= 120 && wordy && !DATEISH.test(s) && !AGO.test(s) && !statusRe.test(s) && !ERRORISH.test(s);
  }
  // a site's error banner, not a ticket (a ticket titled "Error 51 when I log in" is still a title); the list comes from TicketParser.ErrorPattern
  var ERRORISH = cfg.errorRe ? new RegExp(cfg.errorRe, 'i') : /an error (?:has )?occurred|try again|something went wrong/i;
  var HEADERWORD = /^(status|state|ticket status|request status|estado|statut|stato|zustand|statusu?|статус|стан|durum|stav|tila|tilstand|ステータス|状態|상태|状态|狀態|trạng thái|สถานะ|الحالة)$/i;
  var NOSPACE = /[\u3040-\u30ff\u3400-\u9fff\uf900-\ufaff\u0e00-\u0e7f]/;   // Japanese, Chinese, Thai: no spaces between words
  var ROWTAG = /^(TR|LI|A|ARTICLE)$/, ROWROLE = /^(row|listitem|article)$/;
  function countIn(el, list) { var c = 0; for (var i = 0; i < list.length; i++) if (el.contains(list[i])) c++; return c; }
  // a section with headings or column titles (like "STATUS") is bigger than one ticket's row
  function hasHeading(el) {
    if (el.querySelector && el.querySelector('h1,h2,th,[role=columnheader]')) return true;   // h3+ can be a card's own title
    var all = el.getElementsByTagName ? el.getElementsByTagName('*') : [];
    for (var i = 0; i < all.length && i < 400; i++)
      if (!all[i].children.length && HEADERWORD.test(clean(all[i].textContent))) return true;
    return false;
  }
  // climb from a status leaf to its ticket's row: stop at a real row (table row, list item, link),
  // before a section with headings or column titles, before another ticket's status, or when it gets long
  function rowOf(el, markers) {
    var row = el;
    for (var d = 0; d < 12 && row.parentElement && row.parentElement !== document.body; d++) {
      if (row !== el && (ROWTAG.test(row.tagName) || ROWROLE.test(row.getAttribute && row.getAttribute('role') || ''))) break;
      var p = row.parentElement;
      if (countIn(p, markers) > 1 || (p.textContent || '').length > 1500 || hasHeading(p)) break;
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
    // no ticket number: use the row's title - the phrase of 3+ words nearest the status
    // (a label like "Steam Support" isn't a title, and an error message never is)
    var si = cells.indexOf(sl[j].s), best = -1;
    if (!key) for (var k = 0; k < cells.length; k++)
      if (k !== si && looksLikeTitle(cells[k]) && (best < 0 || Math.abs(k - si) < Math.abs(best - si))) best = k;
    if (!key && best >= 0) key = cells[best].slice(0, 60);
    if (!key) for (var k2 = 0; k2 < cells.length; k2++) if (k2 !== si && cells[k2].length > 2 && !ERRORISH.test(cells[k2])) { key = cells[k2].slice(0, 60); break; }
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
