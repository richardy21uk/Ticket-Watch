/* "Point at the status": highlights what's under the mouse; a click records it in window.__twPick
   as {path, text}. Esc cancels (window.__twPick = {cancel: true}). */
(function () {
  if (window.__twPicking) return 'already';
  window.__twPicking = true;
  window.__twPick = null;
  var box = document.createElement('div');
  box.style.cssText = 'position:fixed;pointer-events:none;z-index:2147483647;border:3px solid #ff8c00;background:rgba(255,140,0,.15);border-radius:4px;transition:all .05s';
  var tip = document.createElement('div');
  tip.textContent = 'TicketWatch: click the ticket STATUS you want to watch  (Esc to cancel)';
  tip.style.cssText = 'position:fixed;top:8px;left:50%;transform:translateX(-50%);z-index:2147483647;background:#ff8c00;color:#fff;font:bold 14px Segoe UI,sans-serif;padding:8px 14px;border-radius:6px;box-shadow:0 2px 8px rgba(0,0,0,.3)';
  document.body.appendChild(box);
  document.body.appendChild(tip);

  function clean(s) { return (s || '').replace(/\s+/g, ' ').trim(); }
  function stableId(id) { return id && !/\d{4,}|[0-9a-f]{8}-|^[a-z]{1,3}\d|:/.test(id); }
  function pathOf(el) {
    var parts = [];
    for (var e = el; e && e.nodeType === 1 && e !== document.body; e = e.parentElement) {
      if (stableId(e.id) && document.querySelectorAll('#' + CSS.escape(e.id)).length === 1) {
        parts.unshift('#' + CSS.escape(e.id));
        return parts.join(' > ');
      }
      var tag = e.tagName.toLowerCase(), i = 1;
      for (var s = e.previousElementSibling; s; s = s.previousElementSibling) if (s.tagName === e.tagName) i++;
      parts.unshift(tag + ':nth-of-type(' + i + ')');
    }
    parts.unshift('body');
    return parts.join(' > ');
  }
  function target(ev) {
    var el = ev.target;
    // prefer the smallest element that has text
    while (el && el !== document.body && !clean(el.innerText || el.textContent)) el = el.parentElement;
    return el;
  }
  function move(ev) {
    var el = target(ev);
    if (!el || el === document.body) return;
    var r = el.getBoundingClientRect();
    box.style.left = (r.left - 3) + 'px'; box.style.top = (r.top - 3) + 'px';
    box.style.width = (r.width + 6) + 'px'; box.style.height = (r.height + 6) + 'px';
  }
  function done(v) {
    document.removeEventListener('mousemove', move, true);
    document.removeEventListener('click', click, true);
    document.removeEventListener('keydown', key, true);
    box.remove(); tip.remove();
    window.__twPicking = false;
    window.__twPick = v;
  }
  function click(ev) {
    ev.preventDefault(); ev.stopPropagation();
    var el = target(ev);
    if (!el || el === document.body) return;
    done({ path: pathOf(el), text: clean(el.innerText || el.textContent).slice(0, 120) });
  }
  function key(ev) { if (ev.key === 'Escape') { ev.preventDefault(); done({ cancel: true }); } }
  document.addEventListener('mousemove', move, true);
  document.addEventListener('click', click, true);
  document.addEventListener('keydown', key, true);
  return 'picking';
})()
