using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dafuwon
{
    // 彈窗與「輪到我」的操作面板
    public partial class GameUI
    {
        bool showLotto;
        int lottoSkipSeq = -1;
        readonly List<int> lottoSel = new List<int>();
        int tradeTo = -1, tradeWant = -1, tradeGive = -1;

        void SetQty(string k, string v) { qty[k] = v; }
        string GetQty(string k, string def) { string v; return qty.TryGetValue(k, out v) ? v : def; }

        bool MustFlip()
        {
            var s = gc.S; var t = gc.MyTile();
            return gc.IsMyTurn && t != null && s.phase == "act" && !s.extraOn && t.type == "gem" && !s.flipUsed && s.deck.Exists(d => d.by < 0);
        }

        bool StockOk()
        {
            var s = gc.S; var t = gc.MyTile();
            return gc.IsMyTurn && t != null && (s.extraOn || (s.phase == "act" && t.type == "stock" && s.upUsed == 0));
        }

        string CurrentModalKey()
        {
            if (!gc.InGame) return "";
            var s = gc.S;
            if (s.phase == "over") return "over";
            if (showCharts) return "charts";
            if (s.auc != null) return "auc";
            if (s.cardShow != null) return "card";
            if (s.offer != null) return "offer";
            if (s.ask != null) return "ask";
            if (s.alloc != null) return "alloc";
            if (s.need != null) return "need";
            if (tradeTo >= 0 && !gc.CanOffer) tradeTo = -1;
            if (tradeTo >= 0) return "trade";
            if (gc.LottoCan && lottoSkipSeq != s.landSeq) return "lotto";
            if (showLotto && gc.HasLotto && s.lotto != null) return "lottoinfo";
            if (MustFlip()) return "flip";
            return "";
        }

        void BuildModal(RectTransform rt)
        {
            var dim = UK.Img(rt, null, new Color(0f, 0f, 0f, 0.45f), true);
            UK.Stretch(dim.rectTransform);
            aucTxt = null; aucFill = null;
            var s = gc.S;
            switch (modalKey)
            {
                case "over": BuildOver(rt, s); break;
                case "charts": BuildChartModal(rt, s); break;
                case "auc": BuildAuction(rt, s); break;
                case "card": BuildCardModal(rt, s); break;
                case "offer": BuildOffer(rt, s); break;
                case "ask": BuildAsk(rt, s); break;
                case "alloc": BuildAlloc(rt, s); break;
                case "need": BuildNeed(rt, s); break;
                case "trade": BuildTradeCompose(rt, s); break;
                case "lotto": BuildLotto(rt, s); break;
                case "lottoinfo": BuildLottoInfo(rt, s); break;
                case "flip": BuildFlip(rt, s); break;
            }
        }

        // ================= 遊戲結束 =================
        void BuildOver(RectTransform rt, GameSnap s)
        {
            var p = ModalPanel(rt, 620f, 0f, "遊戲結束");
            L(p, s.winner >= 0 ? PName(s.winner) + " 獲勝！" : "平局／遊戲結束", 26, Color.white, FontStyle.Bold);
            var order = new List<int>();
            for (int i = 0; i < s.P.Count; i++) order.Add(i);
            order.Sort((a, b) => gc.Assets(b).CompareTo(gc.Assets(a)));
            double top = Math.Max(1, gc.Assets(order[0]));
            for (int k = 0; k < order.Count; k++)
            {
                int i = order[k];
                var row = UK.New("Rank", p);
                UK.LE(row, 0, 34, 0, 34, 1, 0);
                var strip = UK.Img(row, null, PColor(i)); UK.Abs(strip.rectTransform, 0, 4, 5, 26);
                var nm = L(row, (k + 1) + ". " + PName(i) + (k == 0 ? "  冠軍" : ""), 17, Color.white, FontStyle.Bold); nm.horizontalOverflow = HorizontalWrapMode.Overflow;
                UK.Abs(nm.rectTransform, 12, 5, 230, 26);
                var bg = UK.Img(row, null, new Color(1f, 1f, 1f, 0.12f)); UK.Abs(bg.rectTransform, 250, 12, 190, 10);
                var fill = UK.Img(row, null, PColor(i)); UK.Abs(fill.rectTransform, 250, 12, 190f * (float)(gc.Assets(i) / top), 10);
                var amt = L(row, M(gc.Assets(i)), 17, Color.white, FontStyle.Bold, TextAnchor.UpperRight); UK.Abs(amt.rectTransform, 450, 5, 130, 26);
            }
            L(p, "各回合總資產", 14, UK.Dim);
            BuildAssetChart(p, 580f, 200f, s);
            UK.Space(p, 4);
            var r = UK.Row(p, 8);
            if (gc.IsHost) B(r, "再來一局（回到房間）", () => gc.Send("rematch"), BtnStyle.Primary, 42f);
            B(r, "離開房間", () => gc.Send("leave"), BtnStyle.Normal, 42f);
            if (!gc.IsHost) L(p, "等待房主回到房間…", 12, UK.Dim);
        }

        // ================= 拍賣 =================
        void BuildAuction(RectTransform rt, GameSnap s)
        {
            var a = s.auc;
            var p = ModalPanel(rt, 480f, 0f, "土地拍賣");
            L(p, gc.TileName(a.id), 24, Color.white, FontStyle.Bold);
            L(p, "賣方 " + PName(a.seller) + "　底價 " + M(a.basePrice), 14, UK.Dim);
            L(p, "目前價  " + M(a.price), 24, UK.Gold, FontStyle.Bold);
            L(p, "領先者：" + (a.leader >= 0 ? PName(a.leader) : "無"), 16);
            var barBg = UK.Img(p, null, new Color(1f, 1f, 1f, 0.12f));
            UK.LE(barBg.rectTransform, 0, 12, 0, 12, 1, 0);
            var fill = UK.Img(barBg.transform, null, UK.Accent);
            fill.rectTransform.anchorMin = new Vector2(0f, 0f); fill.rectTransform.anchorMax = new Vector2(1f, 1f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.offsetMin = Vector2.zero; fill.rectTransform.offsetMax = Vector2.zero;
            aucFill = fill.rectTransform;
            aucTxt = L(p, "", 12, UK.Dim);
            bool can = gc.Me != a.seller && gc.Me != a.leader && s.P[gc.Me].alive && !gc.Room.seats[gc.Me].away;
            var b = B(p, can ? "競標（加價）" : (gc.Me == a.seller ? "你是賣方" : gc.Me == a.leader ? "你目前領先中" : "無法競標"), () => gc.Act("aucBid"), BtnStyle.Primary, 46f, -1f, 19);
            b.interactable = can;
        }

        // ================= 翻牌結果 =================
        void BuildCardModal(RectTransform rt, GameSnap s)
        {
            var p = ModalPanel(rt, 480f, 0f, s.cardShow.fate ? "命運卡" : "寶石牌 #" + (s.cardShow.s + 1));
            L(p, gc.PlayerLabel(s.cardShow.by) + " 翻開：", 14, UK.Dim);
            L(p, string.IsNullOrEmpty(s.lastCard) ? "（翻開一張牌）" : Clean(s.lastCard), 22, Color.white, FontStyle.Bold);
            if (s.cardShow.n >= 2) L(p, "橫向連線 " + s.cardShow.n + " 張，另有連線獎金", 14, UK.Dim);
            UK.Space(p, 8);
            if (gc.IsMyTurn) B(p, "確認執行", () => gc.Act("cardOk"), BtnStyle.Primary, 46f, -1f, 19);
            else L(p, "等待 " + PName(s.turn) + " 確認…", 14, UK.Dim);
        }

        // ================= 交易（收到的提案） =================
        string LandText(int id) { return id >= 0 ? MapRepo.Data.levels[gc.LevelOf(id)] + "級" + gc.TileName(id) : ""; }
        string OfferGiveText(OfferState o)
        {
            string g = o.give >= 0 ? LandText(o.give) : "";
            if (o.cash > 0) g += (g != "" ? " ＋ " : "") + M(o.cash);
            return g;
        }

        void BuildOffer(RectTransform rt, GameSnap s)
        {
            var o = s.offer;
            var p = ModalPanel(rt, 520f, 0f, "玩家交易");
            L(p, PName(o.from) + " 向 " + PName(o.to) + " 提出：", 14, UK.Dim);
            L(p, "想要  " + LandText(o.want), 18, Color.white, FontStyle.Bold);
            L(p, "願意給  " + OfferGiveText(o), 18, Color.white, FontStyle.Bold);
            UK.Space(p, 8);
            if (gc.Me == o.to)
            {
                var r = UK.Row(p, 8);
                B(r, "接受", () => gc.Act("offerAccept"), BtnStyle.Primary, 46f, -1f, 19);
                B(r, "拒絕", () => gc.Act("offerDecline"), BtnStyle.Normal, 46f, -1f, 19);
            }
            else if (gc.Me == o.from)
            {
                L(p, "等待 " + PName(o.to) + " 回應…", 14, UK.Dim);
                B(p, "取消交易", () => gc.Act("offerCancel"), BtnStyle.Normal, 34f);
            }
            else L(p, "等待回應…", 14, UK.Dim);
        }

        // ================= 發出交易 =================
        void BuildTradeCompose(RectTransform rt, GameSnap s)
        {
            var me = s.P[gc.Me];
            var theirs = gc.LandsOf(tradeTo);
            var mine = gc.LandsOf(gc.Me);
            var p = ModalPanel(rt, 640f, 0f, "向 " + PName(tradeTo) + " 發出交易");
            L(p, "① 想要對方的哪塊地", 17, Color.white, FontStyle.Bold);
            var sa = ScrollBox(p, 130f, "tradeA");
            foreach (var t in theirs)
            {
                int id = t.id;
                string lab = MapRepo.Data.levels[gc.LevelOf(id)] + "　" + gc.TileName(id) + "（地價 " + M(t.price) + "，過路費 " + M(gc.Toll(t)) + "）";
                B(sa, lab, () => { tradeWant = id; Dirty(); }, tradeWant == id ? BtnStyle.Selected : BtnStyle.Normal, 32f, -1f, 14);
            }
            if (theirs.Count == 0) L(sa, "對方沒有土地", 14, UK.Dim);

            L(p, "② 你願意給（可加自己的一塊地，或只給現金）", 17, Color.white, FontStyle.Bold);
            var sb = ScrollBox(p, 130f, "tradeB");
            B(sb, "不加土地", () => { tradeGive = -1; Dirty(); }, tradeGive < 0 ? BtnStyle.Selected : BtnStyle.Normal, 32f, -1f, 14);
            foreach (var t in mine)
            {
                int id = t.id;
                string lab = MapRepo.Data.levels[gc.LevelOf(id)] + "　" + gc.TileName(id) + "（地價 " + M(t.price) + "，過路費 " + M(gc.Toll(t)) + "）";
                B(sb, lab, () => { tradeGive = id; Dirty(); }, tradeGive == id ? BtnStyle.Selected : BtnStyle.Normal, 32f, -1f, 14);
            }

            var cr = UK.Row(p, 8);
            L(cr, "③ 再加現金（你有 " + M(me.cash) + "）", 17, Color.white, FontStyle.Bold);
            UK.Flex(cr);
            UK.Input(cr, GetQty("trade_cash", "0"), 9, v => SetQty("trade_cash", v), 32f, 120f, true);
            int cash; if (!int.TryParse(GetQty("trade_cash", "0"), out cash)) cash = 0;
            cash = Mathf.Max(0, cash);

            bool valid = tradeWant >= 0 && (tradeGive >= 0 || cash > 0) && cash <= me.cash;
            string sum = tradeWant < 0 ? "請先選擇想要的土地，並加上自己的一塊地或現金"
                : "你提出：" + (tradeGive >= 0 ? gc.TileName(tradeGive) : "") + (tradeGive >= 0 && cash > 0 ? " ＋ " : "") + (cash > 0 ? M(cash) : "") + "　換　" + gc.TileName(tradeWant);
            if (cash > me.cash) sum = "現金不足";
            L(p, sum, 15);
            L(p, "每回合最多提出 3 次（已提出 " + s.offerN + " 次）。輸入現金後，請再按一下下面的「送出」。", 12, UK.Dim);
            var r = UK.Row(p, 8);
            B(r, "送出交易", () =>
            {
                int c2; if (!int.TryParse(GetQty("trade_cash", "0"), out c2)) c2 = 0;
                gc.ActOffer(tradeTo, tradeWant, tradeGive, Mathf.Max(0, c2));
                tradeTo = -1; Dirty();
            }, BtnStyle.Primary, 42f).interactable = valid;
            B(r, "取消", () => { tradeTo = -1; Dirty(); }, BtnStyle.Normal, 42f);
        }

        // ================= 選項 =================
        void BuildAsk(RectTransform rt, GameSnap s)
        {
            var a = s.ask;
            var p = ModalPanel(rt, 540f, 0f, "請選擇");
            if (!gc.IsMyTurn) { L(p, PName(s.turn) + " 正在選擇：" + Clean(a.title), 16); return; }
            L(p, Clean(a.title), 18, Color.white, FontStyle.Bold);
            var sc = ScrollBox(p, Mathf.Min(300f, 44f * a.opts.Count + 8f), "ask");
            for (int i = 0; i < a.opts.Count; i++)
            {
                int idx = i;
                B(sc, Clean(a.opts[i].label), () => gc.Act("askPick", idx), BtnStyle.Normal, 40f);
            }
            if (a.skip) B(p, "放棄", () => gc.Act("askSkip"), BtnStyle.Normal, 34f);
        }

        // ================= 重新分配股票 =================
        void BuildAlloc(RectTransform rt, GameSnap s)
        {
            var al = s.alloc;
            var p = ModalPanel(rt, 580f, 0f, "隨意分配股票");
            if (!gc.IsMyTurn) { L(p, PName(s.turn) + " 正在重新分配股票…", 16); return; }
            if (allocVals == null) allocVals = new Dictionary<string, int>(al.vals);
            L(p, "共 " + al.total + " 張，每區最多 " + GameController.MaxHold + "。", 14, UK.Dim);
            int sum = 0;
            foreach (var key in MapRepo.RegionKeys)
            {
                string k = key;
                int v; allocVals.TryGetValue(k, out v);
                sum += v;
                var r = UK.Row(p, 6);
                var nm = L(r, gc.RegionName(k), 17); UK.LE(nm, 90, -1, 90, -1, 0, 0);
                B(r, "-10", () => { allocVals[k] = Math.Max(0, allocVals[k] - 10); Dirty(); }, BtnStyle.Normal, 34f, 54f, 14);
                B(r, "-1", () => { allocVals[k] = Math.Max(0, allocVals[k] - 1); Dirty(); }, BtnStyle.Normal, 34f, 46f, 14);
                var vt = L(r, v.ToString(), 18, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter); UK.LE(vt, 64, -1, 64, -1, 0, 0);
                B(r, "+1", () => { allocVals[k] = Math.Min(GameController.MaxHold, allocVals[k] + 1); Dirty(); }, BtnStyle.Normal, 34f, 46f, 14);
                B(r, "+10", () => { allocVals[k] = Math.Min(GameController.MaxHold, allocVals[k] + 10); Dirty(); }, BtnStyle.Normal, 34f, 54f, 14);
            }
            L(p, "已分配 " + sum + " / " + al.total + (sum == al.total ? "" : (sum > al.total ? "（多了 " + (sum - al.total) + "）" : "（還差 " + (al.total - sum) + "）")), 16);
            UK.Space(p, 4);
            B(p, "確定", () => { gc.ActAlloc(allocVals); allocVals = null; Dirty(); }, BtnStyle.Primary, 44f, -1f, 19).interactable = sum == al.total;
        }

        // ================= 缺錢：賣股、賣地 =================
        void BuildNeed(RectTransform rt, GameSnap s)
        {
            var n = s.need;
            var p0 = s.P[n.who];
            var p = ModalPanel(rt, 620f, 0f, "現金不足");
            if (gc.Me != n.who) { L(p, PName(n.who) + " 正在籌錢：" + Clean(n.desc) + " " + M(n.amount), 16); return; }
            L(p, Clean(n.desc) + "　需要 " + M(n.amount), 18, Color.white, FontStyle.Bold);
            double shortage = Math.Max(0, n.amount - p0.cash);
            L(p, "現金 " + M(p0.cash) + (shortage > 0 ? "　還差 " + M(shortage) : "　已經足夠"), 15, shortage > 0 ? Color.white : UK.Dim);
            if (p0.cash >= n.amount) B(p, "確認支付", () => gc.Act("confirmNeed"), BtnStyle.Primary, 42f);
            if (!n.forced) B(p, "取消", () => gc.Act("cancelNeed"), BtnStyle.Normal, 32f);

            var sc = ScrollBox(p, 260f, "need");
            bool hasStock = false;
            foreach (var key in MapRepo.RegionKeys)
            {
                int held; p0.st.TryGetValue(key, out held);
                if (held <= 0) continue;
                hasStock = true;
                string kk = key; int hh = held;
                double pr; s.stock.TryGetValue(key, out pr);
                var r = UK.Row(sc, 6);
                var nm = L(r, gc.RegionName(key) + " " + M(pr) + " 持 " + held, 15); UK.LE(nm, 230, -1, 230, -1, 0, 0);
                B(r, "賣到夠付", () => gc.Act("sellEnough", kk), BtnStyle.Normal, 32f, -1f, 14);
                B(r, "賣 1", () => gc.Act("sellStock", kk, 1), BtnStyle.Normal, 32f, 56f, 14);
                B(r, "全賣", () => gc.Act("sellStock", kk, hh), BtnStyle.Normal, 32f, 60f, 14);
            }
            if (!hasStock)
            {
                L(sc, "沒有股票了，只能拍賣土地：", 15);
                foreach (var t in gc.LandsOf(gc.Me))
                {
                    int id = t.id;
                    double iv; s.inv.TryGetValue(id.ToString(), out iv);
                    B(sc, "拍賣 " + gc.TileName(id) + "（底價 " + M(t.price + iv) + "）", () => gc.Act("sellLand", id), BtnStyle.Normal, 34f, -1f, 14);
                }
            }
        }

        // ================= 樂透 =================
        void BuildLottoGrid(Transform parent, GameSnap s, bool selectable)
        {
            var L0 = s.lotto;
            int lastW = L0.last != null ? L0.last.w : -1;
            for (int row = 0; row < 7; row++)
            {
                var r = UK.Row(parent, 4, TextAnchor.MiddleCenter);
                for (int col = 0; col < 7; col++)
                {
                    int n = row * 7 + col + 1;
                    int owner;
                    bool taken = L0.nums.TryGetValue(n.ToString(), out owner);
                    GameObject cell;
                    if (taken)
                    {
                        var im = UK.Img(r, UK.Round(PColor(owner), Color.clear, 0f, 8), Color.white);
                        UK.LE(im.rectTransform, 62, 40, 62, 40, 0, 0);
                        var t1 = L(im.transform, n.ToString(), 16, UK.Ink, FontStyle.Bold, TextAnchor.UpperCenter); UK.Stretch(t1.rectTransform, 0f, 2f);
                        var t2 = L(im.transform, "P" + (owner + 1), 11, UK.Ink, FontStyle.Normal, TextAnchor.LowerCenter); UK.Stretch(t2.rectTransform, 0f, 2f);
                        cell = im.gameObject;
                    }
                    else if (selectable)
                    {
                        bool sel = lottoSel.Contains(n);
                        int nn = n;
                        var b = B(r, n.ToString(), () =>
                        {
                            if (lottoSel.Contains(nn)) lottoSel.Remove(nn);
                            else if (lottoSel.Count < GameController.LottoMax) lottoSel.Add(nn);
                            Dirty();
                        }, sel ? BtnStyle.Selected : BtnStyle.Normal, 40f, 62f, 16);
                        cell = b.gameObject;
                    }
                    else
                    {
                        var im = UK.Img(r, UK.Round(new Color(1f, 1f, 1f, 0.08f), Color.clear, 0f, 8), Color.white);
                        UK.LE(im.rectTransform, 62, 40, 62, 40, 0, 0);
                        var t1 = L(im.transform, n.ToString(), 16, UK.Dim, FontStyle.Normal, TextAnchor.MiddleCenter); UK.Stretch(t1.rectTransform);
                        cell = im.gameObject;
                    }
                    if (n == lastW)
                    {
                        var ol = UK.Img(cell.transform, UK.Round(new Color(0, 0, 0, 0), new Color(1f, 0.85f, 0.2f), 2.5f, 8), Color.white);
                        UK.Stretch(ol.rectTransform);
                    }
                }
            }
        }

        string LottoLastText(GameSnap s)
        {
            var L0 = s.lotto;
            if (L0.last == null) return "首次開獎：第 " + GameController.LottoEvery + " 輪結束時";
            return "上期（第 " + L0.last.period + " 期）開出 " + L0.last.w + "：" + (L0.last.by >= 0 ? PName(L0.last.by) + " 中獎 " + M(L0.last.prize) : "無人中獎，獎金累積");
        }

        void BuildLotto(RectTransform rt, GameSnap s)
        {
            var L0 = s.lotto;
            lottoSel.RemoveAll(n => L0.nums.ContainsKey(n.ToString()));   // 被別人選走的號碼自動取消
            var me = s.P[gc.Me];
            var p = ModalPanel(rt, 600f, 0f, "樂透");
            L(p, "第 " + L0.period + " 期　獎金 " + M(L0.pot) + "　" + (gc.LottoLeft == 1 ? "本輪結束開獎" : "還有 " + gc.LottoLeft + " 輪開獎"), 17, Color.white, FontStyle.Bold);
            L(p, "點選號碼（單次最多 " + GameController.LottoMax + " 個，每號 " + M(GameController.LottoPrice) + "）；有顏色的號碼已被選走", 12, UK.Dim);
            BuildLottoGrid(p, s, true);
            int cost = lottoSel.Count * GameController.LottoPrice;
            L(p, "已選 " + lottoSel.Count + "／" + GameController.LottoMax + "　花費 " + M(cost) + "（現金 " + M(me.cash) + (me.cash >= cost ? "" : "，不足") + "）", 15);
            L(p, LottoLastText(s), 12, UK.Dim);
            var r = UK.Row(p, 6);
            B(r, "購買", () =>
            {
                var list = new List<int>(lottoSel);
                list.Sort();
                gc.ActLotto(list);
                lottoSel.Clear(); Dirty();
            }, BtnStyle.Primary, 42f).interactable = lottoSel.Count > 0 && me.cash >= cost;
            B(r, "隨機選 1 個", () =>
            {
                var free = new List<int>();
                for (int n = 1; n <= GameController.LottoN; n++) if (!L0.nums.ContainsKey(n.ToString()) && !lottoSel.Contains(n)) free.Add(n);
                if (free.Count > 0 && lottoSel.Count < GameController.LottoMax) lottoSel.Add(free[UnityEngine.Random.Range(0, free.Count)]);
                Dirty();
            }, BtnStyle.Normal, 42f);
            B(r, "清除", () => { lottoSel.Clear(); Dirty(); }, BtnStyle.Normal, 42f);
            B(r, "不買了", () => { lottoSkipSeq = s.landSeq; lottoSel.Clear(); Dirty(); }, BtnStyle.Normal, 42f);
        }

        void BuildLottoInfo(RectTransform rt, GameSnap s)
        {
            var L0 = s.lotto;
            var p = ModalPanel(rt, 600f, 0f, "樂透號碼表");
            L(p, "第 " + L0.period + " 期　獎金 " + M(L0.pot) + "　" + (gc.LottoLeft == 1 ? "本輪結束開獎" : "還有 " + gc.LottoLeft + " 輪開獎") + "　每號 " + M(GameController.LottoPrice), 16, Color.white, FontStyle.Bold);
            BuildLottoGrid(p, s, false);
            L(p, LottoLastText(s), 14, UK.Dim);
            var cnt = new int[s.P.Count];
            foreach (var kv in L0.nums) if (kv.Value >= 0 && kv.Value < cnt.Length) cnt[kv.Value]++;
            string own = "";
            for (int i = 0; i < cnt.Length; i++) own += PName(i) + " " + cnt[i] + " 個　";
            L(p, "持有：" + own, 14, UK.Dim);
            B(p, "關閉", () => { showLotto = false; Dirty(); }, BtnStyle.Primary, 40f);
        }

        // ================= 翻牌 =================
        void BuildFlip(RectTransform rt, GameSnap s)
        {
            var room = gc.Room;
            var p = ModalPanel(rt, 580f, 0f, "寶石格：翻一張牌");
            L(p, "點選一張牌（翻完才能結束回合）。顏色代表已被誰翻走。", 14, UK.Dim);
            for (int row = 0; row < 7; row++)
            {
                var r = UK.Row(p, 4, TextAnchor.MiddleCenter);
                for (int col = 0; col < 7; col++)
                {
                    int idx = row * 7 + col;
                    if (idx >= s.deck.Count) break;
                    var d = s.deck[idx];
                    if (d.by >= 0)
                    {
                        Color pc = d.by < room.seats.Count ? MapRepo.PlayerColor(room.seats[d.by].color) : UK.Dim;
                        var im = UK.Img(r, UK.Round(pc, Color.clear, 0f, 8), Color.white);
                        UK.LE(im.rectTransform, 64, 44, 64, 44, 0, 0);
                        var t = L(im.transform, (idx + 1).ToString(), 17, UK.Ink, FontStyle.Bold, TextAnchor.MiddleCenter); UK.Stretch(t.rectTransform);
                    }
                    else
                    {
                        int ii = idx;
                        B(r, (idx + 1).ToString(), () => gc.Act("flipAt", ii), BtnStyle.Normal, 44f, 64f, 17);
                    }
                }
            }
        }

        // ================= 我的回合：底部操作面板 =================
        void BuildActions(RectTransform rt)
        {
            var s = gc.S;
            if (!gc.IsMyTurn)
            {
                var p0 = PanelAt(rt, BC, BC, new Vector2(0f, 12f), 340f, 0f);
                L(p0, "輪到 " + PName(s.turn) + "…", 17, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
                return;
            }
            var tile = gc.MyTile();
            if (tile == null) return;

            if (s.phase == "roll")
            {
                var pr = PanelAt(rt, BC, BC, new Vector2(0f, 12f), 320f, 0f, "輪到你了");
                B(pr, "擲骰子", () => gc.Act("roll"), BtnStyle.Primary, 56f, -1f, 22).interactable = !s.busy;
                return;
            }

            if (s.phase == "move")
            {
                var pm = PanelAt(rt, BC, BC, new Vector2(0f, 12f), 500f, 0f, "移動");
                if (s.choices != null && s.choices.Count > 0)
                {
                    L(pm, "走到岔路了：點棋盤上閃爍的格子，或按下面的按鈕", 14, UK.Dim);
                    var r = UK.Row(pm, 6);
                    foreach (int id in s.choices) { int cid = id; B(r, gc.TileName(id), () => gc.Act("pick", cid), BtnStyle.Normal, 40f); }
                }
                else L(pm, "移動中…（剩 " + s.left + " 步）", 16);
                return;
            }

            // ---- phase == act ----
            bool mustFlip = MustFlip();
            var ups = new List<TileDef>();
            if (tile.type == "start" || tile.type == "stock" || gc.OnOwnS)
                foreach (var t in gc.LandsOf(gc.Me)) if (gc.UpgradeBlocker(t.id) == null) ups.Add(t);

            var p = PanelAt(rt, BC, BC, new Vector2(0f, 12f), 480f, 0f);
            var head = UK.Row(p, 6);
            L(head, "你停在：" + gc.TileName(tile.id), 17, Color.white, FontStyle.Bold);
            UK.Flex(head);
            if (tile.type == "land") L(head, gc.RegionName(tile.region), 14, UK.Dim);

            if (tile.type == "land")
            {
                int o = gc.OwnerOf(tile.id), lv = gc.LevelOf(tile.id);
                if (o < 0) B(p, "買下這塊地　" + M(tile.price), () => gc.Act("buyLand"), BtnStyle.Primary, 40f);
                else if (o == gc.Me)
                {
                    if (lv >= 5)
                        L(p, gc.UpFull ? "S 級地：本回合已升級兩塊地" : "自己的 S 級地：可再升級另外兩塊地（還可升 " + (gc.UpCap - s.upUsed) + " 塊）", 14, UK.Dim);
                    else if (s.justBought == tile.id) L(p, "剛買下，下次再踩到才能升級", 14, UK.Dim);
                    else if (gc.UpFull) L(p, "本回合已升級過", 14, UK.Dim);
                    else
                    {
                        string why = gc.UpgradeBlocker(tile.id);
                        string lab = "升級 " + MapRepo.Data.levels[lv] + "→" + MapRepo.Data.levels[lv + 1] + "（" + MapRepo.Data.levelNames[lv + 1] + "）　" + M(gc.UpgradeCost(tile, lv));
                        int tid = tile.id;
                        B(p, lab, () => gc.Act("upgradeAt", tid), BtnStyle.Primary, 40f).interactable = why == null;
                    }
                }
                else
                {
                    if (lv > 0) L(p, "此地為 " + MapRepo.Data.levels[lv] + " 級，只有 E 級土地可被強制併購", 14, UK.Dim);
                    else
                    {
                        B(p, "強制併購　" + M(tile.price * GameController.BuyoutMult), () => gc.Act("buyout"), BtnStyle.Primary, 40f);
                        L(p, "原價 ×" + GameController.BuyoutMult + "，付給 " + PName(o) + "（僅限 E 級）", 12, UK.Dim);
                    }
                }
            }
            else if (tile.type == "gem")
                L(p, s.flipUsed ? "本回合已翻牌" + (string.IsNullOrEmpty(s.lastCard) ? "" : "：" + Clean(s.lastCard)) : (mustFlip ? "請先翻牌，翻完才能結束回合" : "牌已翻完"), 14, UK.Dim);
            else if (tile.type == "lotto")
            {
                if (s.lottoUsed) L(p, "本回合已購買樂透", 14, UK.Dim);
                else if (gc.LottoFreeCount <= 0) L(p, "號碼已全部被選走", 14, UK.Dim);
                else if (lottoSkipSeq == s.landSeq) B(p, "選樂透號碼", () => { lottoSkipSeq = -1; Dirty(); }, BtnStyle.Normal, 36f);
            }
            else if (tile.type == "fate" && !string.IsNullOrEmpty(s.lastCard) && s.lastCard.StartsWith("\uD83D\uDD2E"))
                L(p, Clean(s.lastCard), 14, UK.Dim);
            else if (tile.type == "stock")
                L(p, s.upUsed > 0 ? "本回合已升級過（本次不能買賣股票）" : !gc.NoTrade ? "已買賣股票，本次不能升級土地" : "可在右下買賣股票；不買賣時也可改為升級一塊地", 14, UK.Dim);
            else if (tile.type == "start")
                L(p, gc.UpFull ? "本回合已升級過" : "起點：可升級一塊地", 14, UK.Dim);

            if (ups.Count > 0)
            {
                L(p, "可升級的土地（也可直接點棋盤上自己的土地）：", 12, UK.Dim);
                var sc = ScrollBox(p, Mathf.Min(ups.Count, 4) * 38f + 8f, "ups");
                foreach (var t in ups)
                {
                    int lv = gc.LevelOf(t.id), tid = t.id;
                    string lab = gc.TileName(t.id) + "　" + MapRepo.Data.levels[lv] + "→" + MapRepo.Data.levels[lv + 1] + "　" + M(gc.UpgradeCost(t, lv));
                    B(sc, lab, () => gc.Act("upgradeAt", tid), BtnStyle.Normal, 32f, -1f, 15);
                }
            }

            UK.Space(p, 2);
            B(p, mustFlip ? "結束回合（請先翻牌）" : "結束回合", () => gc.Act("endTurn"), mustFlip ? BtnStyle.Normal : BtnStyle.Primary, 40f, -1f, 18).interactable = !mustFlip;
        }

        // ---------- 股市買賣 ----------
        void BuildStockTrade(RectTransform rt)
        {
            var s = gc.S;
            var me = s.P[gc.Me];
            var p = PanelAt(rt, C, C, new Vector2(0f, 20f), 440f, 0f, "股市買賣");   // 右下角留給玩家資訊，買賣面板放畫面中央偏下
            L(p, "現金 " + M(me.cash) + "　（每區每次限買或賣一次）", 13, UK.Dim);
            foreach (var key in MapRepo.RegionKeys)
            {
                string k = key;
                double price; s.stock.TryGetValue(k, out price);
                int held = Held(me, k);
                bool done; s.traded.TryGetValue(k, out done);
                var r = UK.Row(p, 4);
                var nm = L(r, gc.RegionName(k), 15); UK.LE(nm, 60, -1, 60, -1, 0, 0);
                var pt = L(r, M(price), 15); UK.LE(pt, 60, -1, 60, -1, 0, 0);
                var ht = L(r, "持" + held, 13, UK.Dim); UK.LE(ht, 44, -1, 44, -1, 0, 0);
                UK.Input(r, GetQty(k, "1"), 4, v => SetQty(k, v), 30f, 52f, true);
                int heldC = held; double priceC = price; double cashC = me.cash;
                B(r, "最大", () =>
                {
                    int mx = (int)Math.Max(1, Math.Min(GameController.MaxHold - heldC, Math.Floor(cashC / Math.Max(1.0, priceC))));
                    SetQty(k, mx.ToString()); Dirty();
                }, BtnStyle.Normal, 30f, 46f, 13).interactable = !done;
                B(r, "買", () => gc.ActTrade(k, 1, ParseQty(GetQty(k, "1"))), BtnStyle.Normal, 30f, 38f, 14).interactable = !done;
                B(r, "賣", () => gc.ActTrade(k, -1, ParseQty(GetQty(k, "1"))), BtnStyle.Normal, 30f, 38f, 14).interactable = !done;
            }
            if (s.extraOn) B(p, "完成買賣，繼續前進", () => gc.Act("closeExtra"), BtnStyle.Primary, 40f);
        }

        static int ParseQty(string q)
        {
            int v; return int.TryParse(q, out v) ? Mathf.Max(1, v) : 1;
        }
    }
}
