using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dafuwon
{
    // 圖表：股價折線、K 線（開啟「K 線圖」規則時）、總資產折線、持股長條圖。
    // 線條與色塊都畫在同一個 ChartGraphic 網格上，文字是另外的 Text。座標以圖表左上角為原點、向下為正。
    public partial class GameUI
    {
        bool showCharts;
        int chartTab;      // 0 股價 1 K 線 2 總資產 3 持股
        int kSel;          // K 線目前看哪一條（0..區域數-1，最後一條是加權指數）

        static readonly Color GridCol = new Color(1f, 1f, 1f, 0.10f);

        Color RegionLineColor(int i)
        {
            var cols = new[] { new Color(0.95f, 0.75f, 0.35f), new Color(0.45f, 0.75f, 0.98f), new Color(0.95f, 0.5f, 0.5f), new Color(0.5f, 0.88f, 0.55f), new Color(0.75f, 0.6f, 0.95f), new Color(0.9f, 0.9f, 0.5f) };
            return cols[i % cols.Length];
        }

        RectTransform ChartHost(Transform parent, float w, float h, out ChartGraphic g)
        {
            var host = UK.New("Chart", parent);
            UK.LE(host, w, h, w, h, 0, 0);
            g = UK.New("Gfx", host).gameObject.AddComponent<ChartGraphic>();
            UK.Stretch(g.rectTransform);
            g.raycastTarget = false;
            return host;
        }

        Text Lab(RectTransform host, string text, float x, float y, float w, float h, TextAnchor a, Color c, int fs = 12)
        {
            var t = UK.Txt(host, text, fs, c, a);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            UK.Abs(t.rectTransform, x, y, w, h);
            return t;
        }

        void Axes(RectTransform host, ChartGraphic g, Rect plot, double lo, double hi, Func<double, string> fmt)
        {
            for (int i = 0; i <= 4; i++)
            {
                float y = plot.y + plot.height - plot.height * i / 4f;
                g.AddRect(plot.x, y, plot.width, 1f, GridCol);
                Lab(host, fmt(lo + (hi - lo) * i / 4.0), plot.x - 62f, y - 9f, 56f, 18f, TextAnchor.MiddleRight, UK.Dim);
            }
        }

        static string Short(double v)
        {
            if (Math.Abs(v) >= 10000) return (v / 1000.0).ToString("0") + "k";
            if (Math.Abs(v) >= 1000) return (v / 1000.0).ToString("0.#") + "k";
            return v.ToString("0");
        }

        void BuildChartModal(RectTransform rt, GameSnap s)
        {
            var p = ModalPanel(rt, 840f, 0f, "圖表");
            var tabsRow = UK.Row(p, 6);
            bool kl = gc.Rules.kline;
            string[] tabs = kl ? new[] { "股價走勢", "K 線", "總資產", "持股" } : new[] { "股價走勢", "總資產", "持股" };
            if (chartTab == 1 && !kl) chartTab = 0;
            for (int i = 0; i < tabs.Length; i++)
            {
                int logical = kl ? i : (i == 0 ? 0 : i + 1);   // 沒開 K 線時，把後兩個分頁對應到 2、3
                B(tabsRow, tabs[i], () => { chartTab = logical; Dirty(); }, chartTab == logical ? BtnStyle.Selected : BtnStyle.Normal, 34f);
            }
            UK.Flex(tabsRow);
            B(tabsRow, "關閉", () => { showCharts = false; Dirty(); }, BtnStyle.Primary, 34f, 100f);

            if (chartTab == 1)
            {
                var kr = UK.Row(p, 4);
                int nr = MapRepo.RegionKeys.Count;
                for (int i = 0; i <= nr; i++)
                {
                    int ii = i;
                    string nm = i < nr ? gc.RegionName(MapRepo.RegionKeys[i]) : "指數";
                    B(kr, nm, () => { kSel = ii; Dirty(); }, kSel == i ? BtnStyle.Selected : BtnStyle.Normal, 28f, -1f, 14);
                }
            }

            switch (chartTab)
            {
                case 0: BuildStockChart(p, 790f, 400f, s); break;
                case 1: BuildKChart(p, 790f, 400f, s); break;
                case 2: BuildAssetChart(p, 790f, 400f, s); break;
                default: BuildHoldChart(p, 790f, 400f, s); break;
            }
        }

        // ---------- 股價折線 ----------
        void BuildStockChart(Transform parent, float w, float h, GameSnap s)
        {
            ChartGraphic g;
            var host = ChartHost(parent, w, h, out g);
            int n = MapRepo.RegionKeys.Count;
            var series = new List<List<double>>();
            for (int i = 0; i < n; i++)
            {
                string k = MapRepo.RegionKeys[i];
                var v = new List<double>();
                foreach (var d in s.shist) { double x; if (d.TryGetValue(k, out x)) v.Add(x); }
                double cur; if (s.stock.TryGetValue(k, out cur)) v.Add(cur);
                series.Add(v);
            }
            int len = 0;
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var v in series) { len = Math.Max(len, v.Count); foreach (var x in v) { lo = Math.Min(lo, x); hi = Math.Max(hi, x); } }
            if (len < 2) { Lab(host, "還沒有足夠的資料（每位玩家結束回合記錄一次）", 0, h / 2f - 10f, w, 20f, TextAnchor.MiddleCenter, UK.Dim, 15); return; }
            double pad = Math.Max(10, (hi - lo) * 0.08);
            lo = Math.Max(0, lo - pad); hi += pad;

            var plot = new Rect(66f, 10f, w - 200f, h - 44f);
            Axes(host, g, plot, lo, hi, v => v.ToString("0"));
            for (int i = 0; i < n; i++)
            {
                var v = series[i];
                Color c = RegionLineColor(i);
                Vector2 prev = Vector2.zero;
                int off = len - v.Count;
                for (int j = 0; j < v.Count; j++)
                {
                    var pt = new Vector2(plot.x + plot.width * (j + off) / (len - 1), plot.y + plot.height - (float)((v[j] - lo) / (hi - lo)) * plot.height);
                    if (j > 0) g.AddLine(prev, pt, c, 2.5f);
                    prev = pt;
                }
                g.AddRect(prev.x - 3f, prev.y - 3f, 7f, 7f, c);
                double last = v.Count > 0 ? v[v.Count - 1] : 0;
                g.AddRect(plot.xMax + 16f, plot.y + 8f + i * 28f, 10f, 10f, c);
                Lab(host, gc.RegionName(MapRepo.RegionKeys[i]) + " " + last.ToString("0"), plot.xMax + 32f, plot.y + 3f + i * 28f, 110f, 22f, TextAnchor.MiddleLeft, Color.white, 14);
            }
            Lab(host, "時間 →（每位玩家結束回合記錄一次）", plot.x, plot.yMax + 8f, plot.width, 18f, TextAnchor.MiddleCenter, UK.Dim);
        }

        // ---------- K 線 ----------
        void BuildKChart(Transform parent, float w, float h, GameSnap s)
        {
            ChartGraphic g;
            var host = ChartHost(parent, w, h, out g);
            int n = MapRepo.RegionKeys.Count;
            int si = Mathf.Clamp(kSel, 0, n);   // n = 指數
            var cs = new List<double[]>();
            foreach (var cndl in s.kl) if (si < cndl.Count && cndl[si].Count >= 5) cs.Add(cndl[si].ToArray());
            if (s.kc != null && si < s.kc.Count && s.kc[si].Count >= 5) cs.Add(s.kc[si].ToArray());
            if (cs.Count == 0) { Lab(host, "還沒有 K 線資料（每一輪收一根）", 0, h / 2f - 10f, w, 20f, TextAnchor.MiddleCenter, UK.Dim, 15); return; }

            int show = Math.Min(cs.Count, 40);
            int start = cs.Count - show;
            double lo = double.MaxValue, hi = double.MinValue, vmax = 1;
            for (int i = start; i < cs.Count; i++) { lo = Math.Min(lo, cs[i][2]); hi = Math.Max(hi, cs[i][1]); vmax = Math.Max(vmax, cs[i][4]); }
            double pad = Math.Max(1, (hi - lo) * 0.08);
            lo -= pad; hi += pad;

            var plot = new Rect(66f, 10f, w - 86f, h - 44f);
            float volH = plot.height * 0.2f;
            var pricePlot = new Rect(plot.x, plot.y, plot.width, plot.height - volH - 6f);
            bool idx = si == n;
            Axes(host, g, pricePlot, lo, hi, v => idx ? v.ToString("0.0") : v.ToString("0"));
            float slot = plot.width / show, bw = Mathf.Max(3f, slot * 0.6f);
            for (int i = 0; i < show; i++)
            {
                var c = cs[start + i];
                float cx = plot.x + slot * (i + 0.5f);
                Color col = c[3] >= c[0] ? UK.Up : UK.Down;
                float yH = pricePlot.y + pricePlot.height - (float)((c[1] - lo) / (hi - lo)) * pricePlot.height;
                float yL = pricePlot.y + pricePlot.height - (float)((c[2] - lo) / (hi - lo)) * pricePlot.height;
                float yO = pricePlot.y + pricePlot.height - (float)((c[0] - lo) / (hi - lo)) * pricePlot.height;
                float yC = pricePlot.y + pricePlot.height - (float)((c[3] - lo) / (hi - lo)) * pricePlot.height;
                g.AddRect(cx - 0.75f, yH, 1.5f, Mathf.Max(1f, yL - yH), col);
                g.AddRect(cx - bw / 2f, Mathf.Min(yO, yC), bw, Mathf.Max(2f, Mathf.Abs(yC - yO)), col);
                float vh = (float)(c[4] / vmax) * volH;
                g.AddRect(cx - bw / 2f, plot.y + plot.height - vh, bw, Mathf.Max(1f, vh), new Color(col.r, col.g, col.b, 0.55f));
            }
            Lab(host, "紅＝收高於開，綠＝收低於開；下方是成交量（最右邊那根是進行中的這一輪）", plot.x, plot.yMax + 8f, plot.width, 18f, TextAnchor.MiddleCenter, UK.Dim);
        }

        // ---------- 總資產折線 ----------
        void BuildAssetChart(Transform parent, float w, float h, GameSnap s)
        {
            ChartGraphic g;
            var host = ChartHost(parent, w, h, out g);
            var hist = new List<List<double>>(s.hist);
            if (hist.Count < 2) { Lab(host, "還沒有足夠的資料（四人各行動一次為一回合）", 0, h / 2f - 10f, w, 20f, TextAnchor.MiddleCenter, UK.Dim, 14); return; }
            int n = hist.Count;
            double mx = 10000;
            foreach (var hh in hist) foreach (var v in hh) mx = Math.Max(mx, v);
            double top = Math.Max(10000, Math.Ceiling(mx * 1.08 / 10000) * 10000);
            var plot = new Rect(60f, 8f, w - 80f, h - 36f);
            Axes(host, g, plot, 0, top, v => Short(v));
            if (MapRepo.Data.winAssets <= top)
            {
                float wy = plot.y + plot.height - (float)(MapRepo.Data.winAssets / top) * plot.height;
                for (float x = plot.x; x < plot.xMax - 6f; x += 12f) g.AddRect(x, wy, 6f, 1.5f, UK.Accent);
                Lab(host, "勝利 " + Short(MapRepo.Data.winAssets), plot.xMax - 100f, wy - 18f, 100f, 16f, TextAnchor.MiddleRight, UK.Accent);
            }
            int np = s.P.Count;
            for (int i = 0; i < np; i++)
            {
                Color c = PColor(i);
                Vector2 prev = Vector2.zero;
                for (int k = 0; k < n; k++)
                {
                    if (i >= hist[k].Count) continue;
                    var pt = new Vector2(plot.x + plot.width * k / (n - 1), plot.y + plot.height - (float)(hist[k][i] / top) * plot.height);
                    if (k > 0) g.AddLine(prev, pt, c, 2.5f);
                    prev = pt;
                }
                g.AddRect(prev.x - 3f, prev.y - 3f, 7f, 7f, c);
            }
            float lx = plot.x + 6f;
            for (int i = 0; i < np; i++)
            {
                g.AddRect(lx, plot.yMax + 10f, 10f, 10f, PColor(i));
                string t = PName(i) + " " + Short(hist[n - 1].Count > i ? hist[n - 1][i] : 0);
                Lab(host, t, lx + 14f, plot.yMax + 5f, 130f, 20f, TextAnchor.MiddleLeft, Color.white);
                lx += 140f;
            }
        }

        // ---------- 持股長條圖：每個區域每位玩家各一根 ----------
        void BuildHoldChart(Transform parent, float w, float h, GameSnap s)
        {
            ChartGraphic g;
            var host = ChartHost(parent, w, h, out g);
            int n = MapRepo.RegionKeys.Count, np = s.P.Count;
            int mx = 10;
            for (int p = 0; p < np; p++) foreach (var k in MapRepo.RegionKeys) { int v = Held(s.P[p], k); mx = Math.Max(mx, v); }
            var plot = new Rect(60f, 16f, w - 80f, h - 60f);
            Axes(host, g, plot, 0, mx, v => v.ToString("0"));
            float groupW = plot.width / n, bw = Mathf.Min(34f, groupW / (np + 1));
            for (int gi = 0; gi < n; gi++)
            {
                string k = MapRepo.RegionKeys[gi];
                float gx = plot.x + groupW * gi + (groupW - bw * np) / 2f;
                for (int p = 0; p < np; p++)
                {
                    int v = Held(s.P[p], k);
                    float bh = (float)v / mx * plot.height;
                    float bx = gx + p * bw + 1f, by = plot.y + plot.height - bh;
                    g.AddRect(bx, by, bw - 2f, Mathf.Max(1f, bh), PColor(p));
                    if (v > 0) Lab(host, v.ToString(), bx - 8f, by - 16f, bw + 14f, 14f, TextAnchor.MiddleCenter, Color.white);
                }
                Lab(host, gc.RegionName(k), plot.x + groupW * gi, plot.yMax + 5f, groupW, 18f, TextAnchor.MiddleCenter, Color.white, 14);
            }
            float lx = plot.x + 6f;
            for (int p = 0; p < np; p++)
            {
                g.AddRect(lx, plot.yMax + 33f, 10f, 10f, PColor(p));
                Lab(host, PName(p), lx + 14f, plot.yMax + 28f, 130f, 20f, TextAnchor.MiddleLeft, Color.white);
                lx += 140f;
            }
        }
    }
}
