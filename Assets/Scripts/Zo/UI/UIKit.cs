using System;
using UnityEngine;
using UnityEngine.UI;

namespace BigFish
{
    /// <summary>Theme + widget factory. All UI in this project is built in code.</summary>
    public static class UIKit
    {
        // Warm palette lifted from the title art: walnut wood, parchment, sunset gold.
        public static readonly Color Panel   = new Color(0.150f, 0.095f, 0.062f, 0.92f);
        public static readonly Color PanelLo = new Color(0.190f, 0.122f, 0.080f, 0.94f);
        public static readonly Color Card    = new Color(0.255f, 0.170f, 0.110f, 0.92f);
        public static readonly Color Accent  = new Color(0.960f, 0.580f, 0.260f, 1f);   // sunset orange
        public static readonly Color Ink     = new Color(0.980f, 0.935f, 0.840f, 1f);   // parchment
        public static readonly Color Muted   = new Color(0.800f, 0.690f, 0.550f, 1f);   // weathered tan
        public static readonly Color Gold    = new Color(1.000f, 0.800f, 0.330f, 1f);
        public static readonly Color Good    = new Color(0.580f, 0.830f, 0.400f, 1f);
        public static readonly Color Bad     = new Color(0.930f, 0.400f, 0.300f, 1f);
        public static readonly Color Warn    = new Color(1.000f, 0.690f, 0.300f, 1f);
        public static readonly Color Sea     = new Color(0.360f, 0.760f, 0.800f, 1f);   // the harbour water
        public static readonly Color Faint   = new Color(0.660f, 0.560f, 0.440f, 1f);
        public static readonly Color Track   = new Color(0.060f, 0.035f, 0.020f, 0.62f);
        public static readonly Color Dim     = new Color(0.070f, 0.040f, 0.020f, 0.60f);
        public static readonly Color Rim     = new Color(0.640f, 0.450f, 0.270f, 0.85f);  // light wood edge

        // button tints
        public static readonly Color BtnWood = new Color(0.460f, 0.300f, 0.180f, 0.97f);
        public static readonly Color BtnGo   = new Color(0.320f, 0.500f, 0.220f, 0.98f);
        public static readonly Color BtnStop = new Color(0.560f, 0.230f, 0.160f, 0.98f);
        public static readonly Color TabOff  = new Color(0.270f, 0.175f, 0.110f, 0.95f);
        public static readonly Color TabOn   = new Color(0.780f, 0.480f, 0.220f, 1f);
        public static readonly Color TabLock = new Color(0.150f, 0.100f, 0.065f, 0.90f);

        private static Font _font;
        public static Font TheFont
        {
            get
            {
                if (_font != null) return _font;
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Helvetica", 16);
                return _font;
            }
        }

        private static Sprite _white;
        public static Sprite White
        {
            get
            {
                if (_white != null) return _white;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var px = new Color32[16];
                for (int i = 0; i < 16; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px); tex.Apply();
                tex.wrapMode = TextureWrapMode.Clamp;
                _white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                return _white;
            }
        }

        // ---- rounded shapes, generated once and 9-sliced ----

        const int   RoundTex    = 64;
        const float RoundRadius = 24f;   // corner radius in sprite pixels; Round() rescales it
        const float RingWidth   = 4f;

        private static Sprite _round, _ring;
        public static Sprite RoundSprite => _round != null ? _round : (_round = MakeRounded(0f));
        public static Sprite RingSprite  => _ring  != null ? _ring  : (_ring  = MakeRounded(RingWidth));

        /// <summary>Anti-aliased rounded rect (ring > 0 cuts out the middle, leaving a border).</summary>
        static Sprite MakeRounded(float ring)
        {
            int n = RoundTex;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[n * n];
            float half = n * 0.5f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // signed distance to a rounded box filling the texture
                float qx = Mathf.Abs(x + 0.5f - half) - (half - RoundRadius);
                float qy = Mathf.Abs(y + 0.5f - half) - (half - RoundRadius);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - RoundRadius;
                float a = Mathf.Clamp01(0.5f - d);
                if (ring > 0f) a *= Mathf.Clamp01(d + ring + 0.5f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply();
            float b = RoundRadius + 1f;
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0,
                                 SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>Turns an Image into a rounded rect with the given on-screen corner radius.</summary>
        public static Image Round(Image img, float radius = 10f)
        {
            img.sprite = RoundSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = RoundRadius / Mathf.Max(1f, radius);
            return img;
        }

        /// <summary>Soft drop shadow under a graphic (copies its mesh, offset down).</summary>
        public static void DropShadow(Graphic g, float dist = 4f, float alpha = 0.45f)
        {
            var sh = g.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, alpha);
            sh.effectDistance = new Vector2(0f, -dist);
        }

        /// <summary>Decorative child: never takes part in layout or raycasts.</summary>
        static Image Decor(Transform parent, string name, Sprite sprite, Color color, float radius)
        {
            var img = Box(parent, name, color);
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = RoundRadius / Mathf.Max(1f, radius);
            img.raycastTarget = false;
            img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(img.rectTransform);
            return img;
        }

        public static Canvas CreateCanvas(string name, int sortOrder)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image Box(Transform parent, string name, Color color)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = White;
            img.color = color;
            img.type = Image.Type.Simple;
            return img;
        }

        /// <summary>Rounded wooden panel with a light rim and a short accent strip along the top,
        /// the look used everywhere.</summary>
        public static RectTransform PanelBox(Transform parent, string name, Color? bg = null, Color? accent = null)
        {
            var img = Round(Box(parent, name, bg ?? Panel), 12f);
            DropShadow(img, 5f, 0.40f);
            var acc = accent ?? Accent;
            Decor(img.transform, "Rim", RingSprite, Color.Lerp(Rim, acc, 0.30f), 12f);

            var strip = Decor(img.transform, "Accent", RoundSprite, acc, 2f);
            Anchor(strip.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -5f), new Vector2(-14f, -2f));
            return img.rectTransform;
        }

        public static Text Label(Transform parent, string name, string text, int size, Color color,
                                 TextAnchor anchor = TextAnchor.UpperLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = TheFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            // big bold text gets a shadow so it reads against the wood and the sea
            if (style == FontStyle.Bold && size >= 17)
            {
                var sh = rt.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0.05f, 0.02f, 0f, 0.65f);
                sh.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return t;
        }

        public static Text Wrapped(Transform parent, string name, string text, int size, Color color)
        {
            var t = Label(parent, name, text, size, color);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public static Button Btn(Transform parent, string name, string label, Action onClick,
                                 Color? tint = null, int fontSize = 16)
        {
            var img = Round(Box(parent, name, tint ?? BtnWood), 8f);
            DropShadow(img, 3f, 0.45f);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            // light sheen on the top half, dark rim all round: reads as a raised plank
            var sheen = Decor(img.transform, "Sheen", RoundSprite, new Color(1f, 0.92f, 0.75f, 0.13f), 8f);
            Anchor(sheen.rectTransform, new Vector2(0f, 0.5f), Vector2.one, new Vector2(2f, 0f), new Vector2(-2f, -2f));
            Decor(img.transform, "Rim", RingSprite, new Color(0.08f, 0.04f, 0.02f, 0.55f), 8f);

            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.22f, 1.16f, 1.05f, 1f);
            colors.pressedColor = new Color(0.78f, 0.74f, 0.70f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.50f, 0.46f, 0.42f, 0.6f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;

            var t = Label(img.transform, "Label", label, fontSize, Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            Stretch(t.rectTransform, 8f, 0f);
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        public static void SetButtonLabel(Button b, string s)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = s;
        }

        /// <summary>Rounded track + fill pair. Returns the fill image; drive it with FillAmount.</summary>
        public static Image Bar(Transform parent, string name, Color bg, Color fill, out RectTransform root)
        {
            var b = Round(Box(parent, name, bg), 5f);
            root = b.rectTransform;
            // the rounded track clips a plain filled bar, so the fill keeps round ends too
            var clip = Round(Box(b.transform, "Clip", Color.white), 4f);
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            Anchor(clip.rectTransform, Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            var f = Box(clip.transform, "Fill", fill);
            Stretch(f.rectTransform);
            f.type = Image.Type.Filled;
            f.fillMethod = Image.FillMethod.Horizontal;
            f.fillOrigin = 0;
            f.fillAmount = 1f;
            return f;
        }

        // ---- layout helpers ----

        public static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        }

        public static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        /// <summary>Places a rect using top-left coordinates, which is how the HUD is laid out.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static VerticalLayoutGroup VList(Transform parent, string name, float spacing, RectOffset pad = null)
        {
            var rt = Rect(parent, name);
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = pad ?? new RectOffset(0, 0, 0, 0);
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            v.childControlHeight = true;
            v.childControlWidth = true;
            return v;
        }

        public static HorizontalLayoutGroup HList(Transform parent, string name, float spacing, RectOffset pad = null)
        {
            var rt = Rect(parent, name);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = pad ?? new RectOffset(0, 0, 0, 0);
            h.childForceExpandHeight = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childControlWidth = true;
            return h;
        }

        public static LayoutElement Size(GameObject go, float w = -1f, float h = -1f)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (w >= 0f) { le.preferredWidth = w; le.minWidth = w; }
            if (h >= 0f) { le.preferredHeight = h; le.minHeight = h; }
            return le;
        }

        /// <summary>Scrollable column. Returns the content transform to parent rows into.</summary>
        public static RectTransform ScrollColumn(Transform parent, string name, float spacing = 8f)
        {
            var viewport = Box(parent, name, new Color(0, 0, 0, 0));
            viewport.gameObject.AddComponent<RectMask2D>();

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 34f;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var content = Rect(viewport.transform, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);

            var v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.childForceExpandHeight = false;
            v.childForceExpandWidth = true;
            v.childControlHeight = true;
            v.childControlWidth = true;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport.rectTransform;
            scroll.content = content;
            return content;
        }

        public static string Money(int v) => (v < 0 ? "-$" : "$") + Mathf.Abs(v).ToString("n0");

        public static Color TrendColor(float pct) => pct > 1.5f ? Good : pct < -1.5f ? Bad : Muted;
        public static string TrendArrow(float pct) => pct > 1.5f ? "▲" : pct < -1.5f ? "▼" : "▬";
    }

    /// <summary>Draws a tiny line chart into an Image's mesh - used for the 7-day price history.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class Sparkline : MaskableGraphic
    {
        public float[] Values = new float[0];
        public Color LineColor = UIKit.Accent;
        public float Thickness = 2f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Values == null || Values.Length < 2) return;

            var r = GetPixelAdjustedRect();
            float min = float.MaxValue, max = float.MinValue;
            foreach (var v in Values) { if (v < min) min = v; if (v > max) max = v; }
            if (Mathf.Approximately(max, min)) { max = min + 1f; }

            Vector2 Pt(int i)
            {
                float x = r.xMin + r.width * (i / (float)(Values.Length - 1));
                float y = r.yMin + r.height * Mathf.InverseLerp(min, max, Values[i]) * 0.86f + r.height * 0.07f;
                return new Vector2(x, y);
            }

            for (int i = 0; i < Values.Length - 1; i++)
            {
                Vector2 a = Pt(i), b = Pt(i + 1);
                Vector2 n = Vector2.Perpendicular((b - a).normalized) * (Thickness * 0.5f);
                int idx = vh.currentVertCount;
                vh.AddVert(a - n, LineColor, Vector2.zero);
                vh.AddVert(a + n, LineColor, Vector2.zero);
                vh.AddVert(b + n, LineColor, Vector2.zero);
                vh.AddVert(b - n, LineColor, Vector2.zero);
                vh.AddTriangle(idx, idx + 1, idx + 2);
                vh.AddTriangle(idx, idx + 2, idx + 3);
            }
        }

        public void SetValues(System.Collections.Generic.IReadOnlyList<float> v)
        {
            Values = new float[v.Count];
            for (int i = 0; i < v.Count; i++) Values[i] = v[i];
            SetVerticesDirty();
        }
    }
}
