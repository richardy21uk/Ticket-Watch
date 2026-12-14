/* TicketWatch "report a detection problem": a privacy-safe outline of the page's structure.
   Keeps: element names, simple class names, ARIA roles, and status words.
   Masks: every other piece of text (shown only as its length), ticket numbers (shape only, e.g. AA999999999),
   e-mail addresses, numbers, links, ids. The config placeholder at the end is replaced with {statusRe, keyRe}. */
(function (cfg) {
  var statusRe = new RegExp(cfg.statusRe, 'i');
  var keyRe = new RegExp('^(?:' + cfg.keyRe + ')$');
  var SKIP = /^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE|SVG|PATH|IFRAME|META|LINK|IMG|VIDEO|AUDIO|CANVAS|INPUT|TEXTAREA)$/;
  var lines = [], maxLines = 700;

  function shape(s) { return s.replace(/[A-Za-z]/g, 'A').replace(/\d/g, '9'); }
  function mask(s) {
    s = s.replace(/\s+/g, ' ').trim();
    if (!s) return '';
    if (s.length <= 40 && statusRe.test(s)) return '"' + s + '"';            // status words are what we need to see
    if (s.length <= 30 && keyRe.test(s)) return '<ticket-number ' + shape(s) + '>';
    if (/^[\d\s.,:\/-]+$/.test(s)) return '<number/date>';
    return '<text ' + s.length + ' chars>';
  }
  function classes(el) {
    var c = (el.getAttribute('class') || '').split(/\s+/).filter(function (x) {
      return /^[A-Za-z][\w-]{0,40}$/.test(x) && !/\d{3,}/.test(x) && !/@/.test(x);
    });
    return c.length ? '.' + c.slice(0, 4).join('.') : '';
  }
  function ownText(el) {
    var parts = [];
    for (var n = el.firstChild; n; n = n.nextSibling) if (n.nodeType === 3) { var m = mask(n.nodeValue); if (m) parts.push(m); }
    return parts.join(' ');
  }
  function walk(el, depth) {
    if (lines.length >= maxLines || depth > 30) return;
    if (SKIP.test(el.tagName)) return;
    var role = el.getAttribute('role');
    var line = new Array(depth + 1).join('  ') + el.tagName.toLowerCase() + classes(el) + (role ? '[role=' + role.replace(/[^\w-]/g, '') + ']' : '');
    var t = ownText(el);
    if (t) line += '  ' + t;
    lines.push(line);
    for (var c = el.firstElementChild; c; c = c.nextElementSibling) walk(c, depth + 1);
  }
  if (document.body) walk(document.body, 0);
  if (lines.length >= maxLines) lines.push('... (outline cut at ' + maxLines + ' lines)');
  return JSON.stringify({
    host: location.host,
    path: location.pathname.replace(/\d{3,}/g, '#').replace(/[^\/]{40,}/g, '<long>'),
    lang: (document.documentElement.getAttribute('lang') || '').slice(0, 10),
    outline: lines.join('\n')
  });
})(__CFG__)
