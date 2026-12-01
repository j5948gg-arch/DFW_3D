using System.Collections.Generic;
using Newtonsoft.Json;

// 伺服器 → 客戶端的資料結構。欄位名稱必須和 server.js／engine.js 的 JSON 完全一致（大小寫也要一樣）。
namespace Dafuwon
{
    // ===== 遊戲狀態快照（server.js 的 SNAP） =====
    public class PlayerState
    {
        public int pos;
        public int? prev;
        public double cash;
        public bool alive = true;
        public int level = 1;
        public Dictionary<string, int> gems = new Dictionary<string, int>();
        public Dictionary<string, int> st = new Dictionary<string, int>();   // 各區持股
        public int shield;
    }

    public class AskOpt { public string label; }
    public class AskState { public string title; public List<AskOpt> opts = new List<AskOpt>(); public bool skip; }
    public class NeedState { public double amount; public string desc; public bool forced; public int who; }
    public class CardShow { public int s; public int c; public int by; public int n; public bool fate; }

    public class AucState
    {
        public int id;
        public int seller;
        [JsonProperty("base")] public double basePrice;   // base 是 C# 關鍵字，改名
        public double price;
        public int leader = -1;
        public int count;
        public long endAt;
    }

    public class OfferState { public int from; public int to; public int want = -1; public int give = -1; public double cash; }
    public class AllocState { public int i; public int total; public Dictionary<string, int> vals = new Dictionary<string, int>(); }
    public class LottoLast { public int w; public int by = -1; public double prize; public int period; public int round; }
    public class LottoState { public double pot; public int period; public Dictionary<string, int> nums = new Dictionary<string, int>(); public LottoLast last; }
    public class MfxEvent { public int id; public int i; public double a; }   // 金錢異動（畫面飄字用）
    public class DeckCard { public int c; public int by = -1; }

    public class GameSnap
    {
        public List<PlayerState> P = new List<PlayerState>();
        public Dictionary<string, int> owner = new Dictionary<string, int>();      // 地塊 id → 持有者座位
        public Dictionary<string, int> lv = new Dictionary<string, int>();         // 地塊 id → 等級 0(E)~5(S)
        public Dictionary<string, double> inv = new Dictionary<string, double>();  // 地塊 id → 升級投入
        public Dictionary<string, double> stock = new Dictionary<string, double>(); // 區域 → 股價
        public Dictionary<string, bool> traded = new Dictionary<string, bool>();
        public int winner = -1;
        public int turn;
        public string phase = "roll";   // roll / move / act / over
        public int left;
        public int dice;
        public int rollSeq;
        public List<int> choices;       // 走到岔路時可選的格子（沒有則 null）
        public AskState ask;
        public NeedState need;
        public CardShow cardShow;
        public AucState auc;
        public OfferState offer;
        public AllocState alloc;
        public LottoState lotto;
        public bool extraOn;
        public bool busy;
        public int upUsed;
        public bool flipUsed;
        public int justBought = -1;
        public string lastCard;
        public List<string> logs = new List<string>();
        public List<DeckCard> deck = new List<DeckCard>();
        public int roundNo;

        // ---- 以下是 v2 新增，對應 server.js 的 SNAP ----
        public Dictionary<string, double> chg = new Dictionary<string, double>();          // 各區股價本次漲跌
        [JsonProperty("base")] public Dictionary<string, double> basePrice = new Dictionary<string, double>();
        public Dictionary<string, double> tollMod = new Dictionary<string, double>();
        public Dictionary<string, double> landMod = new Dictionary<string, double>();
        public List<int> upIds = new List<int>();
        public List<MfxEvent> mfx = new List<MfxEvent>();
        public int mfxSeq;
        public int offerN;
        public List<List<double>> hist = new List<List<double>>();                          // 各回合總資產
        public List<Dictionary<string, double>> shist = new List<Dictionary<string, double>>();   // 股價歷史
        public List<List<List<double>>> kl = new List<List<List<double>>>();                // K 線（已收盤）
        public List<List<double>> kc = new List<List<double>>();                            // K 線（目前這一根）
        public double pot, aidPot;
        public int chest = -1, skull = -1;
        public bool lottoUsed;
        public int landSeq;
    }

    // ===== 房間訊息 =====
    public class SeatInfo { public string name; public bool ai; public int pic; public int color; public bool away; public bool online; }
    public class DrawInfo { public string by; public List<int> yes = new List<int>(); public List<int> no = new List<int>(); public int need; public int humans; public string mine; public int left; }
    public class RulesInfo { public bool tw, div, aid, imp, kline, tax, chest, skull; }

    public class ServerMsg
    {
        public string t;       // state / err / notice / none
        public string msg;
        public long now;
        public string map;
        public string code;
        public bool started;
        public RulesInfo rules;
        public List<SeatInfo> seats = new List<SeatInfo>();
        public int host;
        public int you = -1;
        public GameSnap s;
        public DrawInfo draw;   // 平局投票（沒有時為 null）
    }

    // ===== 地圖資料（Assets/Resources/mapdata.json，由 map.js 匯出） =====
    public class TileDef
    {
        public int id;
        public string name;
        public string nameTW;
        public float x, y;
        public string type;     // start / land / stock / gem / fate / lotto / rest / blank
        public string region;
        public int price;
        public int toll;
        public string gem;
        public string icon;
        public string sub;
    }

    public class Bounds2 { public float x0, x1, y0, y1; }

    public class MapDef
    {
        public string id, name, desc;
        public Bounds2 bounds;
        public List<TileDef> tiles = new List<TileDef>();
        public List<List<int>> adj = new List<List<int>>();
    }

    public class NamedColor { public string name; public string color; }
    public class PaletteEntry { public string n; public string c; }

    public class MapDataFile
    {
        public Dictionary<string, NamedColor> regions = new Dictionary<string, NamedColor>();
        public Dictionary<string, string> regionsTW = new Dictionary<string, string>();
        public Dictionary<string, NamedColor> gems = new Dictionary<string, NamedColor>();
        public List<PaletteEntry> palette = new List<PaletteEntry>();
        public List<string> levels = new List<string>();
        public List<string> levelNames = new List<string>();
        public int winAssets;
        public List<string> picNames = new List<string>();
        public Dictionary<string, MapDef> maps = new Dictionary<string, MapDef>();
    }
}
