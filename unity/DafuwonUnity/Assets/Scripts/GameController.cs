using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Dafuwon
{
    // 掛在場景裡「一個空的 GameObject」上即可。它會自動建立 NetClient、BoardView、GameUI。
    public class GameController : MonoBehaviour
    {
        public string serverUrl = "ws://localhost:3000";   // 實際值在 Awake 由 ServerConfig（StreamingAssets/server.txt）決定
        [NonSerialized] public string officialUrl = "";
        [NonSerialized] public string ConnStatus = "";      // 連線畫面顯示的狀態，例如「伺服器喚醒中…」
        Coroutine wakeCo;

        // 和 engine.js 一致的常數
        public const int LottoN = 49, LottoMax = 10, LottoPrice = 500, LottoEvery = 10;
        public const int MaxHold = 999;
        public const int BuyoutMult = 5;

        [NonSerialized] public NetClient net;
        [NonSerialized] public BoardView board;
        [NonSerialized] public GameUI ui;

        public ServerMsg Room;          // 最近一次收到的房間狀態
        public string Token;
        public string PlayerName = "";
        public bool Connected;
        public string ToastText = "";
        public event Action<int, double> OnMoneyFx;   // (座位, 金額)：錢進出時畫面飄字

        public int StateVer;           // 每次狀態有變就 +1，介面靠它判斷要不要重建
        float toastUntil;
        bool wantConnected;
        float reconnectAt = -1f;
        long srvOff;                    // 伺服器時間 − 本機時間（毫秒），拍賣倒數用
        string builtKey = "";
        int mfxSeen = -1;

        static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            Error = (s, e) => { e.ErrorContext.Handled = true; },   // 某個欄位型別不合就略過，不讓整則訊息解析失敗
            NullValueHandling = NullValueHandling.Ignore
        };

        public GameSnap S { get { return Room != null ? Room.s : null; } }
        public int Me { get { return Room != null ? Room.you : -1; } }
        public bool InGame { get { return Room != null && Room.started && Room.s != null; } }
        public bool IsMyTurn { get { return InGame && S.turn == Me; } }
        public bool IsHost { get { return Room != null && Room.host == Room.you; } }
        public bool Tw { get { return Room != null && Room.rules != null && Room.rules.tw; } }
        public RulesInfo Rules { get { return Room != null && Room.rules != null ? Room.rules : new RulesInfo(); } }
        public DrawInfo Draw { get { return Room != null ? Room.draw : null; } }
        public bool ToastVisible { get { return Time.time < toastUntil; } }
        public float ToastRemain { get { return toastUntil - Time.time; } }
        public long ServerNowMs { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + srvOff; } }

        public MapDef CurrentMap
        {
            get
            {
                if (Room == null || string.IsNullOrEmpty(Room.map)) return null;
                MapDef m; return MapRepo.Data.maps.TryGetValue(Room.map, out m) ? m : null;
            }
        }

        void Awake()
        {
            Application.runInBackground = true;
            MapRepo.Load();

            Token = PlayerPrefs.GetString("wm_token", "");
            if (string.IsNullOrEmpty(Token))
            {
                Token = Guid.NewGuid().ToString("N").Substring(0, 20);
                PlayerPrefs.SetString("wm_token", Token);
                PlayerPrefs.Save();
            }
            // 預設連官方伺服器；只有玩家自己改過網址（自架伺服器）才會記住自訂的
            officialUrl = ServerConfig.Official();
            serverUrl = officialUrl;
            if (PlayerPrefs.GetInt("wm_server_custom", 0) == 1) serverUrl = PlayerPrefs.GetString("wm_server", serverUrl);
#if UNITY_WEBGL && !UNITY_EDITOR
            // 網頁版：遊戲和伺服器在同一個網址，直接用目前網頁的網址連線（https → wss）
            string origin = WebBridge.WebOrigin();
            if (!string.IsNullOrEmpty(origin) && origin.StartsWith("http"))
                serverUrl = origin.Replace("https://", "wss://").Replace("http://", "ws://");
#endif
            PlayerName = PlayerPrefs.GetString("wm_name", "");

            net = gameObject.AddComponent<NetClient>();
            board = gameObject.AddComponent<BoardView>();
            ui = gameObject.AddComponent<GameUI>();
            ui.gc = this;
            board.gc = this;
            board.OnTileClicked = OnTileClicked;
            board.PointerOverUI = ui.PointerOver;
            board.TollFn = Toll;
            board.IsTyping = ui.IsTyping;
            OnMoneyFx += board.MoneyFx;
            board.ShowDemo();   // 還沒進遊戲時，背景是一個慢慢旋轉的示範棋盤

            net.OnOpen += () => { Connected = true; ConnStatus = ""; StateVer++; Tx(new JObject { ["t"] = "hello" }); };
            net.OnClose += reason =>
            {
                bool wasOpen = Connected;
                Connected = false; StateVer++;
                if (wantConnected)
                {
                    reconnectAt = Time.time + 1.5f;
                    if (wasOpen && !string.IsNullOrEmpty(reason)) Toast("連線中斷，重新連線中…");   // 只在「原本連著、後來斷掉」時提示，喚醒伺服器期間不洗版
                }
            };
            net.OnMessage += HandleMessage;
        }

        void Update()
        {
            if (reconnectAt > 0f && Time.time >= reconnectAt) { reconnectAt = -1f; DoConnect(); }
        }

        // ---------- 連線 ----------
        public void Connect(string url, string name)
        {
            serverUrl = ServerConfig.Normalize(url);
            PlayerName = name.Trim();
            bool custom = serverUrl != ServerConfig.Normalize(officialUrl);
            PlayerPrefs.SetInt("wm_server_custom", custom ? 1 : 0);
            if (custom) PlayerPrefs.SetString("wm_server", serverUrl);
            PlayerPrefs.SetString("wm_name", PlayerName);
            PlayerPrefs.Save();
            wantConnected = true;
            DoConnect();
        }

        void DoConnect()
        {
            board.HttpBase = ServerConfig.HttpOf(serverUrl);
            if (wakeCo != null) StopCoroutine(wakeCo);
            wakeCo = StartCoroutine(WakeThenConnect());
        }

        void SetStatus(string s) { if (ConnStatus != s) { ConnStatus = s; StateVer++; } }

        // 免費主機閒置會休眠，第一個連線要等約 1 分鐘才醒。先用 /healthz 叫醒它、確定醒了再開 WebSocket，
        // 這段時間在連線畫面顯示狀態，玩家就不會以為遊戲壞了。
        IEnumerator WakeThenConnect()
        {
            string http = ServerConfig.HttpOf(serverUrl);
            float t0 = Time.realtimeSinceStartup;
            SetStatus("正在連線到伺服器…");
            while (wantConnected)
            {
                bool ok = false;
                using (var req = UnityWebRequest.Get(http + "/healthz"))
                {
                    req.timeout = 25;
                    yield return req.SendWebRequest();
                    ok = req.result == UnityWebRequest.Result.Success && req.downloadHandler.text.Contains("\"ok\":true");
                }
                if (ok) break;
                float waited = Time.realtimeSinceStartup - t0;
                if (waited > 150f)
                {
                    SetStatus("連不上伺服器。請檢查網路，或稍後再試。");
                    wantConnected = false;
                    wakeCo = null;
                    yield break;
                }
                SetStatus(waited < 5f ? "正在連線到伺服器…" : "伺服器喚醒中，請稍候（最久約 1 分鐘）… 已等待 " + Mathf.FloorToInt(waited) + " 秒");
                yield return new WaitForSecondsRealtime(2f);
            }
            wakeCo = null;
            if (!wantConnected) { SetStatus(""); yield break; }
            try { net.Connect(serverUrl); }
            catch (Exception e) { Toast("連線失敗：" + e.Message); }
        }

        public void Disconnect()
        {
            wantConnected = false;
            if (wakeCo != null) { StopCoroutine(wakeCo); wakeCo = null; }
            SetStatus("");
            net.Disconnect();
            Connected = false;
            Room = null;
            mfxSeen = -1;
            StateVer++;
            board.ShowDemo(); builtKey = "";
        }

        // ---------- 收訊息 ----------
        void HandleMessage(string raw)
        {
            ServerMsg m;
            try { m = JsonConvert.DeserializeObject<ServerMsg>(raw, Json); }
            catch (Exception e) { Debug.LogWarning("parse error: " + e.Message); return; }
            if (m == null) return;

            switch (m.t)
            {
                case "state":
                    Room = m;
                    StateVer++;
                    if (m.now > 0) srvOff = m.now - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    SyncBoard();
                    ProcessMfx();
                    break;
                case "err":
                case "notice":
                    Toast(m.msg);
                    break;
                case "none":
                    Room = null;
                    StateVer++;
                    mfxSeen = -1;
                    board.ShowDemo(); builtKey = "";
                    break;
            }
        }

        void SyncBoard()
        {
            if (Room == null || !Room.started || Room.s == null)
            {
                mfxSeen = -1;
                if (!board.IsDemo) { board.ShowDemo(); builtKey = ""; }
                return;
            }
            var map = CurrentMap;
            if (map == null) return;
            string key = map.id + "|" + (Tw ? "tw" : "");
            if (key != builtKey) { board.Build(map, Tw); builtKey = key; mfxSeen = -1; }
            board.Refresh(Room.s, Room.seats, Rules);
            board.SetChoices(IsMyTurn && Room.s.phase == "move" ? Room.s.choices : null);
        }

        // 金錢異動：第一次收到只記下序號（不飄字），之後有新的才通知畫面（和 online.js 的做法一樣）
        void ProcessMfx()
        {
            var s = S;
            if (s == null) return;
            if (mfxSeen < 0 || s.mfxSeq < mfxSeen) { mfxSeen = s.mfxSeq; return; }
            if (s.mfx != null)
                foreach (var e in s.mfx)
                    if (e.id > mfxSeen && OnMoneyFx != null) OnMoneyFx(e.i, e.a);
            mfxSeen = s.mfxSeq;
        }

        // ---------- 送訊息 ----------
        public void Tx(JObject o)
        {
            o["token"] = Token;
            net.Send(o.ToString(Formatting.None));
        }

        public void Send(string t) { Tx(new JObject { ["t"] = t }); }

        // 遊戲內動作：對應 online.js 的 rpc(fn, ...args)
        public void Act(string fn, params object[] args)
        {
            Tx(new JObject { ["t"] = "act", ["fn"] = fn, ["args"] = new JArray(args) });
        }

        public void ActTrade(string region, int sign, int qty)
        {
            Tx(new JObject { ["t"] = "act", ["fn"] = "trade", ["args"] = new JArray(region, sign), ["q"] = Mathf.Max(1, qty) });
        }

        public void ActAlloc(Dictionary<string, int> vals)
        {
            Tx(new JObject { ["t"] = "act", ["fn"] = "allocOk", ["args"] = new JArray(), ["vals"] = JObject.FromObject(vals) });
        }

        public void ActLotto(List<int> nums)
        {
            var arr = new JArray();
            foreach (int n in nums) arr.Add(n);
            var args = new JArray();
            args.Add(arr);
            Tx(new JObject { ["t"] = "act", ["fn"] = "lottoBuy", ["args"] = args });
        }

        // 發出交易：想要對方的 want 這塊地，給 give 這塊地（-1 = 不給地）加 cash 現金
        public void ActOffer(int to, int want, int give, int cash)
        {
            Act("offerMake", to, want, give, cash);
        }

        public void SetRules(RulesInfo r)
        {
            Tx(new JObject { ["t"] = "rules", ["rules"] = JObject.FromObject(r) });
        }

        public void SendPic(int k) { Tx(new JObject { ["t"] = "pic", ["i"] = k }); }
        public void SendColor(int k) { Tx(new JObject { ["t"] = "color", ["i"] = k }); }
        public void SendMap(string id) { Tx(new JObject { ["t"] = "map", ["id"] = id }); }
        public void DrawStart() { Send("drawstart"); }
        public void DrawVote(bool yes) { Tx(new JObject { ["t"] = "drawvote", ["yes"] = yes }); }
        public void ForceClose() { Send("forceclose"); }

        // ---------- 點選 3D 格子 ----------
        void OnTileClicked(int id)
        {
            if (!IsMyTurn) return;
            var s = S;
            if (s.phase == "move" && s.choices != null && s.choices.Contains(id)) { Act("pick", id); return; }
            if (s.phase == "act")
            {
                int o;
                if (s.owner.TryGetValue(id.ToString(), out o) && o == Me)
                {
                    string why = UpgradeBlocker(id);
                    if (why == null) Act("upgradeAt", id);   // 點自己的土地 = 升級
                    else Toast(why);
                }
            }
        }

        public void Toast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            ToastText = msg;
            toastUntil = Time.time + 3.5f;
        }

        // ================= 規則小工具（和 engine.js 一致，給 UI 判斷按鈕能不能按） =================
        public string TileName(int id)
        {
            var m = CurrentMap;
            return m != null && id >= 0 && id < m.tiles.Count ? MapRepo.TileName(m.tiles[id], Tw) : "?";
        }

        public string RegionName(string r) { return MapRepo.RegionName(r, Tw); }

        public string PlayerLabel(int i)
        {
            if (Room == null || i < 0 || i >= Room.seats.Count) return "玩家" + (i + 1);
            var st = Room.seats[i];
            return st.name + (st.away ? "(AI代打)" : "");
        }

        public TileDef TileAt(int id)
        {
            var m = CurrentMap;
            if (m == null || m.tiles.Count == 0) return null;
            return m.tiles[Mathf.Clamp(id, 0, m.tiles.Count - 1)];
        }

        public TileDef MyTile()
        {
            var s = S;
            if (s == null || Me < 0 || Me >= s.P.Count) return null;
            return TileAt(s.P[Me].pos);
        }

        public int OwnerOf(int id)
        {
            var s = S; int o;
            if (s != null && s.owner.TryGetValue(id.ToString(), out o)) return o;
            return -1;
        }

        public int LevelOf(int id)
        {
            var s = S; int l;
            if (s != null && s.lv.TryGetValue(id.ToString(), out l)) return l;
            return 0;
        }

        public List<TileDef> LandsOf(int seat)
        {
            var list = new List<TileDef>();
            var m = CurrentMap;
            if (m == null) return list;
            foreach (var t in m.tiles) if (t.type == "land" && OwnerOf(t.id) == seat) list.Add(t);
            return list;
        }

        public bool Resting(int i)
        {
            var s = S;
            if (s == null || i < 0 || i >= s.P.Count || !s.P[i].alive) return false;
            var t = TileAt(s.P[i].pos);
            return t != null && t.type == "rest";
        }

        public double Assets(int i)
        {
            var s = S; if (s == null || i < 0 || i >= s.P.Count) return 0;
            var p = s.P[i];
            double total = p.cash;
            foreach (var kv in p.st) { double pr; if (s.stock.TryGetValue(kv.Key, out pr)) total += kv.Value * pr; }
            var m = CurrentMap;
            if (m != null)
                foreach (var t in m.tiles)
                {
                    int o; if (t.type != "land" || !s.owner.TryGetValue(t.id.ToString(), out o) || o != i) continue;
                    double iv; s.inv.TryGetValue(t.id.ToString(), out iv);
                    total += t.price + iv;
                }
            return total;
        }

        // 升到下一級的費用（和 map.js 的 upCost 一致）
        static readonly double[] UpRate = { 0.30, 0.40, 0.55, 0.75, 1.00 };
        public double UpgradeCost(TileDef t, int lvl)
        {
            if (lvl < 0 || lvl >= 5) return 0;
            double sp; if (!S.stock.TryGetValue(t.region ?? "", out sp)) sp = 225;
            return Math.Max(10, Math.Round(t.price * UpRate[lvl] * sp / 225.0 / 10.0) * 10.0);
        }

        // 某區的四塊地是否都在同一個人手上（獨佔：過路費 +20%）。回傳持有者座位，沒有則 -1
        public int MonoOwner(string region)
        {
            var s = S; var m = CurrentMap;
            if (s == null || m == null || string.IsNullOrEmpty(region)) return -1;
            int owner = -2;
            foreach (var t in m.tiles)
            {
                if (t.type != "land" || t.region != region) continue;
                int o;
                if (!s.owner.TryGetValue(t.id.ToString(), out o)) return -1;
                if (owner == -2) owner = o; else if (owner != o) return -1;
            }
            return owner < 0 ? -1 : owner;
        }

        // 目前的過路費（和 engine.js 的 tollOf 一致）
        static readonly double[] TollMult = { 3, 9, 30, 80, 150, 250 };
        public double Toll(TileDef t)
        {
            var s = S;
            if (s == null || t == null || t.type != "land") return 0;
            string k = t.id.ToString();
            int l; s.lv.TryGetValue(k, out l);
            double sp; if (!s.stock.TryGetValue(t.region ?? "", out sp)) sp = 225;
            double v = Math.Round(t.price * 0.1 * TollMult[Mathf.Clamp(l, 0, 5)] * sp / 225.0 / 10.0) * 10.0;
            double tm; if (s.tollMod != null && s.tollMod.TryGetValue(t.region ?? "", out tm)) v *= tm;
            double lm; if (s.landMod != null && s.landMod.TryGetValue(k, out lm)) v *= lm;
            if (MonoOwner(t.region) >= 0) v *= 1.2;
            return Math.Max(10, Math.Round(v / 10.0) * 10.0);
        }

        // ---- 升級 ----
        public bool OnOwnS
        {
            get
            {
                var s = S; var t = MyTile();
                if (s == null || t == null || t.type != "land") return false;
                return OwnerOf(t.id) == Me && LevelOf(t.id) >= 5;
            }
        }
        public int UpCap { get { return OnOwnS ? 2 : 1; } }
        public bool UpFull { get { return S != null && S.upUsed >= UpCap; } }
        public bool NoTrade
        {
            get
            {
                var s = S; if (s == null) return true;
                foreach (var kv in s.traded) if (kv.Value) return false;
                return true;
            }
        }
        public bool CanUpHere(int id)
        {
            var q = MyTile(); if (q == null) return false;
            return q.type == "start" || OnOwnS || (q.type == "land" && q.id == id) || (q.type == "stock" && NoTrade);
        }

        // 回傳 null＝可以升級；否則是不能升級的原因（給提示用）
        public string UpgradeBlocker(int id)
        {
            var s = S;
            if (s == null || !IsMyTurn) return "還沒輪到你";
            if (s.phase != "act") return "要先擲骰、走完才能升級";
            if (s.need != null) return "請先處理缺錢的狀況";
            if (OwnerOf(id) != Me) return "這不是你的土地";
            if (LevelOf(id) >= 5) return "已經是最高級 S";
            if (UpFull) return "本回合已經升級過了";
            if (s.upIds != null && s.upIds.Contains(id)) return "這塊地本回合已升級過";
            if (s.justBought == id) return "剛買下，下次再踩到才能升級";
            if (!CanUpHere(id)) return "要停在那塊地、起點或股市格才能升級";
            return null;
        }

        // ---- 樂透 ----
        public bool HasLotto
        {
            get
            {
                var m = CurrentMap; if (m == null) return false;
                foreach (var t in m.tiles) if (t.type == "lotto") return true;
                return false;
            }
        }
        public int LottoFreeCount { get { var s = S; return s != null && s.lotto != null ? LottoN - s.lotto.nums.Count : 0; } }
        public int LottoLeft { get { var s = S; return s == null ? LottoEvery : LottoEvery - ((Mathf.Max(1, s.roundNo) - 1) % LottoEvery); } }
        public bool LottoCan
        {
            get
            {
                var s = S; var t = MyTile();
                if (s == null || t == null || s.lotto == null) return false;
                return IsMyTurn && HasLotto && s.phase == "act" && t.type == "lotto" && !s.lottoUsed && s.need == null && s.ask == null
                    && s.alloc == null && s.cardShow == null && s.auc == null && s.offer == null && !s.extraOn && LottoFreeCount > 0;
            }
        }

        // ---- 交易 ----
        public bool CanOffer
        {
            get
            {
                var s = S;
                return s != null && IsMyTurn && s.offer == null && s.need == null && s.ask == null && s.alloc == null && !s.extraOn
                    && (s.phase == "roll" || s.phase == "act") && s.offerN < 3;
            }
        }
    }
}
