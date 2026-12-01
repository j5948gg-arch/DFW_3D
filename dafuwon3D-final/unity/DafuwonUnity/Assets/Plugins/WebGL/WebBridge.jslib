// WebGL 專用的瀏覽器橋接：WebSocket、輸入視窗（支援中文輸入法）、網頁網址
// 訊息一律放進佇列，由 C# 每個畫面用 WsPoll() 取走（不使用 SendMessage，跨 Unity 版本最穩）。
mergeInto(LibraryManager.library, {
  WsConnect: function (urlPtr) {
    var url = UTF8ToString(urlPtr);
    var st = (window.__dfws = window.__dfws || { sock: null, q: [] });
    try { if (st.sock) { st.sock.onclose = null; st.sock.onmessage = null; st.sock.close(); } } catch (e) {}
    st.q = [];
    var q = st.q, ws;
    try { ws = new WebSocket(url); }
    catch (e) { q.push("\u0001close" + (e && e.message ? e.message : "bad url")); return; }
    st.sock = ws;
    ws.onopen = function () { if (st.sock === ws) q.push("\u0001open"); };
    ws.onmessage = function (ev) { if (st.sock === ws && typeof ev.data === "string") q.push(ev.data); };
    ws.onerror = function () {};
    ws.onclose = function (ev) {
      if (st.sock === ws) { q.push("\u0001close" + ((ev && ev.reason) ? ev.reason : ("code " + (ev ? ev.code : "?")))); st.sock = null; }
    };
  },
  WsOpen: function () {
    var st = window.__dfws;
    return (st && st.sock && st.sock.readyState === 1) ? 1 : 0;
  },
  WsSend: function (msgPtr) {
    var st = window.__dfws;
    if (st && st.sock && st.sock.readyState === 1) st.sock.send(UTF8ToString(msgPtr));
  },
  WsClose: function () {
    var st = window.__dfws;
    if (!st) return;
    try { if (st.sock) { st.sock.onclose = null; st.sock.onmessage = null; st.sock.close(); } } catch (e) {}
    st.sock = null; st.q = [];
  },
  WsPoll: function () {
    var st = window.__dfws;
    if (!st || !st.q || st.q.length === 0) return 0;
    var s = st.q.shift();
    var size = lengthBytesUTF8(s) + 1;
    var buf = _malloc(size);
    stringToUTF8(s, buf, size);
    return buf;
  },
  // 瀏覽器內建的輸入視窗：中文輸入法在 Unity 的輸入框裡打不了字，改用它。回傳 0 代表按了取消。
  WebPrompt: function (msgPtr, defPtr) {
    var r = window.prompt(UTF8ToString(msgPtr), UTF8ToString(defPtr));
    if (r === null || r === undefined) return 0;
    var size = lengthBytesUTF8(r) + 1;
    var buf = _malloc(size);
    stringToUTF8(r, buf, size);
    return buf;
  },
  // 目前網頁的來源，例如 https://dafuwon-3d.onrender.com
  WebOrigin: function () {
    var s = window.location.origin;
    var size = lengthBytesUTF8(s) + 1;
    var buf = _malloc(size);
    stringToUTF8(s, buf, size);
    return buf;
  }
});
