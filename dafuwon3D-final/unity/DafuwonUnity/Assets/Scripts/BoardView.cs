using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace Dafuwon
{
    public class TileId : MonoBehaviour { public int id; }

    // 3D 棋盤：用基本形狀（方塊、圓柱、球）拼出格子、道路、建築、棋子與場景裝飾。
    // 想換成美術模型，只要改這個檔案；GameController／GameUI 不受影響。
    public class BoardView : MonoBehaviour
    {
        public const float Cell = 2.4f;        // 格子中心間距（地圖座標 1 單位 = 2.4 公尺）
        public const float TileSize = 2.0f;
        // 格子上文字的大小與底板（想再大一點或小一點，改這四個數字就好）
        const float NameCharSize = 0.070f, SubCharSize = 0.056f, PlateW = 1.56f, LabelZ = 0.60f;
        const float TopY = 0.205f;             // 格子頂面高度

        public GameController gc;
        public Action<int> OnTileClicked;
        public Func<Vector2, bool> PointerOverUI;     // 滑鼠是否在 UI 上（在 UI 上就不處理 3D 點擊）
        public Func<TileDef, double> TollFn;          // 目前過路費（由 GameController 提供）
        public string HttpBase = "http://localhost:3000";   // 用來下載棋子圖片 /img/pN.png
        public bool Follow = true;                    // 鏡頭是否輕輕跟著目前行動的玩家
        public Func<bool> IsTyping;                   // 玩家正在輸入框打字時回傳 true（此時不處理鍵盤快捷鍵）

        public int HoverTile { get; private set; }
        public bool IsDemo { get; private set; }
        public bool HasMap { get { return map != null && !IsDemo; } }
        public string MapId { get { return map != null ? map.id : ""; } }
        public int PicCount { get { return picCache.Count; } }

        // ---------- 內部資料 ----------
        class Token
        {
            public GameObject go;
            public Transform sprite, tagT, tagBack, ring, shadow;
            public Renderer spriteRend, bodyRend, ringRend;
            public TextMesh nameMesh, restMesh;
            public Vector3 target;
            public int pic = -1;
            public bool applied, placed, active;
            public string name = "";
            public float spriteH = 1.5f, spriteW = 1.5f;
            public int tile = -1;                          // 目前（邏輯上）所在格
            public readonly Queue<int> route = new Queue<int>();   // 還沒走完的格子
            public bool hopping;
            public float hopT, hopDur = 0.24f, hopH = 0.45f, squash;
            public Vector3 hopFrom, hopTo;
            // 3D 角色（有放角色檔案時才會用；沒有就維持 2D 圖片）
            public Transform model;
            public Animation anim;
            public AnimationState animSt;
            public bool useModel, loading, frozen;
            public float curYaw, faceYaw, idleT, modelH = 1.7f;
        }

        class TileView
        {
            public TileDef def;
            public Transform root;
            public Renderer top;
            public Color baseColor;
            public TextMesh nameMesh, subMesh;
            public GameObject namePlate, subPlate;   // 字底下的淺色底板（讓字在任何格子顏色上都清楚）
            public Transform frame, sign, bld, decor, spinner, arrow;
            public Renderer[] frameRend;
            public Transform[] bars;
            public float[] barH;
            public int bldKey = -1;
            public float popT = 1f;
            public int kind;          // 1 起點 2 股市 3 寶石 4 命運 5 樂透 6 休息
            public float phase;
            public TextMesh restMesh, floatMesh;
            public Transform floatBack;
            public string nameCache = "", subCache = "", floatCache = "";
            public int lastLv = -1;
        }

        class LabelRef { public Transform t; public Vector3 center; public Vector3 off; }

        Transform root;
        MapDef map;
        bool twMode;
        Camera cam;
        Vector3 center, boardCenter, tCenter;
        float yaw, pitch = 55f, dist = 16f;
        float tYaw, tPitch = 55f, tDist = 16f, homeDist = 16f;
        bool manualPan;
        int followIdx = -1;
        int lastHover = -1;

        readonly Dictionary<int, TileView> tiles = new Dictionary<int, TileView>();
        readonly List<TileView> tileList = new List<TileView>();
        readonly List<LabelRef> labels = new List<LabelRef>();
        readonly List<Transform> faceCam = new List<Transform>();
        readonly List<Token> tokens = new List<Token>();
        readonly Dictionary<int, Texture2D> picCache = new Dictionary<int, Texture2D>();
        readonly HashSet<int> picLoading = new HashSet<int>();
        HashSet<int> choiceSet = new HashSet<int>();

        // 材質共用（棋盤上幾百個物件只用幾十種材質）
        Material matBase, particleMat, skyMat;
        readonly Dictionary<int, Material> matCache = new Dictionary<int, Material>();
        Light sun;
        GameSnap snap;
        float dayCont = 0.2f;
        int lastRollSeq = -1;
        GameObject diceGo; Transform diceRoot;
        float diceT0 = -100f; int diceVal; Vector3 diceBase, diceSpin; Quaternion diceFinal;
        float shotUntil, shotFactor = 0.55f; Vector3 shotCenter;
        const float MoveZoomDist = 10f;          // 棋子移動時鏡頭拉近到這個距離（數字越小越近）
        float moveHoldUntil; int moveIdx = -1;
        float shakeUntil, shakeMag;
        float nextSparkle, nextSmoke, confettiUntil, nextConfetti;
        bool confettiShown, aucShot;
        int prevSkull = -1, prevChest = -1;
        static readonly float[] BldHeight = { 0.6f, 0.85f, 1.1f, 1.95f, 3.1f, 4.9f };   // 各等級建築高度（浮動名牌用）

        // 3D 角色：解析過的模型（null 代表載入失敗，不再重試）。模型朝向：角色原始面向 +X，所以預設要轉 -90 度才會朝向前進方向。
        readonly Dictionary<int, GlbModel> modelCache = new Dictionary<int, GlbModel>();
        float modelYaw = -90f;
        const float RunSpeed = 2.0f;

        GameObject chestGo, skullGo;
        Transform chestRing, skullRing;
        TextMesh chestText;
        Vector3 chestPos, skullPos;
        bool chestOn, skullOn;

        // ================= 初始化：鏡頭、燈光 =================
        GameSnap lastSnap; List<SeatInfo> lastSeats; int seenPieceVer;

        void Awake()
        {
            PieceCatalog.Host = this;
            HoverTile = -1;
            modelYaw = PlayerPrefs.GetFloat("wm_modelyaw", -90f);
            cam = Camera.main;
            if (cam == null)
            {
                var g = new GameObject("Main Camera");
                g.tag = "MainCamera";
                cam = g.AddComponent<Camera>();
                g.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.12f, 0.19f);
            var skySh = Shader.Find("Skybox/Procedural");
            if (skySh != null)
            {
                skyMat = new Material(skySh);
                skyMat.SetFloat("_SunSize", 0.05f);
                skyMat.SetFloat("_AtmosphereThickness", 1.0f);
                RenderSettings.skybox = skyMat;
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.52f, 0.56f, 0.66f);

            Light light = null;
            var existing = GameObject.Find("Directional Light");
            if (existing != null) light = existing.GetComponent<Light>();
            if (light == null)
            {
                var l = new GameObject("Directional Light");
                light = l.AddComponent<Light>();
                light.type = LightType.Directional;
            }
            light.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            light.intensity = 1.05f;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.7f;
            sun = light;
            QualitySettings.shadowDistance = 120f;
        }

        // ================= 建立／清除 =================
        public void Clear()
        {
            if (root != null) Destroy(root.gameObject);
            root = null; map = null; IsDemo = false;
            tiles.Clear(); tileList.Clear(); labels.Clear(); faceCam.Clear(); tokens.Clear(); choiceSet.Clear();
            chestGo = null; skullGo = null; chestRing = null; skullRing = null; chestText = null;
            chestOn = false; skullOn = false;
            HoverTile = -1; lastHover = -1; followIdx = -1;
            diceGo = null; diceRoot = null; diceT0 = -100f; lastRollSeq = -1; lastSnap = null; lastSeats = null;
            confettiShown = false; confettiUntil = 0f; aucShot = false; prevSkull = -1; prevChest = -1;
            shotUntil = 0f; shakeUntil = 0f;
        }

        public Vector3 TilePos(int id)
        {
            var t = map.tiles[Mathf.Clamp(id, 0, map.tiles.Count - 1)];
            return new Vector3(t.x * Cell, 0f, t.y * Cell);
        }

        public void Build(MapDef m, bool tw)
        {
            BuildInternal(m, tw, false);
            tYaw = yaw = 0f; tPitch = pitch = 55f;
            tDist = dist = homeDist;
            tCenter = center = boardCenter;
            manualPan = false;
        }

        // 還沒進遊戲時的背景：一個慢慢旋轉、隨機蓋了些房子的棋盤
        public void ShowDemo()
        {
            if (IsDemo && map != null) return;
            if (MapRepo.Data == null || MapRepo.Data.maps.Count == 0) return;
            MapDef m = null;
            if (!MapRepo.Data.maps.TryGetValue("heart", out m) || m == null)
                foreach (var kv in MapRepo.Data.maps) { m = kv.Value; break; }
            if (m == null) return;
            BuildInternal(m, false, true);
            tPitch = 42f; tDist = homeDist * 1.05f; tCenter = boardCenter;
            manualPan = false;

            var s = new GameSnap();
            var seats = new List<SeatInfo>();
            for (int i = 0; i < 4; i++) seats.Add(new SeatInfo { name = "", color = i, pic = i });
            int n = 0;
            foreach (var t in m.tiles)
            {
                if (t.type != "land") continue;
                n++;
                if (n % 3 == 0) continue;
                s.owner[t.id.ToString()] = n % 4;
                s.lv[t.id.ToString()] = (n * 5) % 6;
            }
            Refresh(s, seats, new RulesInfo());
        }

        void BuildInternal(MapDef m, bool tw, bool demo)
        {
            Clear();
            map = m; IsDemo = demo; twMode = tw;
            root = new GameObject("Board").transform;   // 不掛在別的物件底下，確保位置一定在世界原點

            var b = m.bounds;
            boardCenter = new Vector3((b.x0 + b.x1) / 2f * Cell, 0f, (b.y0 + b.y1) / 2f * Cell);
            float extent = Mathf.Max(b.x1 - b.x0, b.y1 - b.y0) * Cell + 5f;
            homeDist = extent * 1.15f;
            if (cam != null && (center == Vector3.zero)) center = boardCenter;

            BuildGround(m);
            BuildRoads(m);
            foreach (var t in m.tiles) BuildTile(t);
            BuildScenery(m);
        }

        void BuildGround(MapDef m)
        {
            var b = m.bounds;
            float w = (b.x1 - b.x0) * Cell + 5f, h = (b.y1 - b.y0) * Cell + 5f;
            Prim(PrimitiveType.Cube, "Ground", root, boardCenter + Vector3.down * 0.55f, new Vector3(w + 34f, 0.6f, h + 34f), new Color(0.15f, 0.30f, 0.27f), false);
            Prim(PrimitiveType.Cube, "PlatformRim", root, boardCenter + Vector3.down * 0.22f, new Vector3(w + 0.5f, 0.3f, h + 0.5f), new Color(0.82f, 0.74f, 0.55f), false);
            Prim(PrimitiveType.Cube, "Platform", root, boardCenter + Vector3.down * 0.18f, new Vector3(w, 0.3f, h), new Color(0.24f, 0.31f, 0.38f), false);
        }

        void BuildRoads(MapDef m)
        {
            for (int i = 0; i < m.adj.Count; i++)
            {
                foreach (int j in m.adj[i])
                {
                    if (j <= i) continue;
                    Vector3 a = TilePos(i), c = TilePos(j);
                    var link = Prim(PrimitiveType.Cube, "Link" + i + "_" + j, root, (a + c) / 2f + Vector3.up * 0.04f,
                        new Vector3(0.5f, 0.06f, Vector3.Distance(a, c)), new Color(0.42f, 0.46f, 0.52f), false);
                    link.transform.rotation = Quaternion.LookRotation(c - a);

                    // 路中間的虛線（只畫在格子與格子之間露出來的部分）
                    Vector3 dir = (c - a).normalized;
                    float len = Vector3.Distance(a, c);
                    for (float d = 0.15f; d < len; d += 0.32f)
                    {
                        Vector3 p = a + dir * d;
                        bool inA = Mathf.Abs(p.x - a.x) < 1.06f && Mathf.Abs(p.z - a.z) < 1.06f;
                        bool inC = Mathf.Abs(p.x - c.x) < 1.06f && Mathf.Abs(p.z - c.z) < 1.06f;
                        if (inA || inC) continue;
                        var dash = Prim(PrimitiveType.Cube, "Dash", root, p + Vector3.up * 0.08f, new Vector3(0.07f, 0.02f, 0.2f), new Color(0.92f, 0.9f, 0.7f), false);
                        dash.transform.rotation = Quaternion.LookRotation(dir);
                    }
                }
            }
        }

        Color TileColor(TileDef t)
        {
            var d = MapRepo.Data;
            switch (t.type)
            {
                case "land":
                    return t.region != null && d.regions.ContainsKey(t.region) ? MapRepo.Hex(d.regions[t.region].color) : Color.white;
                case "start": return MapRepo.Hex("#8fdc8f");
                case "stock": return MapRepo.Hex("#8bbcf2");
                case "gem":
                    return t.gem != null && d.gems.ContainsKey(t.gem) ? Color.Lerp(MapRepo.Hex(d.gems[t.gem].color), Color.white, 0.55f) : Color.white;
                case "fate": return MapRepo.Hex("#c4a0e8");
                case "lotto": return MapRepo.Hex("#f6dc62");
                case "rest": return MapRepo.Hex("#cfc8ec");
                default: return MapRepo.Hex("#eeeeee");
            }
        }

        GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 lp, Vector3 ls, Color color, bool collider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            go.transform.localScale = ls;
            go.GetComponent<Renderer>().sharedMaterial = MatFor(color);   // 共用材質；之後要改色的物件用 .material 會自動複製一份
            if (!collider) { var c = go.GetComponent<Collider>(); if (c != null) Destroy(c); }
            return go;
        }

        Material MatFor(Color c)
        {
            Color32 k = c;
            int key = (k.r << 24) | (k.g << 16) | (k.b << 8) | k.a;
            Material m;
            if (matCache.TryGetValue(key, out m) && m != null) return m;
            if (matBase == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                matBase = tmp.GetComponent<Renderer>().sharedMaterial;
                Destroy(tmp);
            }
            m = new Material(matBase);
            m.color = c;
            matCache[key] = m;
            return m;
        }

        Material ParticleMat()
        {
            if (particleMat != null) return particleMat;
            var sh = Shader.Find("Sprites/Default");
            particleMat = sh != null ? new Material(sh) : new Material(MatFor(Color.white));
            return particleMat;
        }

        TextMesh MakeText(Transform parent, string name, Vector3 lp, int fontSize, float charSize, Color color)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = lp;
            var tm = g.AddComponent<TextMesh>();
            tm.font = MapRepo.CjkFont;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.fontStyle = FontStyle.Bold;   // 棋盤上的字也全部粗體
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            tm.text = "";
            g.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            return tm;
        }

        // ---------- 單一格子 ----------
        void BuildTile(TileDef t)
        {
            var tv = new TileView { def = t, phase = t.id * 0.9f };
            var g = new GameObject("Tile" + t.id);
            g.transform.SetParent(root, false);
            g.transform.position = TilePos(t.id);
            tv.root = g.transform;

            Color col = TileColor(t);
            tv.baseColor = col;
            Prim(PrimitiveType.Cube, "Base", g.transform, Vector3.zero, new Vector3(TileSize, 0.30f, TileSize), MapRepo.Shade(col, 0.55f), false);
            var top = Prim(PrimitiveType.Cube, "Top", g.transform, new Vector3(0f, 0.17f, 0f), new Vector3(TileSize - 0.14f, 0.07f, TileSize - 0.14f), col, true);
            top.AddComponent<TileId>().id = t.id;
            tv.top = top.GetComponent<Renderer>();

            Vector3 lc = TilePos(t.id) + Vector3.up * (TopY + 0.03f);
            var dark = new Color(0.04f, 0.04f, 0.07f);
            tv.nameMesh = MakeText(root, "Name" + t.id, lc, 64, NameCharSize, dark);
            tv.subMesh = MakeText(root, "Sub" + t.id, lc, 64, SubCharSize, new Color(0.10f, 0.12f, 0.20f));
            tv.namePlate = Prim(PrimitiveType.Quad, "NamePlate" + t.id, root, lc, new Vector3(PlateW, 0.36f, 1f), new Color(0.98f, 0.98f, 0.95f), false);
            tv.subPlate = Prim(PrimitiveType.Quad, "SubPlate" + t.id, root, lc, new Vector3(PlateW, 0.32f, 1f), new Color(1f, 0.95f, 0.72f), false);
            labels.Add(new LabelRef { t = tv.namePlate.transform, center = lc, off = new Vector3(0f, -0.02f, LabelZ) });
            labels.Add(new LabelRef { t = tv.subPlate.transform, center = lc, off = new Vector3(0f, -0.02f, -LabelZ) });
            labels.Add(new LabelRef { t = tv.nameMesh.transform, center = lc, off = new Vector3(0f, 0f, LabelZ) });
            labels.Add(new LabelRef { t = tv.subMesh.transform, center = lc, off = new Vector3(0f, 0f, -LabelZ) });

            if (t.type == "land") BuildLandParts(tv);
            else BuildDecor(tv);

            tiles[t.id] = tv;
            tileList.Add(tv);
        }

        void BuildLandParts(TileView tv)
        {
            // 擁有者外框（四根細條）
            var f = new GameObject("Frame").transform;
            f.SetParent(tv.root, false);
            f.localPosition = new Vector3(0f, TopY + 0.04f, 0f);
            float e = (TileSize - 0.14f) / 2f - 0.07f, len = TileSize - 0.14f;
            var rends = new Renderer[4];
            Vector3[] pos = { new Vector3(0, 0, e), new Vector3(0, 0, -e), new Vector3(e, 0, 0), new Vector3(-e, 0, 0) };
            Vector3[] scl = { new Vector3(len, 0.08f, 0.14f), new Vector3(len, 0.08f, 0.14f), new Vector3(0.14f, 0.08f, len), new Vector3(0.14f, 0.08f, len) };
            for (int i = 0; i < 4; i++) rends[i] = Prim(PrimitiveType.Cube, "Bar" + i, f, pos[i], scl[i], Color.white, false).GetComponent<Renderer>();
            tv.frame = f; tv.frameRend = rends;
            f.gameObject.SetActive(false);

            // 無主土地：中央放兩枚金幣，一眼看出「可以買」
            var s = new GameObject("Sign").transform;
            s.SetParent(tv.root, false);
            s.localPosition = new Vector3(0f, TopY, 0f);
            var gold = new Color(1f, 0.82f, 0.25f);
            Prim(PrimitiveType.Cylinder, "Coin1", s, new Vector3(0f, 0.03f, 0f), new Vector3(0.6f, 0.03f, 0.6f), gold, false);
            Prim(PrimitiveType.Cylinder, "Coin2", s, new Vector3(0.12f, 0.09f, 0.1f), new Vector3(0.55f, 0.03f, 0.55f), MapRepo.Shade(gold, 0.92f), false);
            tv.sign = s;
        }

        void BuildDecor(TileView tv)
        {
            var t = tv.def;
            var d = new GameObject("Decor").transform;
            d.SetParent(tv.root, false);
            d.localPosition = new Vector3(0f, TopY, 0f);
            tv.decor = d;
            switch (t.type)
            {
                case "start":
                    tv.kind = 1;
                    Prim(PrimitiveType.Cylinder, "Pad", d, new Vector3(0f, 0.03f, 0f), new Vector3(1.2f, 0.03f, 1.2f), new Color(0.35f, 0.65f, 0.38f), false);
                    Prim(PrimitiveType.Cylinder, "Pole", d, new Vector3(-0.1f, 0.55f, 0f), new Vector3(0.07f, 0.55f, 0.07f), new Color(0.95f, 0.95f, 0.95f), false);
                    Prim(PrimitiveType.Cube, "Flag", d, new Vector3(0.18f, 0.92f, 0f), new Vector3(0.55f, 0.3f, 0.04f), new Color(0.92f, 0.2f, 0.2f), false);
                    break;
                case "stock":
                    tv.kind = 2;
                    float[] hs = { 0.35f, 0.6f, 0.85f };
                    Color[] cs = { new Color(0.9f, 0.35f, 0.35f), new Color(0.3f, 0.75f, 0.5f), new Color(0.3f, 0.5f, 0.9f) };
                    tv.bars = new Transform[3]; tv.barH = hs;
                    for (int i = 0; i < 3; i++)
                        tv.bars[i] = Prim(PrimitiveType.Cube, "Bar" + i, d, new Vector3(-0.45f + i * 0.45f, hs[i] * 0.5f, 0f), new Vector3(0.3f, hs[i], 0.3f), cs[i], false).transform;
                    break;
                case "gem":
                    tv.kind = 3;
                    Color gc2 = t.gem != null ? MapRepo.GemColor(t.gem) : Color.white;
                    Prim(PrimitiveType.Cylinder, "Stand", d, new Vector3(0f, 0.05f, 0f), new Vector3(0.7f, 0.05f, 0.7f), new Color(0.35f, 0.35f, 0.4f), false);
                    tv.spinner = Prim(PrimitiveType.Cube, "Gem", d, new Vector3(0f, 0.8f, 0f), Vector3.one * 0.55f, gc2, false).transform;
                    break;
                case "fate":
                    tv.kind = 4;
                    Prim(PrimitiveType.Cylinder, "Stand", d, new Vector3(0f, 0.05f, 0f), new Vector3(0.7f, 0.05f, 0.7f), new Color(0.35f, 0.25f, 0.5f), false);
                    tv.spinner = Prim(PrimitiveType.Sphere, "Orb", d, new Vector3(0f, 0.8f, 0f), Vector3.one * 0.65f, new Color(0.6f, 0.3f, 0.95f), false).transform;
                    break;
                case "lotto":
                    tv.kind = 5;
                    Prim(PrimitiveType.Cylinder, "Stand", d, new Vector3(0f, 0.05f, 0f), new Vector3(0.8f, 0.05f, 0.8f), new Color(0.75f, 0.55f, 0.1f), false);
                    tv.spinner = Prim(PrimitiveType.Sphere, "Ball", d, new Vector3(0f, 0.8f, 0f), Vector3.one * 0.7f, new Color(1f, 0.82f, 0.2f), false).transform;
                    break;
                case "rest":
                    tv.kind = 6;
                    Prim(PrimitiveType.Cylinder, "Cushion", d, new Vector3(0f, 0.1f, 0f), new Vector3(1.1f, 0.1f, 1.1f), new Color(0.6f, 0.55f, 0.85f), false);
                    Prim(PrimitiveType.Sphere, "Pillow", d, new Vector3(0.25f, 0.3f, 0f), new Vector3(0.5f, 0.28f, 0.4f), new Color(0.97f, 0.97f, 1f), false);
                    var zz = MakeText(d, "Zz", new Vector3(0f, 1.0f, 0f), 64, 0.05f, new Color(0.35f, 0.3f, 0.6f));
                    zz.text = "Zz";
                    faceCam.Add(zz.transform);
                    break;
            }
        }

        // 場景裝飾：平台外圍隨機種幾棵樹（固定亂數種子，每次畫面一樣）
        void BuildScenery(MapDef m)
        {
            var b = m.bounds;
            float hx = ((b.x1 - b.x0) * Cell + 5f) / 2f, hz = ((b.y1 - b.y0) * Cell + 5f) / 2f;
            var rnd = new System.Random(12345 + m.tiles.Count * 31);
            var placed = new List<Vector2>();
            int tries = 0;
            while (placed.Count < 26 && tries++ < 400)
            {
                float x = (float)(rnd.NextDouble() * 2 - 1) * (hx + 15f);
                float z = (float)(rnd.NextDouble() * 2 - 1) * (hz + 15f);
                if (Mathf.Abs(x) < hx + 1.5f && Mathf.Abs(z) < hz + 1.5f) continue;
                bool ok = true;
                foreach (var p in placed) if (Vector2.Distance(p, new Vector2(x, z)) < 3f) { ok = false; break; }
                if (!ok) continue;
                placed.Add(new Vector2(x, z));
                float s = 0.8f + (float)rnd.NextDouble() * 0.7f;
                Vector3 bp = boardCenter + new Vector3(x, -0.25f, z);
                var tree = new GameObject("Tree").transform;
                tree.SetParent(root, false);
                tree.position = bp;
                Prim(PrimitiveType.Cylinder, "Trunk", tree, new Vector3(0f, 0.5f * s, 0f), new Vector3(0.3f * s, 0.5f * s, 0.3f * s), new Color(0.45f, 0.30f, 0.18f), false);
                float gshade = 0.55f + (float)rnd.NextDouble() * 0.3f;
                Prim(PrimitiveType.Sphere, "Leaf", tree, new Vector3(0f, 1.5f * s, 0f), Vector3.one * (1.5f * s), new Color(0.2f, gshade, 0.3f), false);
            }

            // 遠山：立在尖角上的方塊，圍成一圈
            float ring = Mathf.Max(hx, hz) + 38f;
            for (int i = 0; i < 12; i++)
            {
                float ang = (i + (float)rnd.NextDouble() * 0.6f) / 12f * Mathf.PI * 2f;
                float sz = 10f + (float)rnd.NextDouble() * 10f;
                float rr = ring + (float)rnd.NextDouble() * 18f;
                var mt = Prim(PrimitiveType.Cube, "Mountain", root, boardCenter + new Vector3(Mathf.Cos(ang) * rr, -sz * 0.45f, Mathf.Sin(ang) * rr), Vector3.one * sz,
                    Color.Lerp(new Color(0.34f, 0.42f, 0.55f), new Color(0.5f, 0.58f, 0.7f), (float)rnd.NextDouble()), false);
                mt.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 90f, 0f) * Quaternion.Euler(35.264f, 0f, 45f);
            }
        }

        // ================= 依伺服器狀態更新 =================
        public void Refresh(GameSnap s, List<SeatInfo> seats, RulesInfo rules)
        {
            if (map == null || s == null || seats == null) return;
            var r = rules ?? new RulesInfo();
            snap = s;

            foreach (var tv in tileList)
            {
                if (tv.def.type == "land") UpdateLand(tv, s, seats);
                else if (tv.def.type == "lotto")
                {
                    string sub = s.lotto != null ? "$" + s.lotto.pot.ToString("N0") : "";
                    SetSub(tv, sub, new Color(0.10f, 0.12f, 0.20f));
                    SetText(tv.nameMesh, ref tv.nameCache, MapRepo.TileName(tv.def, twMode));
                }
                else
                {
                    SetText(tv.nameMesh, ref tv.nameCache, MapRepo.TileName(tv.def, twMode));
                    SetSub(tv, tv.def.sub ?? "", new Color(0.10f, 0.12f, 0.20f));
                }
            }
            lastSnap = s; lastSeats = seats;
            UpdateTokens(s, seats);
            UpdateMarkers(s, r);
            if (!IsDemo) UpdateEvents(s, r);
        }

        // ---------- 依狀態變化觸發特效：骰子、骷髏、寶箱、拍賣、勝利 ----------
        void UpdateEvents(GameSnap s, RulesInfo r)
        {
            // 擲骰：3D 骰子在行動中的棋子上方滾動
            if (lastRollSeq < 0 || s.rollSeq < lastRollSeq) lastRollSeq = s.rollSeq;
            else if (s.rollSeq > lastRollSeq)
            {
                lastRollSeq = s.rollSeq;
                if (s.turn >= 0 && s.turn < tokens.Count && tokens[s.turn].go != null) StartDice(s.dice, tokens[s.turn].go.transform.position);
            }

            // 骷髏換位置：如果有人剛好站在舊位置上 = 被詛咒，畫面震動 + 紫煙
            if (r.skull && prevSkull >= 0 && s.skull != prevSkull)
            {
                bool hit = false;
                foreach (var p in s.P) if (p.alive && p.pos == prevSkull) { hit = true; break; }
                if (hit)
                {
                    Vector3 sp = TilePos(prevSkull) + Vector3.up * TopY;
                    Burst(sp + Vector3.up * 0.6f, new Color(0.55f, 0.2f, 0.85f), 40, 3.5f, 1.2f, -0.2f, 0.28f, 0.4f, true);
                    Shake(0.35f, 0.6f);
                    Shot(sp, 0.55f, 1.8f);
                }
            }
            prevSkull = r.skull ? s.skull : -1;

            // 寶箱換位置／被領走：有人停在舊位置 = 開箱
            if (r.chest && prevChest >= 0 && s.chest != prevChest)
            {
                bool hit = false;
                foreach (var p in s.P) if (p.alive && p.pos == prevChest) { hit = true; break; }
                if (hit)
                {
                    Vector3 cp = TilePos(prevChest) + Vector3.up * TopY;
                    Burst(cp + Vector3.up * 0.8f, new Color(1f, 0.85f, 0.25f), 50, 4.5f, 1.3f, 1.2f, 0.2f, 0.4f, true);
                    Shot(cp, 0.55f, 1.8f);
                }
            }
            prevChest = r.chest ? s.chest : -1;

            // 拍賣開始：鏡頭拉近那塊地
            if (s.auc != null && !aucShot) { aucShot = true; Shot(TilePos(s.auc.id), 0.5f, 3.5f); }
            if (s.auc == null) aucShot = false;

            // 遊戲結束：彩帶
            if (s.phase == "over" && !confettiShown) { confettiShown = true; confettiUntil = Time.time + 4.5f; }
            if (s.phase != "over") confettiShown = false;
        }

        // ---------- 粒子特效（程式碼生成，不需要任何素材） ----------
        public void Burst(Vector3 pos, Color c, int count, float speed, float life, float gravity, float size, float radius, bool up)
        {
            Burst(pos, c, c, count, speed, life, gravity, size, radius, up);
        }

        public void Burst(Vector3 pos, Color c1, Color c2, int count, float speed, float life, float gravity, float size, float radius, bool up)
        {
            var go = new GameObject("Fx");
            go.transform.position = pos;
            if (up) go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);   // 錐形往上噴
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = life;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(count, 8);
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 200)) });
            var sh = ps.shape;
            if (up) { sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 28f; sh.radius = radius; }
            else { sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius; }
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.material = ParticleMat();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            Destroy(go, life + 1.5f);
        }

        // 錢進出：棋子身上噴金幣（金額越大噴越多）；收到錢往上噴，付出錢往四周灑
        public void MoneyFx(int seat, double amt)
        {
            if (IsDemo || seat < 0 || seat >= tokens.Count || tokens[seat].go == null || !tokens[seat].go.activeSelf) return;
            Vector3 p = tokens[seat].go.transform.position + Vector3.up * 1.0f;
            int n = Mathf.Clamp(6 + (int)(Math.Abs(amt) / 400.0), 6, 40);
            Color gold = new Color(1f, 0.82f, 0.2f);
            if (amt > 0) Burst(p, gold, new Color(1f, 0.95f, 0.5f), n, 3.5f, 1.1f, 1.4f, 0.17f, 0.3f, true);
            else Burst(p, new Color(1f, 0.55f, 0.15f), gold, n, 3f, 1.0f, 1.2f, 0.17f, 0.4f, false);
            if (Math.Abs(amt) >= 5000) Shot(tokens[seat].go.transform.position, 0.6f, 1.6f);
        }

        // ---------- 鏡頭演出 ----------
        public void Shot(Vector3 world, float distFactor, float secs)
        {
            shotCenter = new Vector3(world.x, 0f, world.z);
            shotFactor = distFactor;
            shotUntil = Time.time + secs;
        }

        public void Shake(float mag, float secs)
        {
            shakeMag = mag; shakeUntil = Time.time + secs;
        }

        // ---------- 3D 骰子 ----------
        static readonly Vector3[] DiceNormal =
        {
            Vector3.zero, Vector3.up, Vector3.back, Vector3.right, Vector3.left, Vector3.forward, Vector3.down   // 1..6
        };

        // 傳統骰子的點數排法：3x3 格（列優先，0~8）中哪幾格有點
        static readonly int[][] DicePips =
        {
            null,
            new[] { 4 },
            new[] { 0, 8 },
            new[] { 0, 4, 8 },
            new[] { 0, 2, 6, 8 },
            new[] { 0, 2, 4, 6, 8 },
            new[] { 0, 2, 3, 5, 6, 8 },
        };

        void EnsureDice()
        {
            if (diceGo != null || root == null) return;
            diceGo = new GameObject("Dice");
            diceGo.transform.SetParent(root, false);
            diceRoot = diceGo.transform;
            Prim(PrimitiveType.Cube, "Cube", diceRoot, Vector3.zero, Vector3.one * 0.95f, Color.white, false);   // 純白
            var pipCol = new Color(0.07f, 0.07f, 0.09f);
            for (int n = 1; n <= 6; n++)
            {
                Vector3 nrm = DiceNormal[n];
                // 這個面上的兩個方向軸
                Vector3 hint = (n == 1 || n == 6) ? Vector3.forward : Vector3.up;
                Vector3 u = Vector3.Cross(hint, nrm).normalized, v = Vector3.Cross(nrm, u).normalized;
                foreach (int cell in DicePips[n])
                {
                    float a = (cell % 3 - 1) * 0.25f, b = (cell / 3 - 1) * 0.25f;
                    var pip = Prim(PrimitiveType.Sphere, "Pip", diceRoot, nrm * 0.475f + u * a + v * b, new Vector3(0.2f, 0.2f, 0.07f), pipCol, false);
                    pip.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, nrm);   // 扁的那一側朝外
                }
            }
            diceGo.SetActive(false);
        }

        // 骰子還在滾、還沒停下來的這段時間，棋子不能動
        const float DiceSettle = 1.15f;
        bool DiceBusy()
        {
            return diceGo != null && diceGo.activeSelf && Time.time - diceT0 < DiceSettle;
        }

        void StartDice(int val, Vector3 over)
        {
            EnsureDice();
            if (diceGo == null) return;
            diceVal = Mathf.Clamp(val, 1, 6);
            diceBase = over + Vector3.up * 3.4f;
            diceT0 = Time.time;
            diceSpin = new Vector3(UnityEngine.Random.Range(500f, 900f), UnityEngine.Random.Range(400f, 800f), UnityEngine.Random.Range(300f, 700f));
            diceFinal = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Quaternion.FromToRotation(DiceNormal[diceVal], Vector3.up);
            diceGo.SetActive(true);
        }

        void AnimateDice()
        {
            if (diceGo == null || !diceGo.activeSelf) return;
            float age = Time.time - diceT0;
            if (age > 3.1f) { diceGo.SetActive(false); return; }
            Quaternion spin = Quaternion.Euler(diceSpin * age);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1.0f, age));
            diceRoot.rotation = Quaternion.Slerp(spin, diceFinal, k);
            float bounce = age < 1.0f ? Mathf.Abs(Mathf.Sin(age * 9f)) * (1f - age) * 1.3f : 0f;
            float scale = age < 2.6f ? 1f : Mathf.Clamp01(1f - (age - 2.6f) / 0.5f);
            diceRoot.position = diceBase + Vector3.up * bounce;
            diceRoot.localScale = Vector3.one * scale * 1.15f;
        }

        // ---------- 日夜 ----------
        void AnimateSky(float dt)
        {
            dayCont = 0.22f;   // 固定白天（已移除日夜輪替）
            float a = (dayCont - Mathf.Floor(dayCont)) * 360f;      // 0~180 白天、180~360 夜晚
            float h = Mathf.Sin(a * Mathf.Deg2Rad);                  // 太陽高度 -1..1
            float day = Mathf.Clamp01(h * 2f + 0.35f);
            if (sun != null)
            {
                if (h > 0f)
                {
                    sun.transform.rotation = Quaternion.Euler(Mathf.Lerp(10f, 170f, a / 180f), -35f, 0f);
                    sun.intensity = Mathf.Lerp(0.45f, 1.1f, Mathf.Clamp01(h * 1.5f));
                    sun.color = Color.Lerp(new Color(1f, 0.62f, 0.38f), new Color(1f, 0.96f, 0.88f), Mathf.Clamp01(h * 2.5f));
                }
                else
                {
                    sun.transform.rotation = Quaternion.Euler(50f, -35f, 0f);   // 夜裡改成月光
                    sun.intensity = 0.28f;
                    sun.color = new Color(0.55f, 0.65f, 1f);
                }
            }
            RenderSettings.ambientLight = Color.Lerp(new Color(0.16f, 0.2f, 0.34f), new Color(0.52f, 0.56f, 0.66f), day);
            if (skyMat != null)
            {
                skyMat.SetFloat("_Exposure", Mathf.Lerp(0.22f, 1.2f, day));
                skyMat.SetColor("_SkyTint", Color.Lerp(new Color(0.35f, 0.35f, 0.6f), new Color(0.5f, 0.5f, 0.5f), day));
                skyMat.SetColor("_GroundColor", Color.Lerp(new Color(0.1f, 0.12f, 0.18f), new Color(0.37f, 0.35f, 0.33f), day));
            }
        }

        static void SetText(TextMesh tm, ref string cache, string text)
        {
            if (tm == null || cache == text) return;
            cache = text;
            tm.text = text;
        }

        // 格子下方那行字（地價／等級＋過路費）：有字才顯示底板；字太長時自動縮小，不會超出格子
        void SetSub(TileView tv, string text, Color col)
        {
            SetText(tv.subMesh, ref tv.subCache, text);
            bool has = !string.IsNullOrEmpty(text);
            if (tv.subPlate != null && tv.subPlate.activeSelf != has) tv.subPlate.SetActive(has);
            if (tv.subMesh == null) return;
            if (tv.subMesh.color != col) tv.subMesh.color = col;
            float k = has ? Mathf.Min(1f, 8f / Mathf.Max(1, text.Length)) : 1f;
            float cs = SubCharSize * k;
            if (Mathf.Abs(tv.subMesh.characterSize - cs) > 0.0005f) tv.subMesh.characterSize = cs;
        }

        bool IsRestTile(int pos)
        {
            return map != null && map.tiles[Mathf.Clamp(pos, 0, map.tiles.Count - 1)].type == "rest";
        }

        void UpdateLand(TileView tv, GameSnap s, List<SeatInfo> seats)
        {
            var t = tv.def;
            string k = t.id.ToString();
            int o = -1, lvl = 0;
            bool owned = s.owner.TryGetValue(k, out o) && o >= 0 && o < seats.Count;
            s.lv.TryGetValue(k, out lvl);
            if (!owned) o = -1;
            lvl = Mathf.Clamp(lvl, 0, 5);

            tv.frame.gameObject.SetActive(owned);
            tv.sign.gameObject.SetActive(!owned);
            Color pc = owned ? MapRepo.PlayerColor(seats[o].color) : Color.white;
            if (owned) for (int i = 0; i < tv.frameRend.Length; i++) tv.frameRend[i].material.color = pc;

            int key = owned ? (o * 10 + lvl + 1) : 0;
            if (key != tv.bldKey)
            {
                bool first = tv.bldKey == -1;
                int prevKey = tv.bldKey;
                tv.popT = first ? 1f : 0f;
                tv.bldKey = key;
                RebuildBuilding(tv, owned, lvl, pc);
                if (!first && !IsDemo && owned)
                {
                    Vector3 tp = tv.root.position + Vector3.up * TopY;
                    if (prevKey == 0) Burst(tp + Vector3.up * 0.2f, pc, 26, 3.2f, 0.9f, 1.6f, 0.16f, 0.5f, true);   // 買地：地主顏色的煙火
                    else if (lvl > tv.lastLv)
                    {
                        Burst(tp + Vector3.up * 0.6f, new Color(1f, 0.9f, 0.4f), 34, 3.6f, 1.0f, 1.2f, 0.14f, 0.6f, true);   // 升級：金色光點
                        if (lvl >= 5) { Burst(tp + Vector3.up * 2f, new Color(1f, 0.95f, 0.6f), 60, 5f, 1.4f, 0.8f, 0.2f, 0.4f, true); Shot(tp, 0.5f, 2.2f); }
                    }
                }
            }
            tv.lastLv = owned ? lvl : -1;

            // 高樓（B 級以上）：地名改成浮在樓頂的名牌，不會被樓擋住
            bool floatName = owned && lvl >= 3;
            if (floatName && tv.floatMesh == null)
            {
                var ft = new GameObject("FloatName").transform;
                ft.SetParent(tv.root, false);
                tv.floatMesh = MakeText(ft, "Txt", Vector3.zero, 48, 0.045f, Color.white);
                var sh = Shader.Find("Sprites/Default");
                var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
                back.name = "Back";
                back.transform.SetParent(ft, false);
                back.transform.localPosition = new Vector3(0f, 0f, 0.02f);
                Destroy(back.GetComponent<Collider>());
                if (sh != null) { var bm = new Material(sh); bm.color = new Color(0f, 0f, 0f, 0.55f); back.GetComponent<Renderer>().material = bm; }
                tv.floatBack = back.transform;
                faceCam.Add(ft);
                tv.floatMesh.transform.parent.gameObject.SetActive(false);
            }
            if (tv.floatMesh != null)
            {
                var holder = tv.floatMesh.transform.parent;
                holder.gameObject.SetActive(floatName);
                if (floatName)
                {
                    holder.localPosition = new Vector3(0f, TopY + BldHeight[lvl] + 0.5f, 0f);
                    string fn = MapRepo.TileName(t, twMode);
                    if (tv.floatCache != fn)
                    {
                        tv.floatCache = fn;
                        tv.floatMesh.text = fn;
                        tv.floatBack.localScale = new Vector3(fn.Length * 0.17f + 0.35f, 0.34f, 1f);
                    }
                }
            }
            tv.nameMesh.gameObject.SetActive(!floatName);
            if (tv.namePlate != null) tv.namePlate.SetActive(!floatName);

            SetText(tv.nameMesh, ref tv.nameCache, MapRepo.TileName(t, twMode));
            string sub;
            if (!owned) sub = "$" + t.price.ToString("N0");
            else
            {
                string lname = MapRepo.Data.levels.Count > lvl ? MapRepo.Data.levels[lvl] : "?";
                sub = lname + "級";
                if (!IsDemo && TollFn != null) sub += " $" + TollFn(t).ToString("N0");
            }
            // 過路費用深紅色，未被購買的地價用深藍灰，一眼分得出來
            SetSub(tv, sub, owned ? new Color(0.70f, 0.05f, 0.05f) : new Color(0.10f, 0.12f, 0.20f));

            // 擁有者正在「休」格：他的土地上方浮出「休」字（別人踩到不用付過路費）
            bool restOwner = owned && o < s.P.Count && s.P[o].alive && IsRestTile(s.P[o].pos);
            if (restOwner && tv.restMesh == null)
            {
                tv.restMesh = MakeText(tv.root, "RestTag", new Vector3(0f, TopY + 1.6f, 0f), 64, 0.07f, new Color(1f, 0.62f, 0.15f));
                tv.restMesh.text = "休";
                faceCam.Add(tv.restMesh.transform);
            }
            if (tv.restMesh != null) tv.restMesh.gameObject.SetActive(restOwner);
        }

        void RebuildBuilding(TileView tv, bool owned, int lvl, Color ownerColor)
        {
            if (tv.bld != null) Destroy(tv.bld.gameObject);
            tv.bld = null;
            if (!owned) return;

            var b = new GameObject("Bld").transform;
            b.SetParent(tv.root, false);
            b.localPosition = new Vector3(0f, TopY, 0f);
            tv.bld = b;

            Color body = lvl == 0 ? ownerColor : MapRepo.Lighten(MapRepo.LevelColor(lvl), 0.3f);
            Color dk = MapRepo.Shade(body, 0.72f);
            Color band = new Color(0.55f, 0.82f, 0.95f);
            Color glass = new Color(0.45f, 0.7f, 0.85f);
            Color gold = new Color(1f, 0.82f, 0.25f);

            switch (lvl)
            {
                case 0:   // 平地：只插一面擁有者顏色的小旗
                    Prim(PrimitiveType.Cylinder, "Pole", b, new Vector3(0f, 0.3f, 0f), new Vector3(0.05f, 0.3f, 0.05f), new Color(0.9f, 0.9f, 0.9f), false);
                    Prim(PrimitiveType.Cube, "Flag", b, new Vector3(0.2f, 0.5f, 0f), new Vector3(0.38f, 0.22f, 0.04f), ownerColor, false);
                    break;
                case 1:   // D 平房：矮矮的小屋（高約 0.8）
                    Prim(PrimitiveType.Cube, "Body", b, new Vector3(0f, 0.2f, 0f), new Vector3(0.75f, 0.4f, 0.7f), body, false);
                    var roof = Prim(PrimitiveType.Cube, "Roof", b, new Vector3(0f, 0.4f, 0f), new Vector3(0.55f, 0.55f, 0.8f), ownerColor, false);
                    roof.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    Prim(PrimitiveType.Cube, "Door", b, new Vector3(0f, 0.12f, -0.36f), new Vector3(0.16f, 0.24f, 0.03f), dk, false);
                    break;
                case 2:   // C 兩層樓（高約 1.0）
                    Prim(PrimitiveType.Cube, "Body", b, new Vector3(0f, 0.45f, 0f), new Vector3(0.85f, 0.9f, 0.8f), body, false);
                    Prim(PrimitiveType.Cube, "Band", b, new Vector3(0f, 0.45f, 0f), new Vector3(0.87f, 0.07f, 0.82f), band, false);
                    Prim(PrimitiveType.Cube, "Roof", b, new Vector3(0f, 0.93f, 0f), new Vector3(0.93f, 0.06f, 0.88f), ownerColor, false);
                    Prim(PrimitiveType.Cube, "Box", b, new Vector3(0.22f, 1.04f, 0f), new Vector3(0.22f, 0.16f, 0.22f), dk, false);
                    break;
                case 3:   // B 中樓（高約 1.9）
                    Prim(PrimitiveType.Cube, "Body", b, new Vector3(0f, 0.75f, 0f), new Vector3(0.95f, 1.5f, 0.9f), body, false);
                    for (int i = 0; i < 4; i++) Prim(PrimitiveType.Cube, "Band" + i, b, new Vector3(0f, 0.3f + i * 0.35f, 0f), new Vector3(0.97f, 0.07f, 0.92f), band, false);
                    Prim(PrimitiveType.Cube, "Cap", b, new Vector3(0f, 1.53f, 0f), new Vector3(1.02f, 0.07f, 0.97f), ownerColor, false);
                    Prim(PrimitiveType.Cylinder, "Antenna", b, new Vector3(0f, 1.78f, 0f), new Vector3(0.04f, 0.25f, 0.04f), new Color(0.75f, 0.75f, 0.8f), false);
                    break;
                case 4:   // A 大樓：底座 + 高塔（高約 3.0）
                    Prim(PrimitiveType.Cube, "Podium", b, new Vector3(0f, 0.15f, 0f), new Vector3(1.2f, 0.3f, 1.2f), dk, false);
                    Prim(PrimitiveType.Cube, "Tower", b, new Vector3(0f, 1.4f, 0f), new Vector3(0.95f, 2.2f, 0.95f), body, false);
                    for (int i = 0; i < 5; i++) Prim(PrimitiveType.Cube, "Band" + i, b, new Vector3(0f, 0.7f + i * 0.4f, 0f), new Vector3(0.97f, 0.07f, 0.97f), band, false);
                    Prim(PrimitiveType.Cube, "Crown", b, new Vector3(0f, 2.62f, 0f), new Vector3(0.7f, 0.28f, 0.7f), ownerColor, false);
                    Prim(PrimitiveType.Cylinder, "Antenna", b, new Vector3(0f, 2.98f, 0f), new Vector3(0.05f, 0.3f, 0.05f), new Color(0.75f, 0.75f, 0.8f), false);
                    break;
                default:  // S 商業區：最大最高的玻璃摩天樓 + 金色尖頂（高約 4.5）
                    Prim(PrimitiveType.Cube, "Podium", b, new Vector3(0f, 0.13f, 0f), new Vector3(1.35f, 0.26f, 1.35f), dk, false);
                    Prim(PrimitiveType.Cube, "Tower", b, new Vector3(0f, 1.96f, 0f), new Vector3(1.05f, 3.4f, 1.05f), glass, false);
                    for (int i = 0; i < 8; i++) Prim(PrimitiveType.Cube, "Band" + i, b, new Vector3(0f, 0.7f + i * 0.4f, 0f), new Vector3(1.07f, 0.07f, 1.07f), body, false);
                    Prim(PrimitiveType.Cube, "Crown", b, new Vector3(0f, 3.8f, 0f), new Vector3(0.75f, 0.4f, 0.75f), ownerColor, false);
                    Prim(PrimitiveType.Cylinder, "Spire", b, new Vector3(0f, 4.3f, 0f), new Vector3(0.06f, 0.45f, 0.06f), gold, false);
                    Prim(PrimitiveType.Sphere, "Orb", b, new Vector3(0f, 4.78f, 0f), Vector3.one * 0.18f, gold, false);
                    break;
            }
            b.localScale = Vector3.one * EaseOutBack(tv.popT);
        }

        static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        // ---------- 棋子 ----------
        static Vector3 TokenOffset(int i)
        {
            float[] ox = { -0.55f, 0.55f, -0.55f, 0.55f };
            float[] oz = { 0.45f, 0.45f, -0.45f, -0.45f };
            return new Vector3(ox[i % 4], TopY + 0.02f, oz[i % 4]);
        }

        Token NewToken(int i)
        {
            var tk = new Token();
            tk.go = new GameObject("Token" + i);
            tk.go.transform.SetParent(root, false);
            var t = tk.go.transform;

            tk.shadow = Prim(PrimitiveType.Cylinder, "Shadow", t, new Vector3(0f, 0.012f, 0f), new Vector3(0.95f, 0.004f, 0.95f), new Color(0.04f, 0.05f, 0.07f), false).transform;
            var ring = Prim(PrimitiveType.Cylinder, "Ring", t, new Vector3(0f, 0.02f, 0f), new Vector3(1.25f, 0.006f, 1.25f), new Color(1f, 0.85f, 0.2f), false);
            tk.ring = ring.transform; tk.ringRend = ring.GetComponent<Renderer>();
            var body = Prim(PrimitiveType.Cylinder, "Disc", t, new Vector3(0f, 0.07f, 0f), new Vector3(0.66f, 0.06f, 0.66f), Color.white, false);
            tk.bodyRend = body.GetComponent<Renderer>();

            var sh = Shader.Find("Sprites/Default");

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Sprite";
            quad.transform.SetParent(t, false);
            quad.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            quad.transform.localScale = new Vector3(1.4f, 1.4f, 1f);
            Destroy(quad.GetComponent<Collider>());
            tk.sprite = quad.transform;
            tk.spriteRend = quad.GetComponent<Renderer>();
            if (sh != null) tk.spriteRend.material = new Material(sh);
            tk.spriteRend.enabled = false;   // 圖片下載好之前先藏起來（不然會看到白色方塊）

            var tag = new GameObject("Tag");
            tag.transform.SetParent(t, false);
            tag.transform.localPosition = new Vector3(0f, 2.0f, 0f);
            tk.tagT = tag.transform;
            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "TagBack";
            back.transform.SetParent(tk.tagT, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            back.transform.localScale = new Vector3(1.2f, 0.36f, 1f);
            Destroy(back.GetComponent<Collider>());
            if (sh != null)
            {
                var bm = new Material(sh);
                bm.color = new Color(0f, 0f, 0f, 0.6f);
                back.GetComponent<Renderer>().material = bm;
            }
            tk.tagBack = back.transform;
            tk.nameMesh = MakeText(tk.tagT, "Name", Vector3.zero, 48, 0.04f, Color.white);
            tk.restMesh = MakeText(tk.tagT, "Rest", new Vector3(0f, 0.4f, 0f), 64, 0.05f, new Color(1f, 0.7f, 0.2f));
            tk.restMesh.text = "休";
            tk.restMesh.gameObject.SetActive(false);

            faceCam.Add(tk.sprite);
            faceCam.Add(tk.tagT);
            return tk;
        }

        void UpdateTokens(GameSnap s, List<SeatInfo> seats)
        {
            while (tokens.Count < s.P.Count) tokens.Add(NewToken(tokens.Count));
            followIdx = s.turn;
            for (int i = 0; i < s.P.Count && i < seats.Count; i++)
            {
                var p = s.P[i]; var tk = tokens[i];
                tk.go.SetActive(p.alive);
                tk.active = i == s.turn && s.phase != "over";
                tk.target = TilePos(p.pos) + TokenOffset(i);
                int np = Mathf.Clamp(p.pos, 0, map.tiles.Count - 1);
                if (tk.tile < 0) { tk.tile = np; tk.route.Clear(); }
                else if (np != tk.tile)
                {
                    foreach (int step in Route(tk.tile, np)) tk.route.Enqueue(step);   // 沿著道路一格一格走過去
                    tk.tile = np;
                }
                tk.bodyRend.material.color = MapRepo.PlayerColor(seats[i].color);
                if (tk.pic != seats[i].pic) { tk.pic = seats[i].pic; tk.applied = false; }
                if (!tk.applied) ApplyPic(tk);
                if (!tk.useModel && !tk.loading && PieceCatalog.HasModel(tk.pic) && !(modelCache.ContainsKey(tk.pic) && modelCache[tk.pic] == null))
                    StartCoroutine(LoadModel(tk));

                string nm = seats[i].name ?? "";
                if (tk.name != nm)
                {
                    tk.name = nm;
                    tk.nameMesh.text = nm;
                    tk.tagBack.localScale = new Vector3(nm.Length * 0.17f + 0.35f, 0.36f, 1f);
                }
                tk.restMesh.gameObject.SetActive(p.alive && IsRestTile(p.pos));
                tk.ring.gameObject.SetActive(tk.active);
            }
        }

        void ApplyPic(Token tk)
        {
            Texture2D tex;
            if (tk.pic >= 0 && picCache.TryGetValue(tk.pic, out tex))
            {
                tk.spriteRend.material.mainTexture = tex;
                float a = tex.width / Mathf.Max(1f, (float)tex.height);
                float w = 1.5f, h = 1.5f;
                if (a >= 1f) h = 1.5f / a; else w = 1.5f * a;
                tk.sprite.localScale = new Vector3(w, h, 1f);
                tk.sprite.localPosition = new Vector3(0f, 0.12f + h * 0.5f, 0f);
                tk.tagT.localPosition = new Vector3(0f, 0.12f + h + 0.3f, 0f);
                tk.spriteH = h; tk.spriteW = w;
                tk.spriteRend.enabled = !tk.useModel;
                tk.applied = true;
            }
            else if (tk.pic >= 0 && !picLoading.Contains(tk.pic)) StartCoroutine(LoadPic(tk.pic));
        }

        // 給大廳畫棋子縮圖用：有快取就回傳，沒有就開始下載（下載完下一幀就有）
        public Texture2D GetPic(int pic)
        {
            var local = PieceCatalog.Portrait(pic);
            if (local != null) return local;
            Texture2D tex;
            if (picCache.TryGetValue(pic, out tex)) return tex;
            if (!picLoading.Contains(pic)) StartCoroutine(LoadPic(pic));
            return null;
        }

        IEnumerator LoadPic(int pic)
        {
            picLoading.Add(pic);
            using (var req = UnityWebRequestTexture.GetTexture(HttpBase + "/img/p" + pic + ".png?v=3"))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success) picCache[pic] = DownloadHandlerTexture.GetContent(req);
            }
            picLoading.Remove(pic);
            foreach (var tk in tokens) if (tk.pic == pic) tk.applied = false;   // 下次 Refresh 時套用
        }

        // ---------- 彩池寶箱／骷髏 ----------
        void EnsureChest()
        {
            if (chestGo != null || root == null) return;
            chestGo = new GameObject("Chest");
            chestGo.transform.SetParent(root, false);
            var t = chestGo.transform;
            Prim(PrimitiveType.Cube, "Box", t, new Vector3(0f, 0.25f, 0f), new Vector3(0.9f, 0.5f, 0.6f), new Color(0.55f, 0.33f, 0.12f), false);
            Prim(PrimitiveType.Cube, "Lid", t, new Vector3(0f, 0.56f, 0f), new Vector3(0.95f, 0.15f, 0.66f), new Color(1f, 0.82f, 0.2f), false);
            Prim(PrimitiveType.Cube, "Lock", t, new Vector3(0f, 0.4f, -0.32f), new Vector3(0.14f, 0.2f, 0.05f), new Color(1f, 0.82f, 0.2f), false);
            Prim(PrimitiveType.Cube, "StrapL", t, new Vector3(-0.3f, 0.3f, 0f), new Vector3(0.08f, 0.62f, 0.68f), new Color(0.35f, 0.2f, 0.08f), false);
            Prim(PrimitiveType.Cube, "StrapR", t, new Vector3(0.3f, 0.3f, 0f), new Vector3(0.08f, 0.62f, 0.68f), new Color(0.35f, 0.2f, 0.08f), false);
            chestText = MakeText(t, "Pot", new Vector3(0f, 1.25f, 0f), 64, 0.06f, new Color(1f, 0.9f, 0.3f));
            faceCam.Add(chestText.transform);
            chestRing = Prim(PrimitiveType.Cylinder, "Ring", root, Vector3.zero, new Vector3(1.7f, 0.006f, 1.7f), new Color(1f, 0.85f, 0.2f), false).transform;
            chestGo.SetActive(false); chestRing.gameObject.SetActive(false);
        }

        void EnsureSkull()
        {
            if (skullGo != null || root == null) return;
            skullGo = new GameObject("Skull");
            skullGo.transform.SetParent(root, false);
            var t = skullGo.transform;
            var bone = new Color(0.93f, 0.92f, 0.86f);
            var ink = new Color(0.08f, 0.08f, 0.1f);
            Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0f, 0.6f, 0f), new Vector3(0.8f, 0.72f, 0.74f), bone, false);
            Prim(PrimitiveType.Cube, "Jaw", t, new Vector3(0f, 0.22f, -0.05f), new Vector3(0.42f, 0.2f, 0.4f), bone, false);
            Prim(PrimitiveType.Sphere, "EyeL", t, new Vector3(-0.18f, 0.64f, -0.3f), new Vector3(0.22f, 0.26f, 0.12f), ink, false);
            Prim(PrimitiveType.Sphere, "EyeR", t, new Vector3(0.18f, 0.64f, -0.3f), new Vector3(0.22f, 0.26f, 0.12f), ink, false);
            Prim(PrimitiveType.Cube, "Nose", t, new Vector3(0f, 0.5f, -0.35f), new Vector3(0.08f, 0.1f, 0.05f), ink, false);
            skullRing = Prim(PrimitiveType.Cylinder, "Ring", root, Vector3.zero, new Vector3(1.7f, 0.006f, 1.7f), new Color(0.9f, 0.15f, 0.2f), false).transform;
            skullGo.SetActive(false); skullRing.gameObject.SetActive(false);
        }

        void UpdateMarkers(GameSnap s, RulesInfo r)
        {
            chestOn = r.chest && s.chest >= 0 && s.pot > 0;
            if (chestOn || chestGo != null)
            {
                EnsureChest();
                if (chestGo != null)
                {
                    chestGo.SetActive(chestOn); chestRing.gameObject.SetActive(chestOn);
                    if (chestOn)
                    {
                        chestPos = TilePos(s.chest) + Vector3.up * TopY;
                        chestRing.position = chestPos + Vector3.up * 0.02f;
                        chestText.text = "$" + s.pot.ToString("N0");
                    }
                }
            }
            skullOn = r.skull && s.skull >= 0;
            if (skullOn || skullGo != null)
            {
                EnsureSkull();
                if (skullGo != null)
                {
                    skullGo.SetActive(skullOn); skullRing.gameObject.SetActive(skullOn);
                    if (skullOn)
                    {
                        skullPos = TilePos(s.skull) + Vector3.up * TopY;
                        skullRing.position = skullPos + Vector3.up * 0.02f;
                    }
                }
            }
        }

        // ---------- 岔路提示：紅色向下箭頭 ----------
        static readonly Color ArrowRed = new Color(0.92f, 0.08f, 0.08f);
        static Mesh coneMesh;

        // 尖端朝下的圓錐（原點在尖端，往上長 1、底面半徑 1，用 scale 調大小）
        static Mesh ConeMesh()
        {
            if (coneMesh != null) return coneMesh;
            const int seg = 16;
            var v = new List<Vector3>(); var t = new List<int>();
            v.Add(Vector3.zero);                                   // 0 尖端
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2f / seg; v.Add(new Vector3(Mathf.Cos(a), 1f, Mathf.Sin(a))); }
            int capC = v.Count; v.Add(new Vector3(0f, 1f, 0f));    // 底面中心
            int capR = v.Count;
            for (int i = 0; i < seg; i++) v.Add(v[1 + i]);         // 底面外圈（獨立一份，邊緣才銳利）
            for (int i = 0; i < seg; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % seg;
                AddTri(t, v, 0, a, b, new Vector3((v[a].x + v[b].x) / 3f, 0f, (v[a].z + v[b].z) / 3f));
                AddTri(t, v, capC, capR + i, capR + (i + 1) % seg, Vector3.up);
            }
            coneMesh = new Mesh { name = "ArrowCone" };
            coneMesh.SetVertices(v); coneMesh.SetTriangles(t, 0); coneMesh.RecalculateNormals(); coneMesh.RecalculateBounds();
            return coneMesh;
        }

        // 依「朝外」的方向自動決定三角形繞向，免得面被裁掉
        static void AddTri(List<int> t, List<Vector3> v, int a, int b, int c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), outward) < 0f) { int tmp = b; b = c; c = tmp; }
            t.Add(a); t.Add(b); t.Add(c);
        }

        Transform MakeArrow(Transform parent)
        {
            var root = new GameObject("Arrow").transform;
            root.SetParent(parent, false);
            // 箭頭頭（圓錐，尖端在原點）：高 0.7、寬 0.9
            var head = new GameObject("Head", typeof(MeshFilter), typeof(MeshRenderer));
            head.transform.SetParent(root, false);
            head.transform.localScale = new Vector3(0.45f, 0.7f, 0.45f);
            head.GetComponent<MeshFilter>().sharedMesh = ConeMesh();
            head.GetComponent<MeshRenderer>().sharedMaterial = MatFor(ArrowRed);
            // 箭桿：圓柱（Unity 的圓柱高 2），中心在 y = 0.7 + 0.5
            var shaft = Prim(PrimitiveType.Cylinder, "Shaft", root, new Vector3(0f, 1.2f, 0f), new Vector3(0.28f, 0.5f, 0.28f), ArrowRed, false);
            shaft.transform.SetParent(root, false);
            return root;
        }

        // ---------- 岔路提示：標出可選的格子 ----------
        public void SetChoices(IList<int> ids)
        {
            foreach (int id in choiceSet)
            {
                TileView tv;
                if (tiles.TryGetValue(id, out tv))
                {
                    tv.top.material.color = tv.baseColor;
                    if (tv.arrow != null) tv.arrow.gameObject.SetActive(false);
                }
            }
            choiceSet = new HashSet<int>();
            if (ids == null) return;
            foreach (int id in ids)
            {
                TileView tv;
                if (!tiles.TryGetValue(id, out tv)) continue;
                choiceSet.Add(id);
                if (tv.arrow == null)
                {
                    tv.arrow = MakeArrow(tv.root);
                }
                tv.arrow.gameObject.SetActive(true);
            }
        }

        // ---------- 給 UI 用的座標轉換 ----------
        public bool ToScreen(Vector3 world, out Vector2 screen)
        {
            screen = Vector2.zero;
            if (cam == null) return false;
            Vector3 p = cam.WorldToScreenPoint(world);
            if (p.z <= 0f) return false;
            screen = new Vector2(p.x, Screen.height - p.y);   // 轉成左上角為原點
            return true;
        }

        public bool TokenTop(int i, out Vector2 screen)
        {
            screen = Vector2.zero;
            if (i < 0 || i >= tokens.Count || tokens[i].go == null || !tokens[i].go.activeSelf) return false;
            return ToScreen(tokens[i].go.transform.position + Vector3.up * 2.4f, out screen);
        }

        // 棋子目前在地圖座標系的位置（以「格」為單位，走路動畫中會連續變化）；小地圖用
        public bool TokenGrid(int i, out Vector2 g)
        {
            g = Vector2.zero;
            if (i < 0 || i >= tokens.Count || tokens[i].go == null || !tokens[i].go.activeSelf) return false;
            Vector3 p = tokens[i].go.transform.position;
            g = new Vector2(p.x / Cell, p.z / Cell);
            return true;
        }

        public void ResetView()
        {
            tYaw = 0f; tPitch = 55f; tDist = homeDist; tCenter = boardCenter; manualPan = false;
        }

        // ================= 每幀 =================
        void Update()
        {
            // WebGL：3D 角色／頭像是非同步下載的，下載完成就重新套用到棋子上
            if (seenPieceVer != PieceCatalog.Version)
            {
                seenPieceVer = PieceCatalog.Version;
                foreach (var tk in tokens) tk.applied = false;
                if (lastSnap != null && lastSeats != null) UpdateTokens(lastSnap, lastSeats);
            }
            float dt = Time.deltaTime;
            if (map != null)
            {
                AnimateTokens(dt);
                AnimateDecor(dt);
                AnimateMarkers(dt);
                AnimateDice();
                AnimateSky(dt);
                AnimateConfetti();
                HandleInput(dt);
                AnimateChoices(dt);
            }
            UpdateCamera(dt);
        }

        // 用 BFS 找 from → to 的最短路徑（不含起點）；太遠（傳送）就直接跳過去
        List<int> Route(int from, int to)
        {
            var res = new List<int>();
            if (from == to) return res;
            int n = map.tiles.Count;
            var prev = new int[n];
            for (int i = 0; i < n; i++) prev[i] = -2;
            var q = new Queue<int>();
            q.Enqueue(from); prev[from] = -1;
            while (q.Count > 0)
            {
                int c = q.Dequeue();
                if (c == to) break;
                foreach (int nb in map.adj[c]) if (prev[nb] == -2) { prev[nb] = c; q.Enqueue(nb); }
            }
            if (prev[to] == -2) { res.Add(to); return res; }
            for (int c = to; c != from && c >= 0; c = prev[c]) res.Add(c);
            res.Reverse();
            if (res.Count > 10) { res.Clear(); res.Add(to); }
            return res;
        }

        void AnimateTokens(float dt)
        {
            float tm = Time.time;
            foreach (var tk in tokens)
            {
                if (tk.go == null || !tk.go.activeSelf) continue;
                var tr = tk.go.transform;
                if (!tk.placed) { tr.position = tk.target; tk.placed = true; tk.route.Clear(); continue; }

                float lift = 0f, moveDist = 0f;
                if (!tk.hopping && tk.route.Count > 0 && !DiceBusy())   // 骰子還在滾就先等著
                {
                    int next = tk.route.Dequeue();
                    tk.hopFrom = tr.position; tk.hopFrom.y = tk.target.y;
                    // 最後一格要落在棋子自己的偏移位置，中途的格子走格子中央
                    tk.hopTo = tk.route.Count == 0 ? tk.target : TilePos(next) + new Vector3(0f, tk.target.y, 0f);
                    float far = Vector3.Distance(tk.hopFrom, tk.hopTo);
                    tk.hopH = far > 3.6f ? 1.6f : (tk.useModel ? 0.04f : 0.45f);   // 3D 角色是用跑的，不用跳
                    tk.hopDur = far > 3.6f ? 0.55f : (tk.route.Count > 3 ? 0.13f : 0.24f);
                    tk.hopT = 0f; tk.hopping = true;
                    if (far > 3.6f) Burst(tk.hopFrom + Vector3.up * 0.4f, new Color(0.9f, 0.9f, 1f), 14, 2f, 0.6f, 0f, 0.15f, 0.3f, true);
                }
                if (tk.hopping)
                {
                    tk.hopT += dt / tk.hopDur;
                    float t = Mathf.Clamp01(tk.hopT);
                    Vector3 p = Vector3.Lerp(tk.hopFrom, tk.hopTo, t);
                    lift = Mathf.Sin(t * Mathf.PI) * tk.hopH;
                    tr.position = new Vector3(p.x, p.y + lift, p.z);
                    if (t >= 1f)
                    {
                        tk.hopping = false; tk.squash = 1f;
                        if (tk.hopH > 1f) Burst(tk.hopTo + Vector3.up * 0.2f, new Color(0.9f, 0.9f, 1f), 14, 2f, 0.6f, 0f, 0.15f, 0.3f, true);
                        else Burst(tk.hopTo + Vector3.up * 0.1f, new Color(0.85f, 0.82f, 0.7f), 4, 0.8f, 0.4f, 0.2f, 0.1f, 0.15f, false);   // 落地小灰塵
                    }
                }
                else
                {
                    Vector3 cur = tr.position;
                    bool waiting = tk.route.Count > 0;   // 等骰子停下來：留在原地，不要滑向終點
                    moveDist = waiting ? 0f : Vector2.Distance(new Vector2(cur.x, cur.z), new Vector2(tk.target.x, tk.target.z));
                    float k = 1f - Mathf.Exp(-12f * dt);
                    Vector3 np = waiting ? cur : Vector3.Lerp(cur, tk.target, k);
                    float bob = tk.active ? 0.07f * (0.5f + 0.5f * Mathf.Sin(tm * 4f)) : 0f;
                    lift = bob;
                    tr.position = new Vector3(np.x, tk.target.y + bob, np.z);
                }

                if (tk.useModel) AnimateModel(tk, dt, moveDist);
                else
                {
                    // 落地壓扁（圖片上下壓、左右撐一下）
                    tk.squash = Mathf.Max(0f, tk.squash - dt * 6f);
                    tk.sprite.localScale = new Vector3(tk.spriteW * (1f + 0.15f * tk.squash), tk.spriteH * (1f - 0.22f * tk.squash), 1f);
                    tk.sprite.localPosition = new Vector3(0f, 0.12f + tk.spriteH * (1f - 0.22f * tk.squash) * 0.5f, 0f);
                }

                // 影子留在地面，跳得越高越小
                tk.shadow.localPosition = new Vector3(0f, 0.012f - lift, 0f);
                float ss = 0.95f * (1f - Mathf.Min(0.4f, lift * 0.4f));
                tk.shadow.localScale = new Vector3(ss, 0.004f, ss);
                if (tk.active)
                {
                    float pulse = 1f + 0.12f * Mathf.Sin(tm * 5f);
                    tk.ring.localPosition = new Vector3(0f, 0.02f - lift, 0f);
                    tk.ring.localScale = new Vector3(1.25f * pulse, 0.006f, 1.25f * pulse);
                }
            }
        }

        // ---------- 3D 角色 ----------
        IEnumerator LoadModel(Token tk)
        {
            tk.loading = true;
            int pic = tk.pic;
            yield return null;   // 錯開一個畫面，避免四個角色在同一幀一起解析而卡頓
            GlbModel gm;
            if (!modelCache.TryGetValue(pic, out gm))
            {
                gm = null;
                try { gm = GlbLoader.Load(PieceCatalog.GlbBytes(pic), PieceCatalog.GlbPath(pic)); }
                catch (Exception e) { Debug.LogWarning("載入 3D 角色失敗（棋子 " + pic + "）：" + e.Message + "\n會改用 2D 圖片。"); }
                modelCache[pic] = gm;
            }
            if (gm != null && tk.go != null && tk.pic == pic && !tk.useModel)
            {
                var piece = PieceCatalog.All[pic];
                Animation an;
                var go = GlbLoader.Instantiate(gm, tk.go.transform, "Model", piece.scale, out an);
                tk.model = go.transform;
                tk.anim = an;
                tk.idleT = piece.idleTime;
                tk.modelH = piece.scale;
                if (an != null)
                {
                    an.Play("run");   // 先播放再設定時間／速度（Play 會讓動畫從頭開始）
                    tk.animSt = an["run"];
                    tk.animSt.wrapMode = WrapMode.Loop;
                    tk.animSt.time = tk.idleT;
                    tk.animSt.speed = 0f;
                    tk.frozen = true;
                }
                tk.faceYaw = tk.curYaw = yaw + 180f + modelYaw;
                tk.model.localRotation = Quaternion.Euler(0f, tk.curYaw, 0f);
                tk.useModel = true;
                tk.spriteRend.enabled = false;
                tk.tagT.localPosition = new Vector3(0f, 0.12f + piece.scale + 0.3f, 0f);
            }
            tk.loading = false;
        }

        // 移動中：播放跑步動畫、面向前進方向；停下來：把腳步跑到「雙腳併攏」再凍結，並轉向面對鏡頭
        void AnimateModel(Token tk, float dt, float moveDist)
        {
            if (tk.model == null) return;
            bool moving = tk.hopping || tk.route.Count > 0 || moveDist > 0.06f;

            if (tk.animSt != null)
            {
                if (moving)
                {
                    tk.animSt.speed = RunSpeed * (0.24f / Mathf.Max(0.1f, tk.hopDur));
                    tk.frozen = false;
                }
                else if (!tk.frozen)
                {
                    float len = Mathf.Max(0.1f, tk.animSt.length);
                    float ph = Mathf.Repeat(tk.animSt.time, len);
                    float d = Mathf.Abs(Mathf.DeltaAngle(ph / len * 360f, tk.idleT / len * 360f)) / 360f * len;
                    if (d < Mathf.Max(0.05f, tk.animSt.speed * dt * 1.5f))
                    {
                        tk.animSt.time = tk.idleT;
                        tk.animSt.speed = 0f;
                        tk.frozen = true;
                    }
                }
            }

            if (tk.hopping)
            {
                Vector3 dir = tk.hopTo - tk.hopFrom;
                if (dir.x * dir.x + dir.z * dir.z > 0.01f) tk.faceYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + modelYaw;
            }
            else if (!moving) tk.faceYaw = yaw + 180f + modelYaw;   // 站著時面向鏡頭
            tk.curYaw = Mathf.MoveTowardsAngle(tk.curYaw, tk.faceYaw, 900f * dt);
            tk.model.localRotation = Quaternion.Euler(0f, tk.curYaw, 0f);
        }

        void AnimateDecor(float dt)
        {
            float tm = Time.time;
            foreach (var tv in tileList)
            {
                switch (tv.kind)
                {
                    case 2:
                        for (int i = 0; i < tv.bars.Length; i++)
                        {
                            float h = tv.barH[i] * (0.72f + 0.28f * Mathf.Sin(tm * 2.2f + i * 1.7f + tv.phase));
                            var bt = tv.bars[i];
                            bt.localScale = new Vector3(0.3f, h, 0.3f);
                            bt.localPosition = new Vector3(bt.localPosition.x, h * 0.5f, 0f);
                        }
                        break;
                    case 3:
                        tv.spinner.localRotation = Quaternion.Euler(0f, tm * 60f + tv.phase * 40f, 0f) * Quaternion.Euler(45f, 0f, 45f);
                        tv.spinner.localPosition = new Vector3(0f, 0.8f + 0.08f * Mathf.Sin(tm * 2f + tv.phase), 0f);
                        break;
                    case 4:
                    case 5:
                        tv.spinner.localRotation = Quaternion.Euler(0f, tm * 50f + tv.phase * 30f, 0f);
                        tv.spinner.localPosition = new Vector3(0f, 0.8f + 0.1f * Mathf.Sin(tm * 2.4f + tv.phase), 0f);
                        break;
                }
                if (tv.bld != null && tv.popT < 1f)
                {
                    tv.popT = Mathf.Min(1f, tv.popT + dt / 0.45f);
                    tv.bld.localScale = Vector3.one * EaseOutBack(tv.popT);
                }
                if (tv.restMesh != null && tv.restMesh.gameObject.activeSelf)
                    tv.restMesh.transform.localPosition = new Vector3(0f, TopY + 1.6f + 0.12f * Mathf.Sin(tm * 3f + tv.phase), 0f);
            }
        }

        void AnimateMarkers(float dt)
        {
            float tm = Time.time;
            if (chestOn && chestGo != null)
            {
                chestGo.transform.position = chestPos + new Vector3(0f, 0.12f + 0.12f * Mathf.Sin(tm * 2.5f), 0f);
                float p = 1f + 0.1f * Mathf.Sin(tm * 4f);
                chestRing.localScale = new Vector3(1.7f * p, 0.006f, 1.7f * p);
                if (tm > nextSparkle) { nextSparkle = tm + 0.35f; Burst(chestPos + Vector3.up * 0.7f, new Color(1f, 0.9f, 0.4f), 4, 1.2f, 0.9f, -0.1f, 0.12f, 0.35f, true); }
            }
            if (skullOn && skullGo != null)
            {
                skullGo.transform.position = skullPos + new Vector3(0f, 0.15f + 0.1f * Mathf.Sin(tm * 3f), 0f);
                float p = 1f + 0.1f * Mathf.Sin(tm * 4.5f);
                skullRing.localScale = new Vector3(1.7f * p, 0.006f, 1.7f * p);
                if (tm > nextSmoke) { nextSmoke = tm + 0.3f; Burst(skullPos + Vector3.up * 0.4f, new Color(0.5f, 0.2f, 0.75f, 0.8f), new Color(0.3f, 0.1f, 0.5f, 0.8f), 3, 0.8f, 1.4f, -0.05f, 0.3f, 0.35f, true); }
            }
        }

        void AnimateConfetti()
        {
            if (Time.time > confettiUntil || Time.time < nextConfetti) return;
            nextConfetti = Time.time + 0.18f;
            Vector3 pos = boardCenter + new Vector3(UnityEngine.Random.Range(-7f, 7f), 9f, UnityEngine.Random.Range(-6f, 6f));
            Color a = Color.HSVToRGB(UnityEngine.Random.value, 0.75f, 1f), b = Color.HSVToRGB(UnityEngine.Random.value, 0.75f, 1f);
            Burst(pos, a, b, 30, 3.5f, 2.4f, 0.7f, 0.2f, 1.2f, false);
        }

        void AnimateChoices(float dt)
        {
            float tm = Time.time;
            // 滑鼠移到的格子稍微變亮
            if (lastHover != HoverTile)
            {
                TileView a;
                if (lastHover >= 0 && !choiceSet.Contains(lastHover) && tiles.TryGetValue(lastHover, out a)) a.top.material.color = a.baseColor;
                lastHover = HoverTile;
            }
            TileView hv;
            if (HoverTile >= 0 && !choiceSet.Contains(HoverTile) && tiles.TryGetValue(HoverTile, out hv))
                hv.top.material.color = MapRepo.Lighten(hv.baseColor, 0.3f);

            if (choiceSet.Count == 0) return;
            float k = 0.5f + 0.5f * Mathf.Sin(tm * 6f);
            foreach (int id in choiceSet)
            {
                TileView tv;
                if (!tiles.TryGetValue(id, out tv)) continue;
                tv.top.material.color = Color.Lerp(tv.baseColor, new Color(1f, 0.45f, 0.4f), k * 0.7f);
                if (tv.arrow != null)
                {
                    float bh = tv.lastLv >= 0 && tv.lastLv < BldHeight.Length ? BldHeight[tv.lastLv] : 0f;   // 有建築的格子，箭頭抬高到樓頂上方
                    tv.arrow.localPosition = new Vector3(0f, TopY + bh + 0.5f + 0.25f * Mathf.Sin(tm * 5f), 0f);
                    tv.arrow.localRotation = Quaternion.identity;
                }
            }
        }

        void HandleInput(float dt)
        {
            bool overUI = PointerOverUI != null && PointerOverUI(Input.mousePosition);
            HoverTile = -1;

            if (IsDemo) tYaw += dt * 6f;   // 示範棋盤慢慢旋轉

            if (!overUI)
            {
                if (!IsDemo && cam != null)
                {
                    RaycastHit hit;
                    if (Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition), out hit, 400f))
                    {
                        var tid = hit.collider.GetComponentInParent<TileId>();
                        if (tid != null) HoverTile = tid.id;
                    }
                }

                bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                float mx = Input.GetAxis("Mouse X"), my = Input.GetAxis("Mouse Y");
                if (Input.GetMouseButton(2) || (Input.GetMouseButton(1) && shift))
                {
                    PanBy(-mx * dist * 0.06f, -my * dist * 0.06f);   // 中鍵（或 Shift+右鍵）拖曳：平移
                }
                else if (Input.GetMouseButton(1))
                {
                    tYaw += mx * 3f;
                    tPitch = Mathf.Clamp(tPitch - my * 3f, 25f, 88f);
                }
                float sw = Input.mouseScrollDelta.y;
                if (Mathf.Abs(sw) > 0.01f) tDist = Mathf.Clamp(tDist * (1f - sw * 0.1f), 5f, 80f);

                if (Input.GetMouseButtonDown(0) && HoverTile >= 0 && OnTileClicked != null) OnTileClicked(HoverTile);
            }

            // 鍵盤（在輸入框打字時不處理）
            bool typing = IsTyping != null && IsTyping();
            if (!typing)
            {
                float sp = dist * 0.9f * dt;
                float px = 0f, pz = 0f;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) px -= sp;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) px += sp;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pz += sp;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pz -= sp;
                if (px != 0f || pz != 0f) PanBy(px, pz);
                if (Input.GetKey(KeyCode.Q)) tYaw -= 70f * dt;
                if (Input.GetKey(KeyCode.E)) tYaw += 70f * dt;
                if (Input.GetKeyDown(KeyCode.R)) ResetView();
                if (Input.GetKeyDown(KeyCode.RightBracket))   // ]：3D 角色如果倒著跑或橫著跑，按這個鍵每次轉 90 度，會記住
                {
                    modelYaw += 90f;
                    if (modelYaw > 180f) modelYaw -= 360f;
                    PlayerPrefs.SetFloat("wm_modelyaw", modelYaw);
                }
                if (Input.GetKeyDown(KeyCode.F)) { Follow = !Follow; manualPan = false; }
            }
        }

        void PanBy(float right, float forward)
        {
            if (!manualPan) { tCenter = center; manualPan = true; }
            Quaternion yr = Quaternion.Euler(0f, yaw, 0f);
            tCenter += yr * new Vector3(right, 0f, forward);
            float ext = 22f;
            tCenter.x = Mathf.Clamp(tCenter.x, boardCenter.x - ext, boardCenter.x + ext);
            tCenter.z = Mathf.Clamp(tCenter.z, boardCenter.z - ext, boardCenter.z + ext);
        }

        Vector3 FocusPoint()
        {
            if (!IsDemo && Follow && !manualPan && followIdx >= 0 && followIdx < tokens.Count && tokens[followIdx].go != null && tokens[followIdx].go.activeSelf)
            {
                Vector3 p = tokens[followIdx].go.transform.position; p.y = 0f;
                return Vector3.Lerp(boardCenter, p, 0.45f);
            }
            return manualPan ? tCenter : boardCenter;
        }

        bool TokenMoving(out int idx)
        {
            idx = -1;
            for (int i = 0; i < tokens.Count; i++)
            {
                var tk = tokens[i];
                if (tk.go == null || !tk.go.activeSelf) continue;
                if (tk.hopping || (tk.route.Count > 0 && !DiceBusy())) { idx = i; return true; }
            }
            return false;
        }

        void UpdateCamera(float dt)
        {
            if (cam == null) return;
            float k = 1f - Mathf.Exp(-10f * dt);
            yaw = Mathf.LerpAngle(yaw, tYaw, k);
            pitch = Mathf.Lerp(pitch, tPitch, k);
            bool shot = Time.time < shotUntil;

            // 棋子正在移動（或剛停下 0.7 秒內）：鏡頭拉近並對準它；停下後自動拉回原本的距離
            int mi;
            if (!IsDemo && TokenMoving(out mi)) { moveHoldUntil = Time.time + 0.7f; moveIdx = mi; }
            bool zoom = !IsDemo && !shot && Time.time < moveHoldUntil && moveIdx >= 0 && moveIdx < tokens.Count && tokens[moveIdx].go != null && tokens[moveIdx].go.activeSelf;

            float wantDist = shot ? Mathf.Min(tDist, homeDist * shotFactor) : (zoom ? Mathf.Min(tDist, MoveZoomDist) : tDist);
            dist = Mathf.Lerp(dist, wantDist, 1f - Mathf.Exp(-5f * dt));
            Vector3 wantCenter;
            if (shot) wantCenter = shotCenter;
            else if (zoom) { wantCenter = tokens[moveIdx].go.transform.position; wantCenter.y = 0f; }
            else wantCenter = FocusPoint();
            center = Vector3.Lerp(center, wantCenter, 1f - Mathf.Exp(-(shot ? 4f : (zoom ? 9f : 6f)) * dt));
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 shake = Vector3.zero;
            if (Time.time < shakeUntil) shake = UnityEngine.Random.insideUnitSphere * shakeMag * Mathf.Clamp01((shakeUntil - Time.time) / 0.6f);
            cam.transform.position = center + rot * new Vector3(0f, 0f, -dist) + shake;
            cam.transform.LookAt(center);
        }

        void LateUpdate()
        {
            if (cam == null) return;
            Quaternion cr = cam.transform.rotation;
            foreach (var t in faceCam) if (t != null) t.rotation = cr;   // 文字、棋子圖片永遠面向鏡頭
            Quaternion yr = Quaternion.Euler(0f, yaw, 0f);
            Quaternion flat = yr * Quaternion.Euler(90f, 0f, 0f);         // 格子上的字平躺，並跟著鏡頭水平旋轉，不會倒過來
            foreach (var l in labels) if (l.t != null) { l.t.position = l.center + yr * l.off; l.t.rotation = flat; }
            if (chestGo != null && chestOn) chestGo.transform.rotation = yr;
            if (skullGo != null && skullOn) skullGo.transform.rotation = yr;
        }
    }
}
