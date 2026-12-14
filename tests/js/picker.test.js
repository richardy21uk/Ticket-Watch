const { JSDOM } = require('jsdom');
const fs = require('fs');
const pick = fs.readFileSync('../../src/pick.js', 'utf8');
const grab = fs.readFileSync('../../src/grab.js', 'utf8');
const cfg = JSON.parse(process.env.TW_CFG || fs.readFileSync('cfg.json', 'utf8'));
const html = `<html><body><div id="app-12345678"><main><div class="t"><span>Your appeal</span><span>Under consideration</span></div>
<div class="t"><span>Other</span><span>Done</span></div></main></div></body></html>`;
const dom = new JSDOM(html, { url: 'https://example.com/', runScripts: 'outside-only' });
const w = dom.window;
if (!w.CSS) w.CSS = {}; if (!w.CSS.escape) w.CSS.escape = s => s.replace(/[^a-zA-Z0-9_-]/g, c => '\\' + c);
console.log('start:', w.eval(pick));
const target = w.document.querySelectorAll('.t')[1].children[1];          // "Done"
target.dispatchEvent(new w.MouseEvent('click', { bubbles: true, cancelable: true }));
const p = w.__twPick; console.log('picked:', JSON.stringify(p));
console.log('overlay removed:', !w.document.body.innerHTML.includes('TicketWatch: click'));
// the saved path must find the same element when the page is read later
target.textContent = 'Answered';
const out = JSON.parse(w.eval(grab.split('__CFG__').join(JSON.stringify(Object.assign({}, cfg, { pick: p.path })))));
console.log('re-read via path:', JSON.stringify(out.pick));
// Esc cancels
w.eval(pick); w.document.dispatchEvent(new w.KeyboardEvent('keydown', { key: 'Escape' })); console.log('esc:', JSON.stringify(w.__twPick));

const ok = p.text === 'Done' && out.pick.found && out.pick.text === 'Answered' && w.__twPick && w.__twPick.cancel === true;
console.log(ok ? 'all picker tests passed' : 'picker tests FAILED');
process.exit(ok ? 0 : 1);
