using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    /// <summary>
    /// Shared procedural high-DPI SDF rounded-corner UI textures, 9-slice sprites,
    /// and cross-platform Windows + Android (Quest 3 / PICO) CJK font resolver.
    /// Generated once and cached (zero per-frame allocations).
    /// </summary>
    public static class StorybookUiSkin
    {
        private static readonly Dictionary<int, Font> _cachedFonts = new Dictionary<int, Font>();

        public static Font GetCjkUiFont(int size)
        {
            int clamped = Mathf.Clamp(size, 10, 64);
            if (_cachedFonts.TryGetValue(clamped, out Font existing) && existing != null) return existing;

            var candidates = new List<string>
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                "Noto Sans CJK SC",
                "Noto Sans SC",
                "Noto Sans CJK",
                "NotoSansCJK-Regular",
                "Source Han Sans CN",
                "Droid Sans Fallback",
                "MiSans",
                "Roboto"
#else
                "Microsoft YaHei",
                "SimHei",
                "Microsoft JhengHei",
                "Noto Sans CJK SC",
                "Noto Sans SC",
                "Noto Sans CJK",
                "Droid Sans Fallback",
                "Roboto",
                "Arial"
#endif
            };
            try
            {
                string[] osFonts = Font.GetOSInstalledFontNames();
                if (osFonts != null)
                {
                    for (int i = 0; i < osFonts.Length; i++)
                    {
                        string fn = osFonts[i];
                        if (string.IsNullOrEmpty(fn)) continue;
                        string lo = fn.ToLowerInvariant();
                        if ((lo.Contains("cjk") || lo.Contains("hans") || lo.Contains("noto") ||
                             lo.Contains("droid") || lo.Contains("yahei") || lo.Contains("simhei") ||
                             lo.Contains("pingfang") || lo.Contains("sourcehan") || lo.Contains("fallback")) &&
                            !candidates.Contains(fn))
                        {
                            candidates.Add(fn);
                        }
                    }
                }
            }
            catch { }

            Font font = null;
            try
            {
                font = Font.CreateDynamicFontFromOSFont(candidates.ToArray(), clamped);
            }
            catch { }
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            _cachedFonts[clamped] = font;
            return font;
        }
        private static Sprite _panelSprite;
        private static Sprite _pillSprite;
        private static Sprite _pillGoldSprite;
        private static Sprite _bubbleSprite;
        private static Sprite _bubbleTailSprite;
        private static Material _uiOverlayMaterial;
        private static Material _uiCrispOverlayMaterial;
        private static Material _uiTextOverlayMaterial;
        private static Texture2D _panelTex;
        private static Texture2D _pillTex;
        private static Texture2D _pillGoldTex;
        private static Texture2D _bubbleTex;
        private static Texture2D _bubbleTailTex;
        private static Texture2D _btnNormalTex;
        private static Texture2D _btnHoverTex;
        private static Texture2D _btnActiveTex;
        private static Texture2D _drawerTabTex;
        private static Texture2D _drawerBgTex;

        public static Sprite PanelSprite
        {
            get
            {
                EnsureGenerated();
                return _panelSprite;
            }
        }

        public static Sprite PillSprite
        {
            get
            {
                EnsureGenerated();
                return _pillSprite;
            }
        }

        public static Sprite PillGoldSprite
        {
            get
            {
                EnsureGenerated();
                return _pillGoldSprite;
            }
        }

        public static Sprite BubbleSprite
        {
            get
            {
                EnsureGenerated();
                return _bubbleSprite;
            }
        }

        public static Sprite BubbleTailSprite
        {
            get
            {
                EnsureGenerated();
                return _bubbleTailSprite;
            }
        }

        public static Material UiOverlayMaterial
        {
            get
            {
                EnsureGenerated();
                return _uiOverlayMaterial;
            }
        }

        public static Material UiCrispOverlayMaterial
        {
            get
            {
                EnsureGenerated();
                return _uiCrispOverlayMaterial;
            }
        }

        public static Material UiTextOverlayMaterial
        {
            get
            {
                EnsureGenerated();
                return _uiTextOverlayMaterial;
            }
        }

        public static Texture2D BtnNormalTex { get { EnsureGenerated(); return _btnNormalTex; } }
        public static Texture2D BtnHoverTex { get { EnsureGenerated(); return _btnHoverTex; } }
        public static Texture2D BtnActiveTex { get { EnsureGenerated(); return _btnActiveTex; } }
        public static Texture2D DrawerTabTex { get { EnsureGenerated(); return _drawerTabTex; } }
        public static Texture2D DrawerBgTex { get { EnsureGenerated(); return _drawerBgTex; } }

        private static void EnsureGenerated()
        {
            if (_panelSprite != null && _btnNormalTex != null) return;

            // 1. Borderless translucent frosted-glass main subtitle/panel (Item 2: borderWidth=0, rich frosted glass alpha 0.62..0.72)
            _panelTex = BuildRoundedPanelTexture(
                128, 128, radius: 28f, pad: 10f, borderWidth: 0f,
                topFill: new Color(0.12f, 0.145f, 0.23f, 0.62f),
                botFill: new Color(0.068f, 0.082f, 0.145f, 0.72f),
                borderCol: Color.clear,
                shadowAlpha: 0.28f);
            _panelSprite = Sprite.Create(_panelTex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(42, 42, 42, 42));

            // 2. Borderless frosted translucent pill badge
            _pillTex = BuildRoundedPanelTexture(
                64, 64, radius: 22f, pad: 6f, borderWidth: 0f,
                topFill: new Color(0.18f, 0.205f, 0.30f, 0.58f),
                botFill: new Color(0.11f, 0.13f, 0.21f, 0.68f),
                borderCol: Color.clear,
                shadowAlpha: 0.14f);
            _pillSprite = Sprite.Create(_pillTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(26, 26, 26, 26));

            // 3. Soft translucent warm-mist highlight pill (borderless)
            _pillGoldTex = BuildRoundedPanelTexture(
                64, 64, radius: 22f, pad: 6f, borderWidth: 0f,
                topFill: new Color(0.46f, 0.37f, 0.24f, 0.64f),
                botFill: new Color(0.32f, 0.25f, 0.16f, 0.72f),
                borderCol: Color.clear,
                shadowAlpha: 0.16f);
            _pillGoldSprite = Sprite.Create(_pillGoldTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(26, 26, 26, 26));

            // 4. Borderless frosted glass buttons & drawer textures
            _btnNormalTex = BuildRoundedPanelTexture(
                64, 48, radius: 14f, pad: 4f, borderWidth: 0f,
                topFill: new Color(0.13f, 0.145f, 0.21f, 0.52f),
                botFill: new Color(0.085f, 0.098f, 0.15f, 0.60f),
                borderCol: Color.clear,
                shadowAlpha: 0.14f);

            _btnHoverTex = BuildRoundedPanelTexture(
                64, 48, radius: 14f, pad: 4f, borderWidth: 0f,
                topFill: new Color(0.26f, 0.23f, 0.32f, 0.68f),
                botFill: new Color(0.18f, 0.16f, 0.24f, 0.74f),
                borderCol: Color.clear,
                shadowAlpha: 0.18f);

            _btnActiveTex = BuildRoundedPanelTexture(
                64, 48, radius: 14f, pad: 4f, borderWidth: 0f,
                topFill: new Color(0.48f, 0.36f, 0.20f, 0.74f),
                botFill: new Color(0.34f, 0.25f, 0.14f, 0.80f),
                borderCol: Color.clear,
                shadowAlpha: 0.20f);

            _drawerTabTex = BuildRoundedPanelTexture(
                48, 96, radius: 16f, pad: 4f, borderWidth: 0f,
                topFill: new Color(0.14f, 0.155f, 0.22f, 0.56f),
                botFill: new Color(0.09f, 0.105f, 0.16f, 0.64f),
                borderCol: Color.clear,
                shadowAlpha: 0.18f);

            _drawerBgTex = BuildRoundedPanelTexture(
                128, 128, radius: 22f, pad: 8f, borderWidth: 0f,
                topFill: new Color(0.10f, 0.115f, 0.175f, 0.50f),
                botFill: new Color(0.062f, 0.074f, 0.118f, 0.60f),
                borderCol: Color.clear,
                shadowAlpha: 0.24f);

            // 5. Borderless translucent frosted-glass dialogue bubble (Item 2: borderWidth=0, rich frosted glass alpha 0.62..0.72)
            _bubbleTex = BuildRoundedPanelTexture(
                128, 128, radius: 28f, pad: 10f, borderWidth: 0f,
                topFill: new Color(0.135f, 0.16f, 0.25f, 0.64f),
                botFill: new Color(0.075f, 0.092f, 0.16f, 0.74f),
                borderCol: Color.clear,
                shadowAlpha: 0.28f);
            _bubbleSprite = Sprite.Create(_bubbleTex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(42, 42, 42, 42));

            _bubbleTailTex = BuildBubbleTailTexture(
                48, 28,
                fillCol: new Color(0.085f, 0.098f, 0.148f, 0.50f),
                borderCol: Color.clear);
            _bubbleTailSprite = Sprite.Create(_bubbleTailTex, new Rect(0, 0, 48, 28), new Vector2(0.5f, 1.0f), 100f);

            Shader ov = Shader.Find("WeatherTown/URP/WorldUiOverlay");
            if (ov != null)
            {
                _uiOverlayMaterial = new Material(ov) { name = "Storybook_WorldUiOverlay_Mat" };
                _uiCrispOverlayMaterial = new Material(ov) { name = "Storybook_WorldUiCrispOverlay_Mat" };
                _uiCrispOverlayMaterial.SetFloat("_FrostStrength", 0f);
            }
            Shader ovTxt = Shader.Find("WeatherTown/URP/WorldUiTextOverlay");
            if (ovTxt != null)
            {
                _uiTextOverlayMaterial = new Material(ovTxt) { name = "Storybook_WorldUiTextOverlay_Mat" };
            }
        }

        private static Texture2D BuildBubbleTailTexture(int w, int h, Color fillCol, Color borderCol)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[w * h];
            float cx = w * 0.5f;
            for (int y = 0; y < h; y++)
            {
                // y=h-1 is top (wide), y=0 is bottom tip
                float t = (float)y / Mathf.Max(1, h - 1);
                float halfW = Mathf.Lerp(1.5f, w * 0.42f, t);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) - cx);
                    float dist = dx - halfW;
                    Color c = Color.clear;
                    if (dist <= 1.0f && y >= 2)
                    {
                        float a = Mathf.Clamp01(1.0f - dist);
                        float edge = Mathf.Clamp01(1f - Mathf.Abs(dist + 1.2f) / 1.8f);
                        // Don't draw gold border on top edge so it merges seamlessly into bubble body
                        if (y >= h - 3) edge = 0f;
                        c = Color.Lerp(fillCol, borderCol, edge);
                        c.a *= a;
                    }
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildRoundedPanelTexture(
            int w, int h, float radius, float pad, float borderWidth,
            Color topFill, Color botFill, Color borderCol, float shadowAlpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[w * h];
            float hw = (w * 0.5f) - pad;
            float hh = (h * 0.5f) - pad;
            float r = Mathf.Min(radius, Mathf.Min(hw, hh) - 1f);

            for (int y = 0; y < h; y++)
            {
                float v = (float)y / Mathf.Max(1, h - 1);
                Color fill = Color.Lerp(botFill, topFill, v);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) - w * 0.5f) - (hw - r);
                    float dy = Mathf.Abs((y + 0.5f) - h * 0.5f) - (hh - r);
                    float outDist = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
                    float inDist = Mathf.Min(Mathf.Max(dx, dy), 0f);
                    float sdf = outDist + inDist - r; // <= 0 inside, > 0 outside

                    Color c;
                    if (sdf <= 0.75f)
                    {
                        float insideAlpha = Mathf.Clamp01(0.75f - sdf);
                        float borderMask = Mathf.Clamp01(1f - Mathf.Abs(sdf + borderWidth * 0.5f) / Mathf.Max(0.7f, borderWidth * 0.65f));
                        c = Color.Lerp(fill, borderCol, borderMask * borderCol.a);
                        c.a = Mathf.Lerp(fill.a, Mathf.Max(fill.a, borderCol.a), borderMask) * insideAlpha;
                    }
                    else
                    {
                        float sh = Mathf.Exp(-sdf * 0.38f) * shadowAlpha;
                        c = new Color(0f, 0f, 0f, sh);
                    }
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return tex;
        }
    }
}
