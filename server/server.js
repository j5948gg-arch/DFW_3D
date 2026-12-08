const http = require('http'), fs = require('fs'), path = require('path'), vm = require('vm');
const { WebSocketServer } = require('ws');
const rd = (f) => fs.readFileSync(path.join(__dirname, f), 'utf8');
const SRC_FILES = ['map.js', 'engine.js', 'ai.js'];   // 每開一局新遊戲就重新讀檔：改了 engine.js／ai.js／map.js 不必重啟伺服器
const PIC_COUNT = 12, COLOR_COUNT = 8;
// 圖片每次都從磁碟讀取（換圖後不必重啟伺服器），並用 ETag 讓瀏覽器每次先確認有沒有更新
const img = (n) => { const b = fs.readFileSync(path.join(__dirname, 'img', 'p' + n + '.png')); return { b, tag: '"' + require('crypto').createHash('md5').update(b).digest('hex') + '"' }; };
const SNAP = 'JSON.stringify({P,owner,lv,inv,chg,winner,base,tollMod,landMod,traded,ask,alloc,sf,deck,upUsed,upIds,flipUsed,justBought,lastCard,stock,extraOn,turn,phase,left,dice,rollSeq,first,choices,busy,logs,need,mfx,mfxSeq,auc,offer,offerN,hist,shist,cardShow,RULES,kl,kc,pot,aidPot,chest,skull,roundNo,lotto,lottoUsed,landSeq})';
const NONE = JSON.stringify({ t: 'none' });
// 特殊規則：每項獨立開關；「彩池寶箱」必須搭配「土地稅與彩池」
const RULE_KEYS = ['tw', 'div', 'aid', 'imp', 'kline', 'tax', 'chest', 'skull'];
const cleanRules = (x) => { const o = {}; RULE_KEYS.forEach((k) => (o[k] = !!(x && x[k]))); if (!o.tax) { o.chest = false; o.aid = false; } return o; };
const rooms = {}, byToken = {};
process.on('uncaughtException', (e) => console.error(e));

// 每個房間一個獨立的遊戲引擎（與瀏覽器共用 map.js / engine.js）
function newEngine(mapId) {
  const safeTimeout = (f, ms) => setTimeout(() => { try { f(); } catch (e) { console.error(e); } }, ms);
  const ctx = vm.createContext({ setTimeout: safeTimeout, document: { querySelector: () => ({}) }, __MAPID: mapId });   // __MAPID：這一局用哪張地圖（map.js 讀取）
  vm.runInContext('var window=this;', ctx);
  SRC_FILES.map(rd).forEach((s) => vm.runInContext(s, ctx));
  vm.runInContext('render=function(){};', ctx);
  return ctx;
}
const ev = (r, code) => vm.runInContext(code, r.ctx);
// 可選地圖清單（直接從 map.js 讀，新增地圖不必改這裡）
function mapList() {
  const c = vm.createContext({}); vm.runInContext('var window=this;', c); vm.runInContext(rd('map.js'), c);
  return JSON.parse(vm.runInContext('JSON.stringify(MAP.LIST)', c));
}

function send(ws, o) { if (ws && ws.readyState === 1) ws.send(typeof o === 'string' ? o : JSON.stringify(o)); }
function broadcast(r) {
  const seats = r.seats.map((s) => ({ name: s.name, ai: s.ai, pic: s.pic, color: s.color, away: !!s.away, online: s.ai || !!s.ws }));
  r.seats.forEach((s, i) => send(s.ws, { t: 'state', now: Date.now(), map: r.mapId, code: r.code, started: r.started, rules: cleanRules(r.rules), seats, host: r.seats.indexOf(r.host), you: i, s: r.snap, draw: drawInfo(r, s) }));
}
function notice(r, msg) { r.seats.forEach((s) => send(s.ws, { t: 'notice', msg })); }

// 平局投票：只有「在場的真人」（非 AI、非暫時離開）可投票，同意數 ≥ 真人數的一半（過半數，含剛好一半）即成立
const humans = (r) => r.seats.filter((s) => !s.ai && !s.away);
const drawNeed = (r) => Math.ceil(humans(r).length / 2);
function drawInfo(r, me) {
  const d = r.draw; if (!d) return null;
  const idx = (tokens) => tokens.map((t) => r.seats.findIndex((x) => x.token === t)).filter((i) => i >= 0);
  return { by: d.byName, yes: idx(d.yes), no: idx(d.no), need: drawNeed(r), humans: humans(r).length,
    mine: !me.ai && d.yes.includes(me.token) ? 'yes' : d.no.includes(me.token) ? 'no' : null, left: Math.max(0, Math.ceil((d.exp - Date.now()) / 1000)) };
}
// 回到組隊房間（保留座位；暫時離開的狀態一併解除）
function toLobby(r, msg) {
  r.seats.forEach((x) => { x.away = false; });
  r.started = false; r.ctx = null; r.snap = null; r.raw = ''; r.draw = null;
  broadcast(r); notice(r, msg);
}
function tallyDraw(r) {
  const d = r.draw; if (!d || !r.started) return;
  const toks = humans(r).map((s) => s.token);
  d.yes = d.yes.filter((t) => toks.includes(t)); d.no = d.no.filter((t) => toks.includes(t));
  const need = drawNeed(r);
  if (d.yes.length >= need) return toLobby(r, '平局投票通過，本局以平局結束，回到組隊房間');
  if (toks.length - d.no.length < need) { r.draw = null; r.drawCool = Date.now() + 20000; notice(r, '平局投票未通過'); }
}
function sync(r, force) {
  const raw = ev(r, SNAP);
  if (raw === r.raw && !force) return;
  r.raw = raw;
  const s = JSON.parse(raw);
  s.deck = s.deck.map((d) => (d.by < 0 ? { c: -1, by: -1 } : d)); // 未翻開的牌不外洩
  r.snap = s;
  broadcast(r);
}
// 棋子圖片：座位之間不可重複，新座位隨機分配一個沒人用的
function freePic(r) {
  const free = [...Array(PIC_COUNT).keys()].filter((k) => !r.seats.some((s) => s.pic === k));
  return free[Math.random() * free.length | 0];
}
function freeColor(r) {
  for (let k = 0; k < COLOR_COUNT; k++) if (!r.seats.some((s) => s.color === k)) return k;
  return 0;
}
function addAI(r, pro) {
  const base = pro ? '高階AI-' : 'AI-';
  let k = 1; while (r.seats.some((s) => s.name === base + k)) k++;
  r.seats.push({ name: base + k, ai: true, pro: !!pro, token: null, ws: null, off: 0, pic: freePic(r), color: freeColor(r) });
}
function drop(ws) {
  const r = ws.room, s = ws.me; if (!r) return;
  ws.room = ws.me = null;
  if (!r.started && s !== r.host) { r.seats.splice(r.seats.indexOf(s), 1); delete byToken[s.token]; }
  else { s.ws = null; s.off = Date.now(); }
  broadcast(r);
}
function leave(ws) {
  const r = ws.room, s = ws.me; if (!r) return;
  if (!r.started && s === r.host) {
    for (const x of r.seats) if (x.ws) { x.ws.room = x.ws.me = null; send(x.ws, NONE); }
    r.seats.forEach((x) => delete byToken[x.token]); delete rooms[r.code]; return;
  }
  if (!r.started) { delete byToken[s.token]; drop(ws); send(ws, NONE); return; }
  // 遊戲進行中「離開」＝暫時離開：座位保留，由 AI 代為操作；玩家隨時可按「接手操作」(resume) 或重新連線後接手
  s.away = true; s.awayAt = Date.now();
  notice(r, s.name + ' 暫時離開，由 AI 代打');
  tallyDraw(r); broadcast(r);
}

function handle(ws, m) {
  const err = (msg) => send(ws, { t: 'err', msg });
  const tok = typeof m.token === 'string' ? m.token.slice(0, 40) : '';
  if (!tok) return;
  if (m.t === 'hello') {
    const r = rooms[byToken[tok]], s = r && r.seats.find((x) => x.token === tok);
    if (!s) return send(ws, NONE);
    if (s.ws && s.ws !== ws) { s.ws.room = s.ws.me = null; }
    s.ws = ws; s.off = 0; ws.room = r; ws.me = s;
    return r.started ? sync(r, true) : broadcast(r);
  }
  if (m.t === 'create' || m.t === 'join') {
    if (ws.room) return;
    const name = String(m.name || '').trim().slice(0, 10);
    if (!name) return err('請輸入 ID');
    let r;
    if (m.t === 'create') {
      let code; do { code = String(1000 + (Math.random() * 9000 | 0)); } while (rooms[code]);
      r = rooms[code] = { code, seats: [], started: false, mapId: 'classic', lastAI: 0, raw: '', snap: null, ctx: null, empty: 0 };
    } else {
      r = rooms[String(m.code || '').trim()];
      if (!r) return err('找不到房間');
      if (r.started) return err('遊戲已經開始');
      if (r.seats.length >= 4) return err('房間已滿');
      if (r.seats.some((s) => s.name === name)) return err('這個 ID 已有人使用，請換一個');
    }
    const s = { name, ai: false, token: tok, ws, off: 0, pic: freePic(r), color: freeColor(r) };
    if (m.t === 'create') r.host = s;
    r.seats.push(s); byToken[tok] = r.code; ws.room = r; ws.me = s;
    return broadcast(r);
  }
  const r = ws.room, me = ws.me; if (!r) return;
  const host = me === r.host;
  switch (m.t) {
    case 'ai': if (host && !r.started && r.seats.length < 4) addAI(r); break;
    case 'aipro': if (host && !r.started && r.seats.length < 4) addAI(r, true); break;
    case 'fillai': if (host && !r.started) while (r.seats.length < 4) addAI(r); break;
    case 'pic': {
      const k = m.i;
      if (r.started) return;
      if (!Number.isInteger(k) || k < 0 || k >= PIC_COUNT) return;
      if (r.seats.some((x) => x !== me && x.pic === k)) return err('這個棋子已被其他玩家選走了');
      me.pic = k; break;
    }
    case 'color': {
      const k = m.i;
      if (r.started) return;
      if (!Number.isInteger(k) || k < 0 || k >= COLOR_COUNT) return;
      if (r.seats.some((x) => x !== me && x.color === k)) return err('這個顏色已被其他玩家選走了');
      me.color = k; break;
    }
    case 'map': if (host && !r.started && typeof m.id === 'string' && mapList().some((x) => x.id === m.id)) r.mapId = m.id; break;
    case 'rules': if (host && !r.started) r.rules = cleanRules(m.rules); break;
    case 'resume':
      if (!r.started || !me.away) return;
      me.away = false; r.lastAI = Date.now() + 1200;   // 給玩家一點反應時間，避免 AI 搶著出手
      notice(r, me.name + ' 回來了，已接手操作');
      break;
    case 'rmai': if (host && !r.started) { for (let i = r.seats.length - 1; i >= 0; i--) if (r.seats[i].ai) { r.seats.splice(i, 1); break; } } break;
    case 'start':
      if (!host || r.started) return;
      if (r.seats.length < 4) return err('需要滿 4 人才能開始（可用 AI 補滿）');
      r.seats.sort(() => Math.random() - 0.5); // 隨機決定順序
      r.ctx = newEngine(r.mapId); r.ctx.__n = JSON.stringify(r.seats.map((x) => x.name)); r.ctx.__p = JSON.stringify(r.seats.map((x) => !!x.pro)); r.ctx.__r = JSON.stringify(cleanRules(r.rules)); ev(r, 'RULES=JSON.parse(__r);PRO=JSON.parse(__p);NAMES=JSON.parse(__n);np=4;reset();'); // 紀錄裡用玩家 ID
      r.started = true; r.lastAI = Date.now();
      return sync(r, true);
    case 'rematch':
      if (host && r.started && ev(r, 'phase') === 'over') { r.seats.forEach((x) => { x.away = false; }); r.started = false; r.ctx = null; r.snap = null; r.raw = ''; r.draw = null; }
      break;
    case 'forceclose':
      if (!host || !r.started) return;
      return toLobby(r, '房主已強制關閉遊戲，回到組隊房間');
    case 'drawstart':
      if (!r.started || me.away || ev(r, 'phase') === 'over' || r.draw) return;
      if (r.drawCool && Date.now() < r.drawCool) return err('平局投票剛被否決，請稍後再發起');
      r.draw = { byName: me.name, yes: [me.token], no: [], exp: Date.now() + 60000 };
      tallyDraw(r); if (r.draw) notice(r, me.name + ' 發起了平局投票');
      break;
    case 'drawvote':
      if (!r.started || me.away || !r.draw || r.draw.yes.includes(me.token) || r.draw.no.includes(me.token)) return;
      (m.yes ? r.draw.yes : r.draw.no).push(me.token);
      tallyDraw(r);
      break;
    case 'leave': return leave(ws);
    case 'act':
      if (!r.started || me.away || typeof m.fn !== 'string') return;
      r.ctx.__j = JSON.stringify([m.fn, m.args, { vals: m.vals, q: m.q, who: r.seats.indexOf(me) }]); // 誰能操作由 safeAct 依座位判斷
      try { ev(r, 'safeAct(...JSON.parse(__j))'); } catch (e) { console.error(e); }
      return sync(r);
  }
  broadcast(r);
}



// ---------- 2D 網頁版（備用；和 3D 版共用同一個伺服器、可以一起玩）----------
const FILES2D = { '/2d': ['web2d/index.html', 'text/html'], '/2d/': ['web2d/index.html', 'text/html'], '/online.js': ['web2d/online.js', 'text/javascript'], '/map.js': ['map.js', 'text/javascript'], '/engine.js': ['engine.js', 'text/javascript'] };
function send2d(s, name, type) {
  let body; try { body = rd(name); } catch (e) { s.writeHead(404); return s.end('not found'); }
  s.writeHead(200, { 'Content-Type': type + ';charset=utf-8', 'Cache-Control': 'no-cache' }); s.end(body);
}

// ---------- Unity WebGL 靜態檔案 ----------
const PUBLIC_DIR = path.join(__dirname, 'public');
const MIME = { '.html': 'text/html;charset=utf-8', '.js': 'text/javascript', '.json': 'application/json', '.wasm': 'application/wasm', '.data': 'application/octet-stream', '.glb': 'model/gltf-binary', '.png': 'image/png', '.jpg': 'image/jpeg', '.ico': 'image/x-icon', '.css': 'text/css', '.otf': 'font/otf', '.ttf': 'font/ttf', '.txt': 'text/plain;charset=utf-8', '.unityweb': 'application/octet-stream', '.symbols': 'application/octet-stream' };
function serveStatic(q, s, url) {
  let rel;
  try { rel = decodeURIComponent(url); } catch { s.writeHead(400); return s.end('bad request'); }
  if (rel.endsWith('/')) rel += 'index.html';
  const file = path.normalize(path.join(PUBLIC_DIR, rel));
  if (!file.startsWith(PUBLIC_DIR + path.sep)) { s.writeHead(403); return s.end('forbidden'); }   // 擋掉 ../ 跳出資料夾
  fs.stat(file, (err, st) => {
    if (err || !st.isFile()) {
      if (rel === '/index.html') return send2d(s, 'web2d/index.html', 'text/html');   // 還沒放入 Unity 網頁版：先顯示 2D 版
      s.writeHead(404); return s.end('not found');
    }
    // Unity 若用 Gzip／Brotli 壓縮輸出（檔名 .gz／.br），要標示 Content-Encoding，並用原本副檔名決定類型
    let base = file, enc = null;
    if (file.endsWith('.br')) { enc = 'br'; base = file.slice(0, -3); } else if (file.endsWith('.gz')) { enc = 'gzip'; base = file.slice(0, -3); }
    const tag = '"' + st.size.toString(16) + '-' + Math.floor(st.mtimeMs).toString(16) + '"';
    const h = { 'Content-Type': MIME[path.extname(base).toLowerCase()] || 'application/octet-stream', ETag: tag, 'Cache-Control': 'no-cache' };
    if (enc) h['Content-Encoding'] = enc;
    if (q.headers['if-none-match'] === tag) { s.writeHead(304, h); return s.end(); }
    h['Content-Length'] = st.size;
    s.writeHead(200, h);
    fs.createReadStream(file).on('error', () => s.destroy()).pipe(s);
  });
}

const srv = http.createServer((q, s) => {
  const url = q.url.split('?')[0], im = url.match(/^\/img\/p(\d{1,2})\.png$/);
  if (im && +im[1] < PIC_COUNT) {
    let f; try { f = img(+im[1]); } catch (e) { s.writeHead(404); return s.end('not found'); }
    if (q.headers['if-none-match'] === f.tag) { s.writeHead(304, { ETag: f.tag, 'Cache-Control': 'no-cache' }); return s.end(); }
    s.writeHead(200, { 'Content-Type': 'image/png', ETag: f.tag, 'Cache-Control': 'no-cache' }); return s.end(f.b);
  }
  // 健康檢查（Render 用來確認服務還活著；也方便在瀏覽器先喚醒休眠中的免費服務）
  if (url === '/healthz') { s.writeHead(200, { 'Content-Type': 'application/json' }); return s.end(JSON.stringify({ ok: true, rooms: Object.keys(rooms).length })); }
  const f2 = FILES2D[url];
  if (f2) return send2d(s, f2[0], f2[1]);
  // 其餘：提供 public/ 資料夾裡的 Unity WebGL 網頁版（把 Unity 的 Build 輸出整個放進 public/ 即可）
  serveStatic(q, s, url);
});
const wss = new WebSocketServer({ server: srv });
wss.on('connection', (ws) => {
  ws.on('message', (raw) => { let m; try { m = JSON.parse(raw); } catch { return; } try { handle(ws, m); } catch (e) { console.error(e); } });
  ws.on('close', () => drop(ws));
});
setInterval(() => wss.clients.forEach((c) => c.ping()), 25000);

// 每 150ms：AI 出手、同步狀態、清理空房間
setInterval(() => {
  const now = Date.now();
  for (const r of Object.values(rooms)) {
    const online = r.seats.some((s) => s.ws);
    r.empty = online ? 0 : r.empty || now;
    if (r.empty && now - r.empty > 3600000) { r.seats.forEach((s) => delete byToken[s.token]); delete rooms[r.code]; continue; }
    if (!r.started) continue;
    if (r.draw && now > r.draw.exp) { r.draw = null; notice(r, '平局投票逾時，已取消'); broadcast(r); }
    try {
      if (now - r.lastAI > 800) {
        r.lastAI = now;
        const os = r.seats[+ev(r, 'offer?offer.to:-1')];   // 被提出交易的是 AI／暫離／離線的玩家：由 AI 代為回應
        if (os && (os.ai || os.away || (!os.ws && now - os.off > 20000))) ev(r, os.ai ? 'aiRespond(true)' : 'aiRespond()');
        if (ev(r, '!!auc')) r.seats.forEach((x, k) => { if (x.ai || x.away || (!x.ws && now - x.off > 20000)) ev(r, `aiAuction(${k})`); });   // 拍賣中：AI／代打座位自己決定要不要競標
        const s = r.seats[+ev(r, 'turn')];
        if (s && (s.ai || s.away || (!s.ws && now - s.off > 20000))) ev(r, 'aiStep()'); // AI 座位、暫時離開、或離線超過 20 秒：由 AI 代打
      }
      ev(r, 'aucTick()');   // 拍賣：時間到就結算這一時段
      sync(r);
    } catch (e) { console.error(e); }
  }
}, 150);

const PORT = process.env.PORT || 3000;
srv.listen(PORT, () => console.log('世界大富翁 3D 連線伺服器：port ' + PORT));
