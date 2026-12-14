const { JSDOM } = require('jsdom');
const fs = require('fs');
const src = fs.readFileSync('../../src/outline.js', 'utf8');
const cfg = JSON.parse(process.env.TW_CFG || fs.readFileSync('cfg.json', 'utf8'));
const html = `<html lang="en-GB"><body><header class="top">Hi ManicPills <a href="mailto:jo.bloggs@example.com">jo.bloggs@example.com</a></header>
<table class="requests-table"><tr class="row-1234567"><td><a href="/hc/requests/1234567">My account was banned for cheating, I'm Jo Bloggs</a></td>
<td>#1234567</td><td>EU107708348</td><td>14/12/2026</td><td><span class="status-label">Awaiting your reply</span></td></tr></table>
<script>secret()</script></body></html>`;
const dom = new JSDOM(html, { url: 'https://eu.support.blizzard.com/en/tickets/107708348?token=abc', runScripts: 'outside-only' });
const out = JSON.parse(dom.window.eval(src.split('__CFG__').join(JSON.stringify(cfg))));
console.log(JSON.stringify({ host: out.host, path: out.path, lang: out.lang }));
console.log(out.outline);
const all = JSON.stringify(out);
const leaks = ['ManicPills', 'jo.bloggs', 'example.com', 'cheating', 'Jo Bloggs', '1234567', '107708348', 'token', 'secret'].filter(s => all.includes(s));
const keeps = ['Awaiting your reply', 'status-label', 'requests-table', 'AA999999999', '#9999999'].filter(s => !all.includes(s));
console.log(leaks.length ? 'LEAKED: ' + leaks.join(', ') : 'no personal details leaked');
console.log(keeps.length ? 'MISSING: ' + keeps.join(', ') : 'structure + status words kept');
process.exit(leaks.length || keeps.length ? 1 : 0);
