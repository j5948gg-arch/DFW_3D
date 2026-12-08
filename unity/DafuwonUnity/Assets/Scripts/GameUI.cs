using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dafuwon
{
    // 介面（uGUI，全部由程式碼建立）。
    // 做法：畫面分成多個「區塊(Region)」；每次伺服器狀態或本機選項改變，就把受影響的區塊整個重建。
    // 骰子跳動、金額跳動、倒數條、飄字、提示卡、橫幅這些「每幀都在動」的東西另外在 Update 更新。
    // 檔案：GameUI.cs（框架、連線、大廳、HUD）、GameUI.Dialogs.cs（彈窗與操作面板）、GameUI.Charts.cs（圖表）。
    public partial class GameUI : MonoBehaviour
    {
        public GameController gc;

        static readonly Vector2 C = new Vector2(0.5f, 0.5f), TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f),
            BL = new Vector2(0f, 0f), BR = new Vector2(1f, 0f), BC = new Vector2(0.5f, 0f), TC = new Vector2(0.5f, 1f);

        class Region
        {
            public string name; public RectTransform rt;
            public Action<RectTransform> build; public Func<bool> visible; public Func<string> key;
            public int builtVer = -1; public string builtKey = ""; public bool hasInput;
            public bool keyOnly;   // true＝只有 key 改變才重建（伺服器狀態更新不會把按鈕換掉，避免按到一半按鈕被重建而點擊失效）
        }

        Canvas canvas; RectTransform canvasRt;
        readonly List<Region> regions = new List<Region>();
        readonly List<KeyValuePair<string, ScrollRect>> pendingScroll = new List<KeyValuePair<string, ScrollRect>>();
        readonly Dictionary<string, float> scrollStore = new Dictionary<string, float>();
        int ver, lastStateVer = -1, lastPicCount = -1;
        bool ready, typingNow;
        string modalKey = "";

        // 本機介面狀態
        string inServer, inName, inCode = "";
        bool showLog = true, showTools = false;   // 功能列（左上角小地圖下方）預設收起
        string confirmKey = ""; float confirmUntil;
        readonly Dictionary<string, string> qty = new Dictionary<string, string>();
        Dictionary<string, int> allocVals;

        // 每幀更新用的參照
        readonly Text[] cardCash = new Text[4], cardAssets = new Text[4];
        readonly Image[] cardGlow = new Image[4];   // 資產達到勝利門檻（20 萬）時發亮的外框
        readonly double[] shownCash = new double[4], shownAssets = new double[4];
        Text aucTxt; RectTransform aucFill;
        readonly Image[] dicePips = new Image[9]; int diceShown = -1;
        static readonly int[][] DicePat = { new int[0], new[] { 4 }, new[] { 0, 8 }, new[] { 0, 4, 8 }, new[] { 0, 2, 6, 8 }, new[] { 0, 2, 4, 6, 8 }, new[] { 0, 2, 3, 5, 6, 8 } };
        int lastRollSeq = -1; float rollUntil;
        int lastRound = -1, lastTurn = -1;

        static readonly string[] RuleKeys = { "tw", "div", "imp", "kline", "tax", "aid", "chest", "skull" };
        static readonly string[] RuleNames = { "台灣地名版", "配息", "價格衝擊", "K 線圖", "土地稅與彩池", "扶貧計畫", "彩池寶箱", "骷髏" };
        static readonly string[] RuleDescs =
        {
            "把地名換成台灣的區名。",
            "過路費的 30% 依該區持股比例分給所有持股人。",
            "買越多股價推得越高、賣越多跌得越深，並依實際成交均價計價。",
            "股價走勢改為 K 線（開高低收＋成交量、加權指數）。",
            "每輪結束，依各人土地過路費合計的 3% 課稅，進入彩池。",
            "每輪課 3% 進扶貧基金；每 10 回合發給總資產最低的玩家。需先開「土地稅與彩池」。",
            "彩池以寶箱出現在隨機空格：經過領 30%、停下領 80%。需先開「土地稅與彩池」。",
            "骷髏出現在隨機空格；停在那格，該區股價 −20%，之後骷髏換位置。"
        };

        static bool GetRule(RulesInfo r, string k)
        {
            switch (k)
            {
                case "tw": return r.tw; case "div": return r.div; case "imp": return r.imp; case "kline": return r.kline;
                case "tax": return r.tax; case "aid": return r.aid; case "chest": return r.chest; default: return r.skull;
            }
        }
        static void SetRule(RulesInfo r, string k, bool v)
        {
            switch (k)
            {
                case "tw": r.tw = v; break; case "div": r.div = v; break; case "imp": r.imp = v; break; case "kline": r.kline = v; break;
                case "tax": r.tax = v; break; case "aid": r.aid = v; break; case "chest": r.chest = v; break; default: r.skull = v; break;
            }
        }
        static RulesInfo CopyRules(RulesInfo r)
        {
            return new RulesInfo { tw = r.tw, div = r.div, imp = r.imp, kline = r.kline, tax = r.tax, aid = r.aid, chest = r.chest, skull = r.skull };
        }

        // ---------- 小工具 ----------
        public void Dirty() { ver++; }
        static string M(double v) { return "$" + v.ToString("N0"); }
        string PName(int i) { return gc.PlayerLabel(i); }
        Color PColor(int i)
        {
            var room = gc.Room;
            return room != null && i >= 0 && i < room.seats.Count ? MapRepo.PlayerColor(room.seats[i].color) : Color.white;
        }
        string LvName(int lv) { lv = Mathf.Clamp(lv, 0, 5); return MapRepo.Data.levels[lv] + "（" + MapRepo.Data.levelNames[lv] + "）"; }

        // 把字型畫不出來的符號（表情符號等）拿掉，避免出現方框
        static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (char.IsSurrogate(c)) continue;
                if (c == '\uFE0F' || c == '\u200D') continue;
                if (c >= '\u2600' && c <= '\u27BF') continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public bool PointerOver(Vector2 mouse)
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        public bool IsTyping()
        {
            if (EventSystem.current == null) return false;
            var go = EventSystem.current.currentSelectedGameObject;
            if (go == null) return false;
            var f = go.GetComponent<InputField>();
            return f != null && f.isFocused;
        }

        bool ConfirmArmed(string key) { return confirmKey == key && Time.time < confirmUntil; }

        RectTransform PanelAt(Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, float w, float h, string title = null)
        {
            var rt = UK.New("Panel", parent);
            var im = rt.gameObject.AddComponent<Image>();
            im.sprite = UK.Round(new Color(0.07f, 0.09f, 0.14f, 0.93f), new Color(1f, 1f, 1f, 0.13f), 1.5f, 14);
            im.type = Image.Type.Sliced; im.raycastTarget = true;
            UK.Place(rt, anchor, pivot, pos, new Vector2(w, h > 0 ? h : 0f));
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 6f; v.padding = new RectOffset(14, 14, 10, 10);
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.childAlignment = TextAnchor.UpperLeft;
            if (h <= 0f) UK.Fit(rt);
            if (!string.IsNullOrEmpty(title)) UK.Txt(rt, title, 18, UK.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
            return rt;
        }

        RectTransform ModalPanel(Transform parent, float w, float h, string title)
        {
            return PanelAt(parent, C, C, Vector2.zero, w, h, title);
        }

        RectTransform ScrollBox(Transform p, float h, string key)
        {
            ScrollRect sr;
            var c = UK.Scroll(p, h, out sr);
            pendingScroll.Add(new KeyValuePair<string, ScrollRect>(key, sr));
            return c;
        }

        // 一般文字（放在 Col／Row 裡自動撐高）
        Text L(Transform p, string s, int size = 16, Color? c = null, FontStyle st = FontStyle.Normal, TextAnchor a = TextAnchor.UpperLeft)
        {
            return UK.Txt(p, s, size, c ?? Color.white, a, st);
        }

        Button B(Transform p, string label, Action click, BtnStyle st = BtnStyle.Normal, float h = 36f, float w = -1f, int fs = 16)
        {
            return UK.Btn(p, label, st, click, h, w, fs);
        }

        // 會先要求再按一次確認的危險按鈕
        Button ConfirmB(Transform p, string key, string label, Action act, float h = 32f, int fs = 14)
        {
            bool armed = ConfirmArmed(key);
            return UK.Btn(p, armed ? "再按一次確認" : label, BtnStyle.Danger, () =>
            {
                if (ConfirmArmed(key)) { confirmKey = ""; act(); }
                else { confirmKey = key; confirmUntil = Time.time + 3f; Dirty(); }
            }, h, -1f, fs);
        }

        // ---------- 初始化 ----------
        int lastPieceVer;

        void Update()
        {
            if (gc == null) return;
            if (!ready) Setup();
            if (gc.StateVer != lastStateVer) { lastStateVer = gc.StateVer; ver++; }
            if (PieceCatalog.Version != lastPieceVer) { lastPieceVer = PieceCatalog.Version; ver++; }   // WebGL：頭像／3D 角色下載完成
            if (gc.board != null && gc.board.PicCount != lastPicCount) { lastPicCount = gc.board.PicCount; ver++; }
            if (confirmKey != "" && Time.time >= confirmUntil) { confirmKey = ""; ver++; }
            typingNow = IsTyping();
            PreUpdate();
            modalKey = CurrentModalKey();

            foreach (var r in regions) RefreshRegion(r);
            UpdateDynamic();
        }

        void AddRegion(string name, bool hasInput, Func<bool> visible, Action<RectTransform> build, Func<string> key = null, bool keyOnly = false)
        {
            var rt = UK.New(name, canvasRt);
            UK.Stretch(rt);
            regions.Add(new Region { name = name, rt = rt, hasInput = hasInput, visible = visible, build = build, key = key, keyOnly = keyOnly });
        }

        void Setup()
        {
            ready = true;
            var go = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var cs = go.GetComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = new Vector2(1280f, 720f);
            cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            cs.matchWidthOrHeight = 0.5f;
            canvasRt = (RectTransform)go.transform;
            if (FindObjectOfType<EventSystem>() == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            Func<bool> inGame = () => gc.InGame;
            AddRegion("connect", true, () => !gc.Connected || gc.Room == null, BuildConnect);
            AddRegion("lobby", false, () => gc.Connected && gc.Room != null && !(gc.Room.started && gc.S != null), BuildLobby);
            AddRegion("minimap", false, inGame, BuildMinimap);
            AddRegion("players", false, inGame, BuildPlayers);
            AddRegion("top", false, inGame, BuildTopInfo);
            AddRegion("right", false, inGame, BuildRight);
            AddRegion("tools", false, inGame, BuildTools, ToolsKey, true);
            AddRegion("log", false, inGame, BuildLog);
            AddRegion("drawvote", false, () => gc.InGame && gc.Draw != null, BuildDrawVote);
            AddRegion("actions", false, () => gc.InGame && modalKey == "" && !(gc.IsMyTurn && gc.S.extraOn), BuildActions);
            AddRegion("stock", true, () => gc.InGame && modalKey == "" && StockOk(), BuildStockTrade);
            AddRegion("modal", true, () => modalKey != "", BuildModal, () => modalKey);
            BuildOverlays();
        }

        void RefreshRegion(Region r)
        {
            bool vis;
            try { vis = r.visible(); } catch (Exception) { vis = false; }
            if (r.rt.gameObject.activeSelf != vis) r.rt.gameObject.SetActive(vis);
            if (!vis) { r.builtVer = -1; return; }
            string key = r.key != null ? r.key() : "";
            if (r.builtVer == ver && r.builtKey == key) return;
            if (r.keyOnly && r.builtVer != -1 && r.builtKey == key) return;
            if (r.hasInput && typingNow && r.builtVer != -1 && r.builtKey == key) return;   // 正在打字：先不重建，免得輸入框被洗掉

            for (int i = r.rt.childCount - 1; i >= 0; i--)
            {
                var ch = r.rt.GetChild(i).gameObject;
                ch.SetActive(false);
                Destroy(ch);
            }
            pendingScroll.Clear();
            try { r.build(r.rt); }
            catch (Exception e) { Debug.LogException(e); }
            Canvas.ForceUpdateCanvases();
            foreach (var kv in pendingScroll)
            {
                string k = kv.Key; var sr = kv.Value;
                if (sr == null) continue;
                float v;
                if (scrollStore.TryGetValue(k, out v)) sr.verticalNormalizedPosition = v;
                sr.onValueChanged.AddListener(_ => scrollStore[k] = sr.verticalNormalizedPosition);
            }
            pendingScroll.Clear();
            r.builtVer = ver; r.builtKey = key;
        }

        // ================= 連線／建房 =================
        void BuildConnect(RectTransform rt)
        {
            if (inServer == null) { inServer = gc.serverUrl; inName = gc.PlayerName; }
            var p = PanelAt(rt, C, C, Vector2.zero, 460f, 0f);
            L(p, "世界大富翁", 38, UK.Gold, FontStyle.Bold, TextAnchor.MiddleCenter);
            L(p, "3D 連線版", 16, UK.Dim, FontStyle.Normal, TextAnchor.MiddleCenter);
            UK.Space(p, 6);
            L(p, "伺服器位址（預設是官方伺服器，一般玩家不用改）", 14, UK.Dim);
            UK.Input(p, inServer, 100, v => inServer = v, 34f);
            L(p, "玩家 ID（最多 10 字）", 14, UK.Dim);
            UK.Input(p, inName, 10, v => inName = v, 34f);
            UK.Space(p, 8);
            if (!gc.Connected)
            {
                bool busy = !string.IsNullOrEmpty(gc.ConnStatus);
                if (!busy) B(p, "連線", () => gc.Connect(inServer, inName), BtnStyle.Primary, 46f, -1f, 20);
                else B(p, "取消", () => gc.Disconnect(), BtnStyle.Normal, 46f, -1f, 20);
                L(p, busy ? gc.ConnStatus : "尚未連線", 15, busy ? UK.Gold : UK.Dim);
            }
            else
            {
                L(p, "已連線。建立房間，或輸入 4 位數房號加入。", 14, UK.Dim);
                var create = B(p, "建立房間", () =>
                {
                    gc.PlayerName = (inName ?? "").Trim(); PlayerPrefs.SetString("wm_name", gc.PlayerName); PlayerPrefs.Save();
                    gc.Tx(new JObject { ["t"] = "create", ["name"] = gc.PlayerName });
                }, BtnStyle.Primary, 44f, -1f, 20);
                create.interactable = !string.IsNullOrEmpty((inName ?? "").Trim());
                var row = UK.Row(p, 8);
                UK.Input(row, inCode, 4, v => inCode = v, 36f, 120f);
                var join = B(row, "加入房間", () =>
                {
                    gc.PlayerName = (inName ?? "").Trim(); PlayerPrefs.SetString("wm_name", gc.PlayerName); PlayerPrefs.Save();
                    gc.Tx(new JObject { ["t"] = "join", ["name"] = gc.PlayerName, ["code"] = (inCode ?? "").Trim() });
                }, BtnStyle.Normal, 36f);
                join.interactable = !string.IsNullOrEmpty((inName ?? "").Trim());
                B(p, "中斷連線", () => gc.Disconnect(), BtnStyle.Normal, 32f, -1f, 14);
            }
            UK.Space(p, 4);
            L(p, "右鍵拖曳旋轉　滾輪縮放　中鍵／WASD 平移　R 重置視角　F 切換鏡頭跟隨　]：3D 角色轉向校正", 12, UK.Dim);
        }

        // ================= 房間（組隊） =================
        void BuildLobby(RectTransform rt)
        {
            var room = gc.Room;
            bool host = gc.IsHost;
            int me = gc.Me;
            var rules = gc.Rules;
            bool full = room.seats.Count >= 4;

            // ----- 左：房號、座位、棋子、顏色、房主操作 -----
            var left = PanelAt(rt, C, C, new Vector2(-245f, 0f), 470f, 620f);
            var head = UK.Row(left, 8);
            L(head, "房號", 14, UK.Dim);
            L(head, room.code, 26, Color.white, FontStyle.Bold);
            UK.Flex(head);
            L(head, "把房號給朋友即可加入", 12, UK.Dim);

            var sc = ScrollBox(left, 380f, "lobbyL");
            for (int i = 0; i < 4; i++)
            {
                var card = UK.New("Seat", sc);
                var im = card.gameObject.AddComponent<Image>();
                im.sprite = UK.Round(new Color(1f, 1f, 1f, 0.07f), new Color(1f, 1f, 1f, 0.10f), 1f, 10); im.type = Image.Type.Sliced; im.raycastTarget = false;
                UK.LE(card, 0, 46, 0, 46, 1, 0);
                if (i < room.seats.Count)
                {
                    var st = room.seats[i];
                    var strip = UK.Img(card, null, MapRepo.PlayerColor(st.color)); UK.Abs(strip.rectTransform, 8, 10, 6, 26);
                    var tex = gc.board.GetPic(st.pic);
                    if (tex != null) { var ri = UK.New("Pic", card).gameObject.AddComponent<RawImage>(); ri.texture = tex; ri.raycastTarget = false; UK.Abs(ri.rectTransform, 20, 3, 40, 40); }
                    var nm = L(card, (i == room.host ? "房主　" : "") + st.name + (i == me ? "（你）" : ""), 17, Color.white, FontStyle.Bold);
                    UK.Abs(nm.rectTransform, 68, 4, 260, 24);
                    var stt = L(card, st.ai ? "AI" : (st.online ? "在線" : "離線"), 12, UK.Dim);
                    UK.Abs(stt.rectTransform, 68, 26, 200, 18);
                }
                else
                {
                    var e = L(card, (i + 1) + ". 空位", 15, UK.Dim);
                    UK.Abs(e.rectTransform, 16, 12, 200, 24);
                }
            }

            UK.Space(sc, 4);
            L(sc, "選擇你的棋子", 17, Color.white, FontStyle.Bold);
            bool catalog = PieceCatalog.AnyPortrait;
            int pcount = catalog ? PieceCatalog.All.Length : MapRepo.Data.picNames.Count;
            int slots = catalog ? PieceCatalog.ServerSlots : pcount;
            for (int row = 0; row * 6 < pcount; row++)
            {
                var hr = UK.Row(sc, 4);
                for (int col = 0; col < 6; col++)
                {
                    int k = row * 6 + col;
                    if (k >= pcount) break;
                    int by = -1;
                    for (int q = 0; q < room.seats.Count; q++) if (room.seats[q].pic == k) { by = q; break; }
                    bool mine = by == me, taken = by >= 0 && !mine;
                    int kk = k;
                    var b = B(hr, "", () => gc.SendPic(kk), mine ? BtnStyle.Selected : BtnStyle.Normal, 48f, 48f);
                    bool locked = k >= slots;   // 伺服器還沒開放這個編號
                    taken = taken || locked;
                    b.interactable = !taken;
                    var tx = gc.board.GetPic(k);
                    if (tx != null)
                    {
                        var ri = UK.New("Pic", b.transform).gameObject.AddComponent<RawImage>();
                        ri.texture = tx; ri.raycastTarget = false;
                        ri.color = taken ? new Color(1f, 1f, 1f, 0.3f) : Color.white;
                        UK.Stretch(ri.rectTransform, 4f, 4f);
                    }
                }
            }

            if (catalog && pcount > slots) L(sc, "灰色的角色需要把 server.js 的 PIC_COUNT 改成 " + pcount + " 才能選（說明在 README）。", 12, UK.Dim);
            else if (catalog) L(sc, "進遊戲後，棋子會用 3D 角色跑步（沒放 3D 檔案的棋子仍是 2D 圖片）。", 12, UK.Dim);
            UK.Space(sc, 4);
            L(sc, "代表色", 17, Color.white, FontStyle.Bold);
            int ccount = MapRepo.Data.palette.Count;
            var cr = UK.Row(sc, 4);
            for (int k = 0; k < ccount; k++)
            {
                int by = -1;
                for (int q = 0; q < room.seats.Count; q++) if (room.seats[q].color == k) { by = q; break; }
                bool mine = by == me, taken = by >= 0 && !mine;
                int kk = k;
                var b = B(cr, "", () => gc.SendColor(kk), mine ? BtnStyle.Selected : BtnStyle.Normal, 34f, 34f);
                b.interactable = !taken;
                Color pc = MapRepo.PlayerColor(k);
                var sw = UK.Img(b.transform, null, taken ? new Color(pc.r, pc.g, pc.b, 0.3f) : pc);
                UK.Stretch(sw.rectTransform, 6f, 6f);
            }
            L(sc, "進遊戲後行動順序仍是隨機排序，代表色不變。", 12, UK.Dim);

            UK.Space(left, 2);
            if (host)
            {
                var hb = UK.Row(left, 4);
                B(hb, "加 AI", () => gc.Send("ai"), BtnStyle.Normal, 34f, -1f, 14).interactable = !full;
                B(hb, "加高階 AI", () => gc.Send("aipro"), BtnStyle.Normal, 34f, -1f, 14).interactable = !full;
                B(hb, "AI 補滿", () => gc.Send("fillai"), BtnStyle.Normal, 34f, -1f, 14).interactable = !full;
                B(hb, "移除 AI", () => gc.Send("rmai"), BtnStyle.Normal, 34f, -1f, 14);
                B(left, full ? "開始遊戲" : "開始遊戲（需滿 4 人，可用 AI 補滿）", () => gc.Send("start"), BtnStyle.Primary, 46f, -1f, 19).interactable = full;
            }
            else L(left, "等待房主開始遊戲…", 18, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            B(left, "離開房間", () => gc.Send("leave"), BtnStyle.Normal, 32f, -1f, 14);

            // ----- 右：地圖、特殊規則 -----
            var right = PanelAt(rt, C, C, new Vector2(245f, 0f), 470f, 620f);
            var rs = ScrollBox(right, 590f, "lobbyR");
            L(rs, "地圖" + (host ? "（房主選擇）" : "（由房主決定）"), 18, UK.Gold, FontStyle.Bold);
            foreach (var kv in MapRepo.Data.maps)
            {
                var md = kv.Value;
                bool cur = room.map == md.id;
                string mid = md.id;
                var b = B(rs, "", () => gc.SendMap(mid), cur ? BtnStyle.Selected : BtnStyle.Normal, 74f);
                b.interactable = host;
                var gfx = UK.New("Shape", b.transform).gameObject.AddComponent<ChartGraphic>();
                gfx.raycastTarget = false;
                UK.Abs(gfx.rectTransform, 8, 9, 56, 56);
                DrawMapShape(gfx, 56f, md);
                var nm = L(b.transform, md.name, 17, Color.white, FontStyle.Bold);
                UK.Abs(nm.rectTransform, 74, 6, 340, 24);
                var ds = L(b.transform, md.desc ?? "", 12, UK.Dim);
                UK.Abs(ds.rectTransform, 74, 30, 340, 40);
            }

            UK.Space(rs, 6);
            L(rs, "特殊規則" + (host ? "（房主可勾選，可任意組合）" : "（由房主決定）"), 18, UK.Gold, FontStyle.Bold);
            for (int i = 0; i < RuleKeys.Length; i++)
            {
                string k = RuleKeys[i];
                bool need = (k == "aid" || k == "chest") && !rules.tax;
                bool val = GetRule(rules, k);
                var b = B(rs, (val ? "✔ " : "　") + RuleNames[i], () =>
                {
                    var copy = CopyRules(rules);
                    SetRule(copy, k, !val);
                    if (k == "tax" && val) { copy.aid = false; copy.chest = false; }
                    gc.SetRules(copy);
                }, val ? BtnStyle.Selected : BtnStyle.Normal, 32f, -1f, 15);
                b.interactable = host && !need;
                L(rs, RuleDescs[i], 12, UK.Dim);
            }
        }

        // 大廳選地圖時的縮圖：只畫格子位置與顏色
        void DrawMapShape(ChartGraphic g, float size, MapDef md)
        {
            var b = md.bounds;
            float bw = b.x1 - b.x0 + 1f, bh = b.y1 - b.y0 + 1f;
            float u = Mathf.Min(size / bw, size / bh);
            float ox = (size - bw * u) / 2f, oy = (size - bh * u) / 2f;
            foreach (var t in md.tiles)
            {
                Color c;
                switch (t.type)
                {
                    case "start": c = new Color(1f, 0.62f, 0.1f); break;
                    case "stock": c = new Color(0.55f, 0.6f, 0.68f); break;
                    case "gem": c = new Color(0.84f, 0.27f, 0.5f); break;
                    case "lotto": c = new Color(0.9f, 0.72f, 0f); break;
                    case "rest": c = new Color(0.6f, 0.56f, 0.82f); break;
                    case "fate": c = new Color(0.25f, 0.66f, 0.63f); break;
                    default: c = new Color(0.85f, 0.87f, 0.9f); break;
                }
                g.AddRect(ox + (t.x - b.x0) * u + 0.5f, oy + (b.y1 - t.y) * u + 0.5f, u - 1.5f, u - 1.5f, c);
            }
        }

        // ================= 遊戲中 HUD =================
        void BuildPlayers(RectTransform rt)
        {
            var s = gc.S;
            var col = UK.Col(rt, 6);
            UK.Place(col, BR, BR, new Vector2(-10f, 10f), new Vector2(350f, 0f));   // 玩家資訊：右下角
            UK.Fit(col);
            for (int i = 0; i < 4; i++) { cardCash[i] = null; cardAssets[i] = null; cardGlow[i] = null; }
            for (int i = 0; i < s.P.Count && i < 4; i++) BuildCard(col, i, s);
        }

        void BuildCard(Transform parent, int i, GameSnap s)
        {
            var room = gc.Room; var p = s.P[i];
            var card = UK.New("Card", parent);
            var bg = card.gameObject.AddComponent<Image>();
            bg.sprite = UK.Round(new Color(0.07f, 0.09f, 0.14f, 0.94f), new Color(1f, 1f, 1f, 0.13f), 1.5f, 14); bg.type = Image.Type.Sliced; bg.raycastTarget = true;
            UK.LE(card, 350, 92, 350, 92, 0, 0);
            bool turn = s.turn == i && s.phase != "over";
            if (turn)
            {
                var ol = UK.Img(card, UK.Round(new Color(0, 0, 0, 0), UK.Accent, 2.5f, 14), Color.white);
                UK.Stretch(ol.rectTransform);
            }
            // 資產超過勝利門檻：金色外框＋淡金底色，會呼吸閃爍（UpdateCounts 控制）
            var glow = UK.Img(card, UK.Round(new Color(1f, 1f, 1f, 0.16f), Color.white, 4f, 16), new Color(1f, 0.82f, 0.2f, 0f));
            UK.Abs(glow.rectTransform, -4, -4, 358, 100);
            glow.gameObject.SetActive(false);
            cardGlow[i] = glow;
            Color pc = i < room.seats.Count ? MapRepo.PlayerColor(room.seats[i].color) : Color.white;
            var strip = UK.Img(card, null, pc); UK.Abs(strip.rectTransform, 7, 10, 6, 72);
            if (i < room.seats.Count)
            {
                var tex = gc.board.GetPic(room.seats[i].pic);
                if (tex != null)
                {
                    var ri = UK.New("Pic", card).gameObject.AddComponent<RawImage>();
                    ri.texture = tex; ri.raycastTarget = false; ri.color = p.alive ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                    UK.Abs(ri.rectTransform, 18, 8, 52, 52);
                }
            }
            var nm = L(card, (turn ? "▶ " : "") + PName(i) + (i == gc.Me ? "（你）" : "") + (p.alive ? "" : "（出局）"), 19, Color.white, FontStyle.Bold);
            nm.horizontalOverflow = HorizontalWrapMode.Overflow;
            UK.Abs(nm.rectTransform, 78, 5, 200, 24);

            var chip = UK.Img(card, UK.Round(new Color(1f, 1f, 1f, 0.88f), Color.clear, 0f, 9), Color.white); UK.Abs(chip.rectTransform, 284, 8, 58, 22);
            var ct = L(chip.transform, "Lv." + p.level, 14, UK.Ink, FontStyle.Bold, TextAnchor.MiddleCenter); UK.Stretch(ct.rectTransform);
            if (gc.Resting(i))
            {
                var rc = UK.Img(card, UK.Round(new Color(0.7f, 0.65f, 0.95f), Color.clear, 0f, 9), Color.white); UK.Abs(rc.rectTransform, 284, 32, 58, 20);
                var rtx = L(rc.transform, "休息中", 13, UK.Ink, FontStyle.Bold, TextAnchor.MiddleCenter); UK.Stretch(rtx.rectTransform);
            }

            var cash = L(card, "現金 " + M(shownCash[i]), 17, Color.white); cash.horizontalOverflow = HorizontalWrapMode.Overflow;
            UK.Abs(cash.rectTransform, 78, 31, 200, 22);
            var ast = L(card, "資產 " + M(shownAssets[i]), 17, UK.Gold); ast.horizontalOverflow = HorizontalWrapMode.Overflow;
            UK.Abs(ast.rectTransform, 78, 54, 200, 22);
            cardCash[i] = cash; cardAssets[i] = ast;

            for (int g = 0; g < MapRepo.GemKeys.Length; g++)
            {
                string gk = MapRepo.GemKeys[g];
                Color gcol = MapRepo.GemColor(gk);
                bool has = p.gems != null && p.gems.ContainsKey(gk);
                var gi = UK.Img(card, null, has ? gcol : new Color(gcol.r, gcol.g, gcol.b, 0.2f));
                UK.Abs(gi.rectTransform, 284 + g * 15, 54, 11, 11);
            }
            var barBg = UK.Img(card, null, new Color(1f, 1f, 1f, 0.12f)); UK.Abs(barBg.rectTransform, 18, 82, 260, 5);
            float frac = Mathf.Clamp01((float)(gc.Assets(i) / MapRepo.Data.winAssets));
            var barFill = UK.Img(card, null, UK.Accent); UK.Abs(barFill.rectTransform, 18, 82, 260f * frac, 5);

            if (i != gc.Me && p.alive && gc.CanOffer && gc.LandsOf(i).Count > 0)
            {
                int target = i;
                var tb = B(card, "交易", () => { tradeTo = target; tradeWant = -1; tradeGive = -1; SetQty("trade_cash", "0"); Dirty(); }, BtnStyle.Normal, 22f, 60f, 14);
                UK.Abs((RectTransform)tb.transform, 282, 66, 60, 22);
                var le = tb.GetComponent<LayoutElement>(); if (le != null) le.ignoreLayout = true;
            }
        }

        void BuildTopInfo(RectTransform rt)
        {
            var s = gc.S;
            var p = PanelAt(rt, TC, TC, new Vector2(0f, -10f), 380f, 52f);
            var lg = p.GetComponent<VerticalLayoutGroup>(); if (lg != null) lg.enabled = false;
            var round = L(p, "第 " + s.roundNo + " 輪", 17, Color.white, FontStyle.Bold); UK.Abs(round.rectTransform, 14, 13, 90, 26);
            var dbox = UK.Img(p, UK.Round(Color.white, new Color(0.2f, 0.2f, 0.25f), 2f, 8), Color.white); UK.Abs(dbox.rectTransform, 112, 3, 46, 46);
            for (int pi = 0; pi < 9; pi++)   // 3x3 的點，依點數顯示哪幾個（UpdateDice 負責）
            {
                var pip = UK.Img(dbox.transform, UK.Round(new Color(0.08f, 0.08f, 0.1f), Color.clear, 0f, 4), Color.white);
                UK.Abs(pip.rectTransform, 4 + (pi % 3) * 14, 4 + (pi / 3) * 14, 10, 10);
                dicePips[pi] = pip;
            }
            diceShown = -1;
            string st = s.phase == "move" ? "剩 " + s.left + " 步" : s.phase == "roll" ? "等待擲骰" : s.phase == "act" ? "行動中" : "";
            var stx = L(p, st, 16); UK.Abs(stx.rectTransform, 170, 13, 114, 26);
            var goal = L(p, "目標 " + (MapRepo.Data.winAssets / 1000) + "k", 12, UK.Dim, FontStyle.Normal, TextAnchor.UpperRight);
            UK.Abs(goal.rectTransform, 290, 17, 78, 20);

            // 特殊規則資訊列（彩池、扶貧、骷髏、樂透）
            var rules = gc.Rules;
            var lines = new List<string>();
            if (rules.tax)
            {
                string cs = rules.chest ? (s.chest >= 0 && s.pot > 0 ? "　寶箱在「" + gc.TileName(s.chest) + "」" : (s.pot > 0 ? "　寶箱下一輪出現" : "")) : "";
                lines.Add("彩池 " + M(s.pot) + cs);
            }
            if (rules.aid) lines.Add("扶貧基金 " + M(s.aidPot));
            if (rules.skull) lines.Add(s.skull >= 0 ? "骷髏在「" + gc.TileName(s.skull) + "」" : "骷髏：暫時沒有位置");
            bool lotto = gc.HasLotto && s.lotto != null;
            if (lotto) lines.Add("樂透 第 " + s.lotto.period + " 期　獎金 " + M(s.lotto.pot) + "　" + (gc.LottoLeft == 1 ? "本輪結束開獎" : "還有 " + gc.LottoLeft + " 輪開獎"));
            if (lines.Count > 0)
            {
                var ip = PanelAt(rt, TC, TC, new Vector2(0f, -68f), 400f, 0f);
                foreach (var ln in lines) L(ip, ln, 14, UK.Dim);
                if (lotto) B(ip, showLotto ? "收起號碼表" : "看樂透號碼表", () => { showLotto = !showLotto; Dirty(); }, BtnStyle.Normal, 26f, -1f, 13);
            }
        }

        void BuildRight(RectTransform rt)
        {
            var s = gc.S;
            int n = MapRepo.RegionKeys.Count;
            int np = Math.Min(s.P.Count, 4);
            const float W = 430f, rowH = 36f, headH = 44f, footH = 32f;
            float h1 = headH + n * rowH + footH + 10f;
            var sp = PanelAt(rt, TR, TR, new Vector2(-10f, -10f), W, h1, null);
            var lg = sp.GetComponent<VerticalLayoutGroup>(); if (lg != null) lg.enabled = false;

            // 我的那一欄淡淡地反白
            if (gc.Me >= 0 && gc.Me < np)
            {
                var hl = UK.Img(sp, null, new Color(1f, 1f, 1f, 0.10f)); 
                UK.Abs(hl.rectTransform, 238f + gc.Me * 46f, 6f, 46f, h1 - 12f);
            }
            var title = L(sp, "股市", 20, UK.Gold, FontStyle.Bold); UK.Abs(title.rectTransform, 14, 9, 70, 26);
            var h1t = L(sp, "股價", 14, UK.Dim); UK.Abs(h1t.rectTransform, 100, 14, 70, 20);
            var h2t = L(sp, "漲跌", 14, UK.Dim); UK.Abs(h2t.rectTransform, 176, 14, 60, 20);
            for (int j = 0; j < np; j++)
            {
                string pn = PName(j); if (pn.Length > 3) pn = pn.Substring(0, 3);
                var ph = L(sp, pn, 14, PColor(j), FontStyle.Bold, TextAnchor.UpperCenter);
                ph.horizontalOverflow = HorizontalWrapMode.Overflow;
                UK.Abs(ph.rectTransform, 238f + j * 46f, 14, 46, 20);
            }

            double[] value = new double[4];
            for (int i = 0; i < n; i++)
            {
                string k = MapRepo.RegionKeys[i];
                double pr; s.stock.TryGetValue(k, out pr);
                double ch; s.chg.TryGetValue(k, out ch);
                float y = headH + i * rowH;
                if (i % 2 == 1) { var zb = UK.Img(sp, null, new Color(1f, 1f, 1f, 0.05f)); UK.Abs(zb.rectTransform, 6, y, W - 12, rowH); }
                var strip = UK.Img(sp, null, MapRepo.Hex(MapRepo.Data.regions[k].color)); UK.Abs(strip.rectTransform, 10, y + 5, 5, rowH - 10);
                var nm = L(sp, gc.RegionName(k), 17, Color.white); nm.horizontalOverflow = HorizontalWrapMode.Overflow; UK.Abs(nm.rectTransform, 22, y + 7, 78, 24);
                var pt = L(sp, M(pr), 17, Color.white, FontStyle.Bold); pt.horizontalOverflow = HorizontalWrapMode.Overflow; UK.Abs(pt.rectTransform, 100, y + 7, 78, 24);
                string cs = Math.Abs(ch) > 0.001 ? (ch > 0 ? "▲" : "▼") + Math.Abs(ch).ToString("N0") : "-";
                var ct = L(sp, cs, 15, Math.Abs(ch) <= 0.001 ? UK.Dim : (ch > 0 ? UK.Up : UK.Down));
                ct.horizontalOverflow = HorizontalWrapMode.Overflow; UK.Abs(ct.rectTransform, 178, y + 9, 60, 22);
                for (int j = 0; j < np; j++)
                {
                    int v = Held(s.P[j], k);
                    value[j] += v * pr;
                    var ht = L(sp, v.ToString(), 19, v > 0 ? Color.white : new Color(1f, 1f, 1f, 0.35f), FontStyle.Bold, TextAnchor.UpperCenter);
                    ht.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UK.Abs(ht.rectTransform, 238f + j * 46f, y + 6, 46, 26);
                }
            }
            // 最下面一列：每人持股的總市值
            float fy = headH + n * rowH;
            var line = UK.Img(sp, null, new Color(1f, 1f, 1f, 0.25f)); UK.Abs(line.rectTransform, 10, fy + 1, W - 20, 1.5f);
            var ft = L(sp, "持股市值", 15, UK.Dim); ft.horizontalOverflow = HorizontalWrapMode.Overflow; UK.Abs(ft.rectTransform, 22, fy + 8, 100, 22);
            for (int j = 0; j < np; j++)
            {
                var vt = L(sp, Short(value[j]), 15, UK.Gold, FontStyle.Bold, TextAnchor.UpperCenter);
                vt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UK.Abs(vt.rectTransform, 238f + j * 46f, fy + 8, 46, 22);
            }
            WarnHeldKeys(s);

        }

        // ---------- 功能列（左上角、小地圖下方；可收起）----------
        // 這一塊用 keyOnly：伺服器狀態一直更新時不會重建，所以不會在按到一半時把按鈕換掉。
        string ToolsKey()
        {
            var seat = gc.Room.seats[gc.Me];
            return showTools + "|" + gc.board.Follow + "|" + seat.away + "|" + (gc.Draw == null) + "|" + (gc.S.phase == "over") + "|" + gc.IsHost + "|" + ConfirmArmed("force");
        }

        void BuildTools(RectTransform rt)
        {
            var s = gc.S;
            float y = 10f + MapBox + MapPad * 2f + 6f;
            if (!showTools)
            {
                var hp = PanelAt(rt, TL, TL, new Vector2(10f, -y), 150f, 0f);
                B(hp, "顯示功能列", () => { showTools = true; Dirty(); }, BtnStyle.Normal, 30f, -1f, 15);
                return;
            }
            var bp = PanelAt(rt, TL, TL, new Vector2(10f, -y), 260f, 0f);
            var r1 = UK.Row(bp, 4);
            B(r1, "圖表", () => { showCharts = !showCharts; Dirty(); }, BtnStyle.Normal, 32f, -1f, 15);
            B(r1, "重置視角", () => gc.board.ResetView(), BtnStyle.Normal, 32f, -1f, 15);
            var r2 = UK.Row(bp, 4);
            B(r2, gc.board.Follow ? "跟隨：開" : "跟隨：關", () => { gc.board.Follow = !gc.board.Follow; Dirty(); }, BtnStyle.Normal, 32f, -1f, 15);
            var seat = gc.Room.seats[gc.Me];
            if (seat.away) B(r2, "接手操作", () => gc.Send("resume"), BtnStyle.Primary, 32f, -1f, 15);
            else B(r2, "離開(AI代打)", () => gc.Send("leave"), BtnStyle.Normal, 32f, -1f, 14);
            var r3 = UK.Row(bp, 4);
            if (!seat.away) B(r3, "發起平局", () => gc.DrawStart(), BtnStyle.Normal, 32f, -1f, 14).interactable = gc.Draw == null && s.phase != "over";
            if (gc.IsHost) ConfirmB(r3, "force", "強制關閉", () => gc.ForceClose(), 32f, 14);
            B(bp, "收起功能列", () => { showTools = false; Dirty(); }, BtnStyle.Normal, 26f, -1f, 13);
        }

        // 某位玩家在某區的持股數（容許區域代號大小寫不同；沒有就是 0）
        int Held(PlayerState p, string k)
        {
            if (p == null || p.st == null) return 0;
            int v;
            if (p.st.TryGetValue(k, out v)) return v;
            foreach (var kv in p.st) if (string.Equals(kv.Key, k, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return 0;
        }

        bool warnedHeld;
        // 如果伺服器送來的持股區域代號和 mapdata.json 完全對不上，在 Console 提醒一次（方便除錯）
        void WarnHeldKeys(GameSnap s)
        {
            if (warnedHeld) return;
            foreach (var p in s.P)
            {
                if (p.st == null || p.st.Count == 0) continue;
                bool any = false;
                foreach (var k in MapRepo.RegionKeys) if (p.st.ContainsKey(k)) any = true;
                if (!any) { warnedHeld = true; Debug.LogWarning("持股的區域代號和 mapdata.json 對不上，伺服器送來的是：" + string.Join(",", p.st.Keys)); return; }
            }
        }

        // ---------- 小地圖（左上角） ----------
        const float MapBox = 244f, MapPad = 8f;
        readonly RectTransform[] mmDots = new RectTransform[4];
        float mmOx, mmOy, mmU; Bounds2 mmB;

        void BuildMinimap(RectTransform rt)
        {
            var s = gc.S; var md = gc.CurrentMap;
            for (int i = 0; i < 4; i++) mmDots[i] = null;
            if (md == null || md.tiles.Count == 0) return;
            float W = MapBox + MapPad * 2f;
            var p = PanelAt(rt, TL, TL, new Vector2(10f, -10f), W, W, null);
            var lg = p.GetComponent<VerticalLayoutGroup>(); if (lg != null) lg.enabled = false;
            var gfx = UK.New("MiniMap", p).gameObject.AddComponent<ChartGraphic>();
            gfx.raycastTarget = false;
            UK.Abs(gfx.rectTransform, MapPad, MapPad, MapBox, MapBox);

            var b = md.bounds; mmB = b;
            float bw = b.x1 - b.x0 + 1f, bh = b.y1 - b.y0 + 1f;
            mmU = Mathf.Min(MapBox / bw, MapBox / bh);
            mmOx = (MapBox - bw * mmU) / 2f; mmOy = (MapBox - bh * mmU) / 2f;
            float u = mmU;
            foreach (var t in md.tiles)
            {
                float x = mmOx + (t.x - b.x0) * u + 1f, y = mmOy + (b.y1 - t.y) * u + 1f, side = u - 2f;
                Color c = Color.white;   // 非土地格（起點、股市、命運…）一律白色
                if (t.type == "land")
                {
                    Color rc = !string.IsNullOrEmpty(t.region) && MapRepo.Data.regions.ContainsKey(t.region) ? MapRepo.Hex(MapRepo.Data.regions[t.region].color) : c;
                    int o; string key = t.id.ToString();
                    if (s.owner.TryGetValue(key, out o) && o >= 0)
                    {
                        gfx.AddRect(x, y, side, side, PColor(o));                                              // 地主的顏色
                        gfx.AddRect(x + side * 0.3f, y + side * 0.3f, side * 0.4f, side * 0.4f, rc);            // 中間是區域色
                    }
                    else gfx.AddRect(x, y, side, side, MapRepo.Shade(rc, 0.8f));
                }
                else if (t.type == "gem")
                {
                    // 寶石格：白色菱形（頂點在格子四邊的中點）
                    float cx = x + side / 2f, cy = y + side / 2f, hh = side / 2f;
                    gfx.AddQuad(new Vector2(cx, cy - hh), new Vector2(cx + hh, cy), new Vector2(cx, cy + hh), new Vector2(cx - hh, cy), c);
                }
                else gfx.AddRect(x, y, side, side, c);
            }
            // 寶箱、骷髏
            Action<int, Color> mark = (id, col) =>
            {
                if (id < 0 || id >= md.tiles.Count) return;
                var t = md.tiles[id];
                float x = mmOx + (t.x - b.x0) * u + 1f, y = mmOy + (b.y1 - t.y) * u + 1f, side = u - 2f;
                gfx.AddRect(x + side * 0.5f, y, side * 0.5f, side * 0.5f, Color.black);
                gfx.AddRect(x + side * 0.5f + 1.5f, y + 1.5f, side * 0.5f - 3f, side * 0.5f - 3f, col);
            };
            if (s.chest >= 0 && s.pot > 0) mark(s.chest, new Color(1f, 0.85f, 0.2f));
            if (s.skull >= 0) mark(s.skull, Color.white);

            // 棋子圓點（位置在 UpdateMinimapDots 每幀更新）；輪到的人最後建，疊在最上面
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < s.P.Count && i < 4; i++)
                {
                    bool turn = s.turn == i && s.phase != "over";
                    if ((pass == 1) != turn) continue;
                    bool rich = s.P[i].alive && gc.Assets(i) >= MapRepo.Data.winAssets;
                    var im = UK.Img(p, UK.Round(PColor(i), rich ? UK.Gold : (turn ? UK.Accent : Color.white), rich ? 3f : 2f, 9), Color.white);
                    UK.Place(im.rectTransform, TL, C, Vector2.zero, new Vector2(16f, 16f));
                    mmDots[i] = im.rectTransform;
                }
        }

        void UpdateMinimapDots()
        {
            if (!gc.InGame || gc.board == null) return;
            var s = gc.S;
            for (int i = 0; i < 4; i++)
            {
                var d = mmDots[i];
                if (d == null) continue;
                Vector2 g = Vector2.zero;
                bool ok = i < s.P.Count && s.P[i].alive && gc.board.TokenGrid(i, out g);
                if (d.gameObject.activeSelf != ok) d.gameObject.SetActive(ok);
                if (!ok) continue;
                float x = MapPad + mmOx + (g.x - mmB.x0 + 0.5f) * mmU;
                float y = MapPad + mmOy + (mmB.y1 - g.y + 0.5f) * mmU;
                float sz = s.turn == i ? 20f : 15f;
                d.sizeDelta = new Vector2(sz, sz);
                d.anchoredPosition = new Vector2(x, -y);
            }
        }

        void BuildLog(RectTransform rt)
        {
            var s = gc.S;
            if (!showLog)
            {
                var hp = PanelAt(rt, BL, BL, new Vector2(10f, 10f), 110f, 0f);
                B(hp, "顯示紀錄", () => { showLog = true; Dirty(); }, BtnStyle.Normal, 28f, -1f, 14);
                return;
            }
            var p = PanelAt(rt, BL, BL, new Vector2(10f, 10f), 380f, 216f);
            var head = UK.Row(p, 6);
            L(head, "紀錄", 18, UK.Gold, FontStyle.Bold);
            UK.Flex(head);
            B(head, "隱藏", () => { showLog = false; Dirty(); }, BtnStyle.Normal, 24f, 60f, 13);
            var sc = ScrollBox(p, 160f, "log");
            for (int i = 0; i < s.logs.Count && i < 14; i++) L(sc, Clean(s.logs[i]), i == 0 ? 14 : 12, i == 0 ? Color.white : UK.Dim);
        }

        // 平局投票橫幅
        void BuildDrawVote(RectTransform rt)
        {
            var d = gc.Draw;
            var seat = gc.Room.seats[gc.Me];
            var p = PanelAt(rt, C, C, new Vector2(0f, 150f), 500f, 0f);
            L(p, d.by + " 發起了平局投票", 17, Color.white, FontStyle.Bold);
            L(p, "需要 " + d.need + " 位真人同意（共 " + d.humans + " 位）。已同意 " + d.yes.Count + "、已反對 " + d.no.Count + "，約 " + d.left + " 秒後逾時取消。", 13, UK.Dim);
            if (string.IsNullOrEmpty(d.mine) && !seat.ai && !seat.away)
            {
                var r = UK.Row(p, 8);
                B(r, "同意平局", () => gc.DrawVote(true), BtnStyle.Primary, 36f);
                B(r, "不同意", () => gc.DrawVote(false), BtnStyle.Normal, 36f);
            }
            else if (!string.IsNullOrEmpty(d.mine)) L(p, "你已投「" + (d.mine == "yes" ? "同意" : "不同意") + "」，等待其他玩家…", 13, UK.Dim);
        }
    }
}
