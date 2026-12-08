using System.Collections.Generic;
using System.Collections;
using System.IO;
using UnityEngine.Networking;
using UnityEngine;

namespace Dafuwon
{
    // 棋子目錄：把「棋子編號」對應到 3D 角色（跑步動畫）與頭像圖。
    // 檔案放在  Assets/StreamingAssets/3D/<資料夾>/  底下（就是你給我的那個 3D 資料夾，整個複製進去即可）。
    // 沒放檔案時，一切照舊：用伺服器的 2D 棋子圖，不會出錯。
    public static class PieceCatalog
    {
        public class Piece
        {
            public string name, folder, glb, png;
            public float idleTime;     // 站著不動時，把跑步動畫停在這個時間點（雙腳併攏的瞬間）
            public float scale;        // 角色在棋盤上的大小（模型原始高度約 1）
        }

        static Piece P(string name, string folder, string glb, string png, float idle, float scale)
        {
            return new Piece { name = name, folder = folder, glb = glb, png = png, idleTime = idle, scale = scale };
        }

        // 順序 = 棋子編號（0~11，共 12 位，和伺服器 PIC_COUNT = 12 一致，全部都能選）。
        // idleTime：用骨架動畫算出「站立時雙腳最靠近、腳最貼地」的時間點；scale：讓每位角色站在棋盤上約 1.7 格高（食人魔、狼人較大）。
        public static readonly Piece[] All =
        {
            P("藍色食人魔", "Ogre", "blue_ogre_game_character_run.glb", "Ogre.png", 0.712f, 2.8f),
            P("黑衣劍士", "black", "soldier_character_running.glb", "Swordsman.png", 0.716f, 1.7f),
            P("藍衣少女", "bluegirl", "blue_dress_game_character_run.glb", "Actor2_4.png", 0.714f, 1.7f),
            P("藍騎士", "blueknight", "blue_knight_game_character_run.glb", "Actor1_7.png", 0.716f, 1.7f),
            P("魔女將軍", "demon", "demoness_game_character_run.glb", "General_f.png", 0.716f, 1.7f),
            P("金甲騎士", "goldenknight", "knight_character_running.glb", "Actor3_2.png", 0.716f, 1.7f),
            P("魔劍士", "mage", "mage_knight_run_inplace.glb", "Actor2_1.png", 0.047f, 1.7f),
            P("聖誕少女", "pinkgirl", "christmas_heroine_game_character_run.glb", "Actor3_6.png", 0.718f, 1.7f),
            P("紫法師", "purplemage", "purple_mage_run_inplace.glb", "Actor2_2.png", 0.050f, 1.7f),
            P("紅騎士", "redknight", "red_knight_game_character_run.glb", "Actor3_1.png", 0.716f, 1.7f),
            P("女巫", "witch", "witch_character_running.glb", "Actor2_6.png", 0.718f, 1.7f),
            P("狼人", "wolf", "werewolf_game_character_run.glb", "Werewolf.png", 0.714f, 1.8f),
        };

        public static int ServerSlots = 12;   // 伺服器允許的棋子編號數量（server.js 的 PIC_COUNT）

        static string Root { get { return Path.Combine(Application.streamingAssetsPath, "3D"); } }

        public static string GlbPath(int k) { return Path.Combine(Path.Combine(Root, All[k].folder), All[k].glb); }
        public static string PngPath(int k) { return Path.Combine(Path.Combine(Root, All[k].folder), All[k].png); }

        // 有東西載入完成就加一，BoardView／GameUI 看到變了就重新套用（WebGL 的檔案是非同步下載的）
        public static int Version;
        public static MonoBehaviour Host;   // 用來跑下載的 coroutine（BoardView 啟動時設定）

        static readonly Dictionary<int, bool> hasGlb = new Dictionary<int, bool>();
        static readonly Dictionary<int, byte[]> glbBytes = new Dictionary<int, byte[]>();
        static readonly HashSet<int> glbAsked = new HashSet<int>(), pngAsked = new HashSet<int>();
        static readonly Dictionary<int, Texture2D> portraits = new Dictionary<int, Texture2D>();

        // 這位角色有沒有 3D 模型可用。WebGL：第一次問會開始下載（約 3～4MB），下載完成前回答「沒有」，完成後 Version 會加一。
        public static bool HasModel(int k)
        {
            if (k < 0 || k >= All.Length) return false;
            if (WebAsync)
            {
                if (glbBytes.ContainsKey(k)) return true;
                if (!glbAsked.Contains(k) && Host != null) { glbAsked.Add(k); Host.StartCoroutine(FetchGlb(k)); }
                return false;
            }
            bool b;
            if (!hasGlb.TryGetValue(k, out b)) { b = File.Exists(GlbPath(k)); hasGlb[k] = b; }
            return b;
        }

        public static byte[] GlbBytes(int k)
        {
            byte[] b;
            if (glbBytes.TryGetValue(k, out b)) return b;
            if (WebAsync) return null;
            b = File.ReadAllBytes(GlbPath(k));
            glbBytes[k] = b;
            return b;
        }

        // 瀏覽器沒有檔案系統，StreamingAssets 只能用網址下載
        static bool WebAsync { get { return Application.platform == RuntimePlatform.WebGLPlayer; } }

        static IEnumerator FetchGlb(int k)
        {
            using (var req = UnityWebRequest.Get(GlbPath(k).Replace('\\', '/')))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success) { glbBytes[k] = req.downloadHandler.data; Version++; }
                else Debug.LogWarning("下載 3D 角色失敗（棋子 " + k + "）：" + req.error + "，會改用 2D 圖片。");
            }
        }

        static IEnumerator FetchPng(int k)
        {
            using (var req = UnityWebRequestTexture.GetTexture(PngPath(k).Replace('\\', '/')))
            {
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    var t = DownloadHandlerTexture.GetContent(req);
                    t.filterMode = FilterMode.Bilinear;
                    portraits[k] = t; Version++;
                }
                else portraits[k] = null;
            }
        }

        // ---------- 頭像：優先用本機的圖，沒有再用伺服器的 ----------
        public static Texture2D Portrait(int k)
        {
            if (k < 0 || k >= All.Length) return null;
            Texture2D t;
            if (portraits.TryGetValue(k, out t)) return t;
            if (WebAsync)
            {
                if (!pngAsked.Contains(k) && Host != null) { pngAsked.Add(k); Host.StartCoroutine(FetchPng(k)); }
                return null;
            }
            string p = PngPath(k);
            t = null;
            if (File.Exists(p))
            {
                var tx = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tx.LoadImage(File.ReadAllBytes(p))) { tx.filterMode = FilterMode.Bilinear; t = tx; }
            }
            portraits[k] = t;
            return t;
        }

        static int anyCache = -1;
        // 有任何一張本機頭像，就把大廳改成顯示整份目錄
        public static bool AnyPortrait
        {
            get
            {
                if (WebAsync)   // 頭像是陸續下載完的：只要有一張到了就算有
                {
                    bool any = false;
                    for (int k = 0; k < All.Length; k++) if (Portrait(k) != null) any = true;
                    return any;
                }
                if (anyCache < 0)
                {
                    anyCache = 0;
                    for (int k = 0; k < All.Length; k++) if (Portrait(k) != null) { anyCache = 1; break; }
                }
                return anyCache == 1;
            }
        }
    }
}
