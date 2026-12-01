using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dafuwon
{
    public enum BtnStyle { Normal, Primary, Danger, Selected }

    // 用程式碼蓋 uGUI 的小工具：圓角面板、文字、按鈕、輸入框、捲動區、版面（垂直／水平排列）。
    // 不需要 Prefab，也不需要在編輯器裡擺任何東西。
    public static class UK
    {
        public static readonly Color Accent = new Color(1f, 0.62f, 0.10f);
        public static readonly Color Good = new Color(0.36f, 0.86f, 0.56f);
        public static readonly Color Bad = new Color(1f, 0.42f, 0.42f);
        public static readonly Color Dim = new Color(0.72f, 0.78f, 0.86f);
        public static readonly Color Up = new Color(0.95f, 0.38f, 0.38f);     // 漲＝紅（和網頁版一致）
        public static readonly Color Down = new Color(0.30f, 0.80f, 0.55f);   // 跌＝綠
        public static readonly Color Ink = new Color(0.10f, 0.10f, 0.14f);
        public static readonly Color Gold = new Color(1f, 0.82f, 0.45f);

        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        public static Font F { get { return MapRepo.CjkFont; } }

        public static string Hex(Color c) { return ColorUtility.ToHtmlStringRGB(c); }

        // ---------- 圓角 9-slice 貼圖 ----------
        public static Sprite Round(Color fill, Color edge, float edgeW, int rad)
        {
            string key = ColorUtility.ToHtmlStringRGBA(fill) + ColorUtility.ToHtmlStringRGBA(edge) + edgeW.ToString("0.0") + "_" + rad;
            Sprite sp;
            if (cache.TryGetValue(key, out sp) && sp != null) return sp;
            int size = rad * 2 + 4;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.hideFlags = HideFlags.HideAndDontSave;
            var px = new Color[size * size];
            float half = size / 2f, bx = half - rad;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - half) - bx, qy = Mathf.Abs(y + 0.5f - half) - bx;
                    float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                    float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
                    float sd = outside + inside - rad;
                    float cover = Mathf.Clamp01(0.5f - sd);
                    Color c = fill;
                    if (edgeW > 0f) c = Color.Lerp(fill, edge, Mathf.Clamp01(sd + edgeW + 0.5f));
                    c.a *= cover;
                    px[y * size + x] = c;
                }
            t.SetPixels(px);
            t.Apply();
            float b = rad + 1;
            sp = Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            cache[key] = sp;
            return sp;
        }

        // ---------- 基本物件 ----------
        public static RectTransform New(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY); rt.offsetMax = new Vector2(-padX, -padY);
        }

        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        // 左上角為原點的絕對座標（x 向右、y 向下）
        public static void Abs(RectTransform rt, float x, float y, float w, float h)
        {
            Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h));
        }

        public static Image Img(Transform p, Sprite sp, Color c, bool raycast = false)
        {
            var rt = New("Img", p);
            var im = rt.gameObject.AddComponent<Image>();
            if (sp != null) { im.sprite = sp; im.type = Image.Type.Sliced; }
            im.color = c; im.raycastTarget = raycast;
            return im;
        }

        public static Text Txt(Transform p, string s, int size, Color c, TextAnchor a = TextAnchor.UpperLeft, FontStyle st = FontStyle.Normal)
        {
            var rt = New("Text", p);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = F; t.fontSize = size; t.color = c; t.alignment = a; t.fontStyle = FontStyle.Bold; t.text = s;   // 全部文字一律粗體（st 參數保留給舊呼叫，不再使用）
            t.supportRichText = true; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // ---------- 版面 ----------
        public static RectTransform Col(Transform p, float spacing = 4f, int pad = 0)
        {
            var rt = New("Col", p);
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(pad, pad, pad, pad);
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.childAlignment = TextAnchor.UpperLeft;
            return rt;
        }

        public static RectTransform Row(Transform p, float spacing = 6f, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = New("Row", p);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childControlWidth = true; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            h.childAlignment = align;
            return rt;
        }

        public static LayoutElement LE(Component c, float minW = -1f, float minH = -1f, float prefW = -1f, float prefH = -1f, float flexW = -1f, float flexH = -1f)
        {
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            if (minW >= 0) le.minWidth = minW;
            if (minH >= 0) le.minHeight = minH;
            if (prefW >= 0) le.preferredWidth = prefW;
            if (prefH >= 0) le.preferredHeight = prefH;
            if (flexW >= 0) le.flexibleWidth = flexW;
            if (flexH >= 0) le.flexibleHeight = flexH;
            return le;
        }

        public static void Fit(RectTransform rt)
        {
            var f = rt.gameObject.AddComponent<ContentSizeFitter>();
            f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            f.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        public static RectTransform Space(Transform p, float h)
        {
            var rt = New("Space", p);
            LE(rt, 0, h, 0, h, 0, 0);
            return rt;
        }

        public static RectTransform Flex(Transform p)
        {
            var rt = New("Flex", p);
            LE(rt, 0, 0, 0, 0, 1, 1);
            return rt;
        }

        // 放在 Row／Col 裡的文字（自動撐高）
        public static Text Label(Transform p, string s, int size = 16, Color? color = null, FontStyle st = FontStyle.Normal, TextAnchor a = TextAnchor.UpperLeft)
        {
            return Txt(p, s, size, color ?? Color.white, a, st);
        }

        // ---------- 按鈕 ----------
        public static Button Btn(Transform p, string label, BtnStyle style, Action click, float h = 36f, float w = -1f, int fs = 16)
        {
            Sprite sp; Color tc = Color.white; bool bold = false;
            switch (style)
            {
                case BtnStyle.Primary:
                    sp = Round(Accent, new Color(1f, 0.9f, 0.6f, 0.6f), 1f, 10); tc = new Color(0.12f, 0.08f, 0.02f); bold = true; break;
                case BtnStyle.Danger:
                    sp = Round(new Color(0.62f, 0.20f, 0.22f), new Color(1f, 0.6f, 0.6f, 0.4f), 1f, 10); break;
                case BtnStyle.Selected:
                    sp = Round(new Color(0.24f, 0.32f, 0.46f), Accent, 2f, 10); bold = true; break;
                default:
                    sp = Round(new Color(0.20f, 0.25f, 0.34f), new Color(1f, 1f, 1f, 0.12f), 1f, 10); break;
            }
            var rt = New("Btn", p);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp; img.type = Image.Type.Sliced; img.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.normalColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.68f, 0.68f, 0.68f, 1f);
            cb.selectedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.55f);
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var t = Txt(rt, label, fs, tc, TextAnchor.MiddleCenter, bold ? FontStyle.Bold : FontStyle.Normal);
            Stretch(t.rectTransform, 8f, 2f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (click != null)
                b.onClick.AddListener(() =>
                {
                    if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);   // 避免按完之後 Enter／空白鍵又觸發一次
                    try { click(); }
                    catch (Exception e) { Debug.LogException(e); }   // 按鈕動作出錯只記在 Console，不要讓它卡住 EventSystem
                });
            var le = LE(rt, 0, h, 0, h, -1, 0);
            if (w > 0) { le.minWidth = w; le.preferredWidth = w; le.flexibleWidth = 0; } else le.flexibleWidth = 1;
            return b;
        }

        // ---------- 輸入框 ----------
        public static InputField Input(Transform p, string value, int maxLen, Action<string> onChange, float h = 34f, float w = -1f, bool numeric = false)
        {
            var rt = New("Input", p);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Round(new Color(0.03f, 0.04f, 0.07f, 0.95f), new Color(1f, 1f, 1f, 0.2f), 1f, 8);
            img.type = Image.Type.Sliced;
            var f = rt.gameObject.AddComponent<InputField>();
            var t = Txt(rt, "", 16, Color.white, TextAnchor.MiddleLeft);
            Stretch(t.rectTransform, 10f, 2f);
            t.supportRichText = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            f.textComponent = t; f.targetGraphic = img;
            f.characterLimit = maxLen;
            f.contentType = numeric ? InputField.ContentType.IntegerNumber : InputField.ContentType.Standard;
            f.text = value ?? "";
            if (onChange != null) f.onValueChanged.AddListener(v => onChange(v));
            if (WebBridge.IsWeb && !numeric) rt.gameObject.AddComponent<WebPromptHook>().field = f;
            var le = LE(rt, 0, h, 0, h, -1, 0);
            if (w > 0) { le.minWidth = w; le.preferredWidth = w; le.flexibleWidth = 0; } else le.flexibleWidth = 1;
            return f;
        }

        // ---------- 捲動區 ----------
        public static RectTransform Scroll(Transform p, float h, out ScrollRect sr)
        {
            var rt = New("Scroll", p);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = new Color(1f, 1f, 1f, 0.03f);
            sr = rt.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false; sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;
            LE(rt, 0, h, 0, h, 1, 0);
            var vp = New("Viewport", rt);
            Stretch(vp);
            vp.gameObject.AddComponent<RectMask2D>();
            var content = New("Content", vp);
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero; content.offsetMax = Vector2.zero;
            var v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 4f; v.padding = new RectOffset(4, 4, 4, 4);
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            Fit(content);
            sr.viewport = vp; sr.content = content;
            return content;
        }
    }

    // 圖表用：把一堆矩形和粗線畫成一個網格（座標以左上角為原點、向下為正）
    [RequireComponent(typeof(CanvasRenderer))]   // Image／Text 自己有這行；自訂的 Graphic 要自己加，否則沒有 CanvasRenderer，捲動區裁切時會報錯
    public class ChartGraphic : MaskableGraphic
    {
        struct Q { public Vector2 a, b, c, d; public Color col; }
        readonly List<Q> quads = new List<Q>();

        public void Clear() { quads.Clear(); SetVerticesDirty(); }

        public void AddRect(float x, float y, float w, float h, Color col)
        {
            quads.Add(new Q { a = new Vector2(x, y), b = new Vector2(x + w, y), c = new Vector2(x + w, y + h), d = new Vector2(x, y + h), col = col });
            SetVerticesDirty();
        }

        // 任意四邊形（小地圖的菱形用）；四點請依順時針給
        public void AddQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
        {
            quads.Add(new Q { a = a, b = b, c = c, d = d, col = col });
            SetVerticesDirty();
        }

        public void AddLine(Vector2 p0, Vector2 p1, Color col, float w)
        {
            Vector2 d = p1 - p0;
            if (d.sqrMagnitude < 0.0001f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
            quads.Add(new Q { a = p0 + n, b = p1 + n, c = p1 - n, d = p0 - n, col = col });
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            int i = 0;
            foreach (var q in quads)
            {
                Color32 c = q.col;
                vh.AddVert(new Vector3(r.xMin + q.a.x, r.yMax - q.a.y, 0f), c, Vector2.zero);
                vh.AddVert(new Vector3(r.xMin + q.b.x, r.yMax - q.b.y, 0f), c, Vector2.zero);
                vh.AddVert(new Vector3(r.xMin + q.c.x, r.yMax - q.c.y, 0f), c, Vector2.zero);
                vh.AddVert(new Vector3(r.xMin + q.d.x, r.yMax - q.d.y, 0f), c, Vector2.zero);
                vh.AddTriangle(i, i + 1, i + 2);
                vh.AddTriangle(i, i + 2, i + 3);
                i += 4;
            }
        }
    }

    // 網頁版：Unity 的輸入框不支援中文輸入法，所以點到文字輸入框時改用瀏覽器內建的輸入視窗
    public class WebPromptHook : MonoBehaviour, UnityEngine.EventSystems.ISelectHandler
    {
        public InputField field;
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (field == null) return;
            string r = WebBridge.WebPrompt("請輸入（可使用中文輸入法）", field.text);
            if (r != null)
            {
                if (field.characterLimit > 0 && r.Length > field.characterLimit) r = r.Substring(0, field.characterLimit);
                field.text = r;
            }
            if (UnityEngine.EventSystems.EventSystem.current != null) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
#endif
        }
    }
}
