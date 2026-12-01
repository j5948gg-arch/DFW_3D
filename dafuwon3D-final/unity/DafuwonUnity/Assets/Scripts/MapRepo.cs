using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace Dafuwon
{
    public static class MapRepo
    {
        public static MapDataFile Data;
        public static readonly List<string> RegionKeys = new List<string>();   // 區域順序（和 map.js 的 Object.keys(REGIONS) 一致）
        public static readonly string[] GemKeys = { "ruby", "sapphire", "emerald", "topaz" };

        public static Color Shade(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, c.a); }
        public static Color Lighten(Color c, float t) { Color r = Color.Lerp(c, Color.white, t); r.a = c.a; return r; }
        public static Color WithAlpha(Color c, float a) { return new Color(c.r, c.g, c.b, a); }
        public static Color GemColor(string k)
        {
            if (Data != null && k != null && Data.gems.ContainsKey(k)) return Hex(Data.gems[k].color);
            return Color.white;
        }

        // 玩家代表色（和 map.js 的 PALETTE 一致，座位 color 為索引）
        public static Color PlayerColor(int colorIdx)
        {
            if (Data != null && colorIdx >= 0 && colorIdx < Data.palette.Count) return Hex(Data.palette[colorIdx].c);
            return Color.white;
        }

        // 土地等級顏色：E→S（紫、藍、綠、黃、橙、紅），和網頁版一致
        static readonly string[] LvHex = { "#8e44ad", "#2e86de", "#27ae60", "#f1c40f", "#f08a00", "#e0262d" };
        public static Color LevelColor(int lv) { return Hex(LvHex[Mathf.Clamp(lv, 0, 5)]); }

        public static void Load()
        {
            if (Data != null) return;
            var ta = Resources.Load<TextAsset>("mapdata");
            if (ta == null) { Debug.LogError("找不到 Assets/Resources/mapdata.json"); Data = new MapDataFile(); return; }
            Data = JsonConvert.DeserializeObject<MapDataFile>(ta.text);
            RegionKeys.Clear();
            foreach (var k in Data.regions.Keys) RegionKeys.Add(k);
        }

        public static Color Hex(string h)
        {
            Color c;
            return ColorUtility.TryParseHtmlString(h, out c) ? c : Color.white;
        }

        public static string RegionName(string r, bool tw)
        {
            if (string.IsNullOrEmpty(r) || Data == null) return "";
            if (tw && Data.regionsTW.ContainsKey(r)) return Data.regionsTW[r];
            return Data.regions.ContainsKey(r) ? Data.regions[r].name : r;
        }

        public static string TileName(TileDef t, bool tw) { return tw && !string.IsNullOrEmpty(t.nameTW) ? t.nameTW : t.name; }

        static Font cjk;
        // 取得能顯示繁體中文的字型：優先用 Resources/Fonts/CJK.otf，沒有才找作業系統內建字型
        public static Font CjkFont
        {
            get
            {
                if (cjk == null) cjk = Resources.Load<Font>("Fonts/CJK");   // 自帶的繁中字型（網頁版沒有系統字型，一定要有這個）
                if (cjk == null)
                    cjk = Font.CreateDynamicFontFromOSFont(
                        new[] { "Microsoft JhengHei", "PingFang TC", "Noto Sans CJK TC", "Noto Sans TC", "Heiti TC", "Microsoft YaHei", "Arial" }, 32);
                return cjk;
            }
        }
    }
}
