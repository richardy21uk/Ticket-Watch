const { JSDOM } = require('jsdom');
const fs = require('fs');
const grabSrc = fs.readFileSync('../../src/grab.js', 'utf8');
// mirror of C# patterns (kept in sync by the C# test that prints them)
const cfgBase = JSON.parse(process.env.TW_CFG || fs.readFileSync('cfg.json', 'utf8'));
const banner = `<div class="alerts"><div>World of Warcraft Missing Pouch of Violet Dust Toy</div><div>Breaking News Weekly Maintenance Schedule</div></div>`;
const pages = {
 blizzardTable: [`<body><nav>Support home <a>My tickets</a> <span>New</span></nav>${banner}<h1>My Active Tickets</h1><table><tr><th>Issue</th><th>Product</th><th>Status</th><th>Last Update</th></tr>
<tr><td><div>Appeal ban or suspension</div><div>EU107708348</div></td><td><img></td><td><span>Opened</span></td><td>1 week ago</td></tr>
<tr><td><div>Appeal ban or suspension</div><div>EU107665461</div></td><td><img></td><td><span>Resolved</span></td><td>1 week ago</td></tr></table></body>`, "[A-Z]{2}\\d{6,}"],
 blizzardDivs: [`<body>${banner}<div class="list"><a class="row"><div><p>Appeal ban or suspension</p><small>EU107708348</small></div><div><b>Opened</b></div><div>1 week ago</div></a>
<a class="row"><div><p>Appeal ban or suspension</p><small>EU107665461</small></div><div><b>Resolved</b></div><div>1 week ago</div></a></div></body>`, "[A-Z]{2}\\d{6,}"],
 zendesk: [`<body><header><a>Submit a request</a><span>Open</span></header><h1>My requests</h1>
<select id="request-status-select"><option>Any</option><option>Open</option><option>Awaiting your reply</option><option>Solved</option></select>
<table class="requests-table"><thead><tr><th>Subject</th><th>Id</th><th>Created</th><th>Last activity</th><th>Status</th></tr></thead><tbody>
<tr><td><a href="/hc/requests/1234567">Account banned by mistake</a></td><td>#1234567</td><td>3 days ago</td><td>1 day ago</td><td><span class="status-label">Awaiting your reply</span></td></tr>
<tr><td><a href="/hc/requests/1230000">Refund question</a></td><td>#1230000</td><td>2 weeks ago</td><td>1 week ago</td><td><span class="status-label">Solved</span></td></tr>
</tbody></table></body>`, null],
 eaCases: [`<body><h1>My cases</h1><div class="case"><h3>Missing rewards</h3><p>Case number: 253361987</p><p>Status: <span>Waiting for player</span></p><button>Resume</button></div>
<div class="case"><h3>Account access</h3><p>Case number: 253300011</p><p>Status: <span>New</span></p></div></body>`, null],
 steamList: [`<body><div class="help_request_row"><div class="help_request_title">Account recovery</div><div class="help_request_id">HT-ABCD-1234-EF56</div><div class="help_request_status">Waiting on Steam Support</div></div>
<div class="help_request_row"><div class="help_request_title">Refund</div><div class="help_request_id">HT-ZZZZ-9999-AA11</div><div class="help_request_status">Closed</div></div></body>`, null],
 steamReal: [`<body><div class="help_request_list"><a class="help_request_row" href="/en/tickets/ticket/1234-ABCD-5678"><div>Steam Support</div><div>I am having trouble with Big Picture</div><div>Open</div><div>Dec 15</div></a>
<a class="help_request_row" href="/en/tickets/ticket/9999-ZZZZ-0000"><div>Steam Support</div><div>Refund for a game I bought</div><div>Closed</div><div>Nov 2, 2026</div></a></div></body>`, null],
 steamOneWithError: [`<body><div class="page_content"><div class="breadcrumbs"><a href="/">Home</a> <span>&gt;</span> <span>Error</span></div>
<div class="error_box"><div>An error occurred trying to handle that request. Please give it another try.</div><a href="#">Try Again</a></div>
<h2>My Recent Help Requests</h2><div class="help_request_list"><div class="hdr"><div>DATE CREATED</div><div>STATUS</div><div>MESSAGE</div></div>
<div class="help_request"><div>Dec 15</div><div>Open</div><div>I am having trouble with Big Picture</div><div>Steam</div></div></div></div></body>`, null],
 russianBlizzard: [`<body><h1>Мои обращения</h1><table><tr><th>Тема</th><th>Номер</th><th>Статус</th><th>Обновлено</th></tr>
<tr><td>Обжалование блокировки аккаунта</td><td>EU107708348</td><td>Открыт</td><td>3 часа назад</td></tr>
<tr><td>Проблема с оплатой</td><td>EU107665461</td><td>Решено</td><td>2 недели назад</td></tr></table></body>`, null],
 japaneseNoSpaces: [`<body><div class="err">エラーが発生しました。もう一度お試しください。</div><h2>お問い合わせ履歴</h2>
<div class="list"><div class="hdr"><div>件名</div><div>ステータス</div></div><div class="row"><div>12月15日</div><div>対応中</div><div>ビッグピクチャーモードで問題が発生しています</div></div></div></body>`, null],
 koreanOne: [`<body><h2>내 문의 내역</h2><ul><li><span>계정 복구 요청이 처리되지 않습니다</span><span>답변 대기 중</span><span>3시간 전</span></li></ul></body>`, null],
 chineseTwo: [`<body><h1>我的工单</h1><ul><li><a href="/t/1">无法登录我的账户</a><span>处理中</span><span>2026年12月15日</span></li>
<li><a href="/t/2">退款申请</a><span>已解决</span><span>12月2日</span></li></ul></body>`, null],
 noIds: [`<body><ul><li><span>Login problem</span> <em>In progress</em></li><li><span>Payment</span> <em>Closed</em></li></ul></body>`, null],
 zendeskDe: [`<body><header><span>Neu</span></header><h1>Meine Anfragen</h1><select><option>Offen</option><option>Gelöst</option></select>
<table><tr><th>Betreff</th><th>ID</th><th>Status</th></tr>
<tr><td>Konto gesperrt</td><td>#7654321</td><td><span>Wartet auf Ihre Antwort</span></td></tr>
<tr><td>Rückerstattung</td><td>#7654000</td><td><span>Gelöst</span></td></tr></table></body>`, null],
 casesFr: [`<body><h1>Mes demandes</h1><ul><li><b>Compte suspendu</b> <i>Dossier 253361111</i> <span>En attente de votre réponse</span></li>
<li><b>Remboursement</b> <i>Dossier 253360000</i> <span>Résolu</span></li></ul></body>`, null],
 pick: [`<body><div id="ticket"><div><span>Your appeal</span><span class="weird">Under consideration by team</span></div></div></body>`, null, "#ticket > div:nth-of-type(1) > span:nth-of-type(2)"],
};
const expected = {
  blizzardTable: 'EU107708348=Opened; EU107665461=Resolved', blizzardDivs: 'EU107708348=Opened; EU107665461=Resolved',
  zendesk: '#1234567=Awaiting your reply; #1230000=Solved', eaCases: '253361987=Waiting for player; 253300011=New',
  steamList: 'HT-ABCD-1234-EF56=Waiting on Steam Support; HT-ZZZZ-9999-AA11=Closed', noIds: 'Login problem=In progress; Payment=Closed',
  russianBlizzard: 'EU107708348=Открыт; EU107665461=Решено',
  japaneseNoSpaces: 'ビッグピクチャーモードで問題が発生しています=対応中',
  koreanOne: '계정 복구 요청이 처리되지 않습니다=답변 대기 중',
  chineseTwo: '无法登录我的账户=处理中; 退款申请=已解决',
  steamOneWithError: 'I am having trouble with Big Picture=Open',
  steamReal: 'I am having trouble with Big Picture=Open; Refund for a game I bought=Closed', pick: '',
  zendeskDe: '#7654321=Wartet auf Ihre Antwort; #7654000=Gelöst', casesFr: '253361111=En attente de votre réponse; 253360000=Résolu' };
let failures = 0;
for (const [name, [html, idRe, pick]] of Object.entries(pages)) {
  const dom = new JSDOM(`<html>${html}</html>`, { url: 'https://example.com/tickets', runScripts: 'outside-only' });
  const cfg = Object.assign({}, cfgBase, { idRe, pick: pick || null });
  const out = JSON.parse(dom.window.eval(grabSrc.replace('__CFG__', JSON.stringify(cfg))));
  const s = out.statusRows.map(r => `${r.key}=${r.status}`).join('; ');
  const i = out.idRows.map(r => r.id).join(',');
  console.log(name.padEnd(13), '| status rows:', s || '-', '| id rows:', i || '-', out.pick ? '| pick: ' + JSON.stringify(out.pick) : '');
  if (s !== expected[name]) { failures++; console.log('  FAIL: expected', expected[name]); }
  if (name === 'pick' && !(out.pick && out.pick.found && out.pick.text === 'Under consideration by team')) { failures++; console.log('  FAIL: pick'); }
}
console.log(failures ? failures + ' page test(s) FAILED' : 'all page tests passed');
process.exit(failures ? 1 : 0);
