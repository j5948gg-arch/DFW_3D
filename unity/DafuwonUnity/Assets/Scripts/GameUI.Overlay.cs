using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dafuwon
{
    // 每幀都在動的東西：金額跳動、骰子、拍賣倒數、提示訊息、回合橫幅、格子資訊卡、飄字
    public partial class GameUI
    {
        RectTransform overlay, fxRoot;
        Image toastBg, bannerBg, tipBg;
        Text toastTxt, bannerTxt, tipTxt;
        string lastToast = "";
        float bannerT0 = -10f;
        int tipId = -1;
        bool countInit, fxHooked;
        float nextDiceFlip; int diceFace = 1;

        class FxItem { public Text t; public int seat; public float t0; }
        readonly List<FxItem> fxItems = new List<FxItem>();

        void BuildOverlays()
        {
            overlay = UK.New("Overlay", canvasRt);
            UK.Stretch(overlay);

            toastBg = UK.Img(overlay, UK.Round(new Color(0.12f, 0.17f, 0.27f, 0.97f), new Color(1f, 0.7f, 0.3f, 0.7f), 1.5f, 14), Color.white);
            UK.Place(toastBg.rectTransform, BC, BC, new Vector2(0f, 90f), new Vector2(580f, 50f));
            toastTxt = UK.Txt(toastBg.transform, "", 17, Color.white, TextAnchor.MiddleCenter);
            UK.Stretch(toastTxt.rectTransform, 14f, 4f);
            toastBg.gameObject.SetActive(false);

            bannerBg = UK.Img(overlay, UK.Round(new Color(0.07f, 0.09f, 0.14f, 0.9f), UK.Accent, 2f, 16), Color.white);
            UK.Place(bannerBg.rectTransform, TC, TC, new Vector2(0f, -170f), new Vector2(420f, 90f));
            bannerTxt = UK.Txt(bannerBg.transform, "", 30, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UK.Stretch(bannerTxt.rectTransform, 10f, 4f);
            bannerBg.gameObject.SetActive(false);

            tipBg = UK.Img(overlay, UK.Round(new Color(0.07f, 0.09f, 0.14f, 0.95f), new Color(1f, 1f, 1f, 0.15f), 1.5f, 12), Color.white);
            UK.Place(tipBg.rectTransform, C, TL, Vector2.zero, new Vector2(250f, 100f));
            tipTxt = UK.Txt(tipBg.transform, "", 14, Color.white, TextAnchor.UpperLeft);
            UK.Stretch(tipTxt.rectTransform, 10f, 8f);
            tipBg.gameObject.SetActive(false);

            fxRoot = UK.New("Fx", overlay);
            UK.Stretch(fxRoot);
            if (!fxHooked) { fxHooked = true; gc.OnMoneyFx += OnMoney; }
        }

        void OnMoney(int seat, double amt)
        {
            if (fxRoot == null || !gc.InGame) return;
            var t = UK.Txt(fxRoot, (amt < 0 ? "-" : "+") + M(Math.Abs(amt)), 26, amt < 0 ? UK.Bad : UK.Good, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UK.Place(t.rectTransform, C, C, Vector2.zero, new Vector2(220f, 40f));
            var ol = t.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.85f); ol.effectDistance = new Vector2(1.5f, -1.5f);
            fxItems.Add(new FxItem { t = t, seat = seat, t0 = Time.unscaledTime });
        }

        void ShowBanner(string text)
        {
            bannerTxt.text = text;
            bannerT0 = Time.unscaledTime;
        }

        // 進入遊戲時，把跳動中的數字直接對齊到實際值
        void PreUpdate()
        {
            if (!gc.InGame) { countInit = false; lastRound = -1; lastTurn = -1; lastRollSeq = -1; return; }
            if (countInit) return;
            var s = gc.S;
            for (int i = 0; i < 4 && i < s.P.Count; i++) { shownCash[i] = s.P[i].cash; shownAssets[i] = gc.Assets(i); }
            countInit = true;
        }

        void UpdateDynamic()
        {
            if (!ready || overlay == null) return;
            float dt = Time.unscaledDeltaTime;
            UpdateToast();
            if (gc.InGame)
            {
                var s = gc.S;
                UpdateCounts(s, dt);
                UpdateDice(s);
                UpdateAuction(s);
                UpdateMinimapDots();
                TrackBanner(s);
            }
            UpdateBanner();
            UpdateTip();
            UpdateFx();
        }

        void UpdateToast()
        {
            if (gc.ToastVisible)
            {
                if (!toastBg.gameObject.activeSelf) toastBg.gameObject.SetActive(true);
                if (lastToast != gc.ToastText) { lastToast = gc.ToastText; toastTxt.text = lastToast; }
                float a = Mathf.Clamp01(gc.ToastRemain / 0.4f);
                toastBg.color = new Color(1f, 1f, 1f, a);
                toastTxt.color = new Color(1f, 1f, 1f, a);
            }
            else if (toastBg.gameObject.activeSelf) toastBg.gameObject.SetActive(false);
        }

        // 現金／資產：數字滾動到新的值
        void UpdateCounts(GameSnap s, float dt)
        {
            float k = 1f - Mathf.Exp(-7f * dt);
            for (int i = 0; i < 4 && i < s.P.Count; i++)
            {
                if (cardCash[i] != null)
                {
                    double t = s.P[i].cash;
                    shownCash[i] += (t - shownCash[i]) * k;
                    if (Math.Abs(t - shownCash[i]) < 1) shownCash[i] = t;
                    string txt = "現金 " + M(Math.Round(shownCash[i]));
                    if (cardCash[i].text != txt) cardCash[i].text = txt;
                }
                if (cardAssets[i] != null)
                {
                    double t = gc.Assets(i);
                    shownAssets[i] += (t - shownAssets[i]) * k;
                    if (Math.Abs(t - shownAssets[i]) < 1) shownAssets[i] = t;
                    string txt = "資產 " + M(Math.Round(shownAssets[i]));
                    if (cardAssets[i].text != txt) cardAssets[i].text = txt;
                    // 超過 20 萬（勝利門檻）：外框發亮呼吸，資產數字在金色與白色之間閃
                    bool rich = s.P[i].alive && shownAssets[i] >= MapRepo.Data.winAssets;
                    float pu = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
                    if (cardGlow[i] != null)
                    {
                        if (cardGlow[i].gameObject.activeSelf != rich) cardGlow[i].gameObject.SetActive(rich);
                        if (rich) cardGlow[i].color = new Color(1f, 0.82f, 0.2f, 0.35f + 0.65f * pu);
                    }
                    cardAssets[i].color = rich ? Color.Lerp(UK.Gold, Color.white, pu) : UK.Gold;
                }
            }
        }

        // 左上角的小骰子：擲出後 0.9 秒內快速跳動，之後停在結果
        void UpdateDice(GameSnap s)
        {
            if (lastRollSeq < 0 || s.rollSeq < lastRollSeq) lastRollSeq = s.rollSeq;
            else if (s.rollSeq > lastRollSeq) { lastRollSeq = s.rollSeq; rollUntil = Time.unscaledTime + 1.0f; }
            if (dicePips[0] == null) return;
            int v = s.dice > 0 ? s.dice : 0;
            if (Time.unscaledTime < rollUntil)
            {
                if (Time.unscaledTime > nextDiceFlip) { nextDiceFlip = Time.unscaledTime + 0.06f; diceFace = UnityEngine.Random.Range(1, 7); }
                v = diceFace;
            }
            if (v == diceShown) return;
            diceShown = v;
            for (int i = 0; i < 9; i++) dicePips[i].gameObject.SetActive(Array.IndexOf(DicePat[v], i) >= 0);
        }

        void UpdateAuction(GameSnap s)
        {
            if (modalKey != "auc" || s.auc == null || aucFill == null || aucTxt == null) return;
            long left = Math.Max(0, s.auc.endAt - gc.ServerNowMs);
            aucFill.anchorMax = new Vector2(Mathf.Clamp01(left / 6000f), 1f);
            var img = aucFill.GetComponent<Image>();
            if (img != null) img.color = left < 2000 ? UK.Bad : UK.Accent;
            aucTxt.text = "倒數 " + (left / 1000.0).ToString("0.0") + " 秒；每次加價 +$500 並重新倒數，無人再加價即得標";
        }

        // 回合橫幅：新的一輪／輪到誰
        void TrackBanner(GameSnap s)
        {
            if (s.phase == "over") return;
            bool newRound = s.roundNo != lastRound, newTurn = s.turn != lastTurn;
            if (!newRound && !newTurn) return;
            lastRound = s.roundNo; lastTurn = s.turn;
            string t = (newRound ? "第 " + s.roundNo + " 輪\n" : "") + (gc.IsMyTurn ? "<color=#ffc861>輪到你了！</color>" : "輪到 " + PName(s.turn));
            ShowBanner(t);
        }

        void UpdateBanner()
        {
            float age = Time.unscaledTime - bannerT0;
            if (age > 2.0f || age < 0f) { if (bannerBg.gameObject.activeSelf) bannerBg.gameObject.SetActive(false); return; }
            if (!bannerBg.gameObject.activeSelf) bannerBg.gameObject.SetActive(true);
            float e = Mathf.Clamp01(age / 0.28f);
            e = 1f - (1f - e) * (1f - e);                                   // 滑入（先快後慢）
            float a = age < 1.5f ? 1f : 1f - (age - 1.5f) / 0.5f;           // 最後 0.5 秒淡出
            bannerBg.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-340f, 0f, e), -170f);
            bannerBg.color = new Color(1f, 1f, 1f, a);
            bannerTxt.color = new Color(1f, 1f, 1f, a);
        }

        // ---------- 滑鼠停在格子上的資訊卡 ----------
        string TileTip(int id)
        {
            var t = gc.TileAt(id);
            if (t == null) return "";
            var sb = new System.Text.StringBuilder();
            sb.Append("<b>").Append(gc.TileName(id));
            if (t.type == "land") sb.Append("（").Append(gc.RegionName(t.region)).Append("）");
            sb.Append("</b>");
            string dim = "<color=#" + UK.Hex(UK.Dim) + ">";
            if (t.type == "land")
            {
                int o = gc.OwnerOf(id), lv = gc.LevelOf(id);
                sb.Append("\n").Append(dim).Append("地價 ").Append(M(t.price)).Append("</color>");
                if (o < 0) sb.Append("\n").Append(dim).Append("無人持有</color>");
                else
                {
                    sb.Append("\n<color=#").Append(UK.Hex(PColor(o))).Append(">持有者：").Append(PName(o)).Append("</color>");
                    sb.Append("\n").Append(dim).Append("等級 ").Append(LvName(lv)).Append("</color>");
                    sb.Append("\n<color=#").Append(UK.Hex(UK.Accent)).Append(">過路費 ").Append(M(gc.Toll(t))).Append("</color>");
                    if (gc.MonoOwner(t.region) >= 0) sb.Append("\n<color=#").Append(UK.Hex(UK.Good)).Append(">獨佔加成：過路費 +20%</color>");
                    if (o == gc.Me && lv < 5) sb.Append("\n").Append(dim).Append("升級費用 ").Append(M(gc.UpgradeCost(t, lv))).Append("</color>");
                    if (gc.Resting(o)) sb.Append("\n<color=#c3b8ff>持有者休息中：免過路費</color>");
                }
            }
            else
            {
                string d = "";
                switch (t.type)
                {
                    case "start": d = "經過起點結算；資產達標再經過起點就獲勝。"; break;
                    case "stock": d = "停留可買賣股票（或改為升級一塊地）。"; break;
                    case "gem": d = "停留可翻一張牌，領寶石。"; break;
                    case "fate": d = "抽一張命運卡。"; break;
                    case "lotto": d = "選樂透號碼，每號 " + M(GameController.LottoPrice) + "。"; break;
                    case "rest": d = "休息；停在這裡時，別人踩到你的地不用付過路費。"; break;
                }
                if (d != "") sb.Append("\n").Append(dim).Append(d).Append("</color>");
            }
            return sb.ToString();
        }

        void UpdateTip()
        {
            int id = (gc.InGame && modalKey == "") ? gc.board.HoverTile : -1;
            if (id < 0) { if (tipBg.gameObject.activeSelf) tipBg.gameObject.SetActive(false); tipId = -1; return; }
            if (!tipBg.gameObject.activeSelf) tipBg.gameObject.SetActive(true);
            string txt = TileTip(id);
            if (tipId != id || tipTxt.text != txt)
            {
                tipId = id;
                tipTxt.text = txt;
                float h = tipTxt.preferredHeight + 18f;
                tipBg.rectTransform.sizeDelta = new Vector2(250f, h);
            }
            Vector2 lp;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, Input.mousePosition, null, out lp))
            {
                Rect cr = canvasRt.rect;
                float w = 250f, h = tipBg.rectTransform.sizeDelta.y;
                float x = Mathf.Min(lp.x + 18f, cr.xMax - w - 8f);
                float y = Mathf.Max(lp.y - 18f, cr.yMin + h + 8f);
                tipBg.rectTransform.anchoredPosition = new Vector2(x, y);
            }
        }

        // ---------- 錢進出時的飄字 ----------
        void UpdateFx()
        {
            for (int i = fxItems.Count - 1; i >= 0; i--)
            {
                var fx = fxItems[i];
                float age = Time.unscaledTime - fx.t0;
                if (fx.t == null || age > 1.8f)
                {
                    if (fx.t != null) Destroy(fx.t.gameObject);
                    fxItems.RemoveAt(i);
                    continue;
                }
                Vector2 sp;
                if (!gc.board.TokenTop(fx.seat, out sp)) { fx.t.enabled = false; continue; }
                fx.t.enabled = true;
                Vector2 screen = new Vector2(sp.x, Screen.height - sp.y);   // TokenTop 以左上為原點，轉回螢幕座標
                Vector2 lp;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screen, null, out lp))
                    fx.t.rectTransform.anchoredPosition = lp + Vector2.up * (age * 45f + 10f);
                float a = age < 1.2f ? 1f : 1f - (age - 1.2f) / 0.6f;
                var c = fx.t.color; c.a = a; fx.t.color = c;
            }
        }
    }
}
