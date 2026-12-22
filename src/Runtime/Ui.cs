using UnityEngine;

namespace DeSwitcher.Runtime
{
    internal static class Ui
    {
        public static readonly Color Bg = Hex(0x22211E);
        public static readonly Color Surface = Hex(0x2A2926);
        public static readonly Color Border = Hex(0x3D3B37);
        public static readonly Color Text = Hex(0xECE9E1);
        public static readonly Color Dim = Hex(0xAAA79E);
        public static readonly Color Muted = Hex(0x75736B);
        public static readonly Color Amber = Hex(0xF1B84B);
        public static readonly Color AmberHover = Hex(0xF6C56A);
        public static readonly Color Ok = Hex(0x6FCF8E);
        public static readonly Color Danger = Hex(0xE8796D);
        public static readonly Color Trusted = Hex(0x8AB4F8);

        private static bool ready;
        public static GUIStyle Panel, Primary, Secondary, Title, Body, Small, Mono, Pill, ScrollBar, ScrollThumb;

        public static void Ensure()
        {
            if (ready)
                return;
            ready = true;
            Panel = new GUIStyle { normal = { background = Rounded(Bg, Hex(0x34322E), 14) }, border = new RectOffset(14, 14, 14, 14), padding = new RectOffset(26, 26, 22, 22) };
            Primary = Button(Amber, AmberHover, Amber, Hex(0x1B1A18));
            Secondary = Button(Surface, Surface, Muted, Text);
            Title = Label(18, Text, FontStyle.Bold);
            Body = Label(13, Text, FontStyle.Normal);
            Body.wordWrap = true;
            Small = Label(11, Dim, FontStyle.Normal);
            Mono = Label(12, Muted, FontStyle.Normal);
            ScrollBar = new GUIStyle { normal = { background = Rounded(Surface, Surface, 3) }, border = new RectOffset(3, 3, 3, 3), fixedWidth = 6, margin = new RectOffset(8, 0, 0, 0) };
            ScrollThumb = new GUIStyle { normal = { background = Rounded(Muted, Muted, 3) }, hover = { background = Rounded(Dim, Dim, 3) }, active = { background = Rounded(Dim, Dim, 3) }, border = new RectOffset(3, 3, 3, 3), fixedWidth = 6 };
            Pill = new GUIStyle { normal = { background = Rounded(new Color(0.106f, 0.102f, 0.094f, 0.92f), Hex(0x3D3B37), 10), textColor = Text },
                hover = { background = Rounded(new Color(0.106f, 0.102f, 0.094f, 0.96f), Muted, 10), textColor = Text },
                border = new RectOffset(10, 10, 10, 10), padding = new RectOffset(30, 14, 7, 7), fontSize = 12, alignment = TextAnchor.MiddleLeft };
        }

        public static float S => Mathf.Clamp(Screen.height / 900f, 1f, 3f);
        public static float W => Screen.width / S;
        public static float H => Screen.height / S;

        public static void Begin()
        {
            Ensure();
            GUI.matrix = Matrix4x4.Scale(new Vector3(S, S, 1f));
        }

        public static void Overlay()
        {
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static Texture2D circle;
        private static Texture2D switchTex, switchOffTex, glowTex;

        private static readonly string[] SwitchRows =
        {
            ".############.",
            "##..........##",
            "#.......#####.",
            "#......######.",
            "#......######.",
            "#.......#####.",
            "##..........##",
            ".############.",
        };

        public static float SwitchAspect => SwitchRows[0].Length / (float)SwitchRows.Length;

        public static Texture2D Switch => switchTex ?? (switchTex = Pixels(false));

        public static Texture2D SwitchOff => switchOffTex ?? (switchOffTex = Pixels(true));

        private static bool Lit(int x, int y, bool mirror) =>
            SwitchRows[y][mirror ? SwitchRows[0].Length - 1 - x : x] == '#';

        private static Texture2D Pixels(bool mirror)
        {
            int w = SwitchRows[0].Length, h = SwitchRows.Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    tex.SetPixel(x, h - 1 - y, Lit(x, y, mirror) ? Color.white : Color.clear);
            tex.Apply();
            return tex;
        }

        public const int GlowPad = 5;

        public static Texture2D Glow
        {
            get
            {
                if (glowTex != null)
                    return glowTex;
                const int cell = 4;
                int cw = SwitchRows[0].Length + GlowPad * 2, ch = SwitchRows.Length + GlowPad * 2;
                int w = cw * cell, h = ch * cell;
                var a = new float[w * h];
                for (int y = 0; y < SwitchRows.Length; y++)
                    for (int x = 0; x < SwitchRows[0].Length; x++)
                        if (Lit(x, y, false))
                            for (int py = 0; py < cell; py++)
                                for (int px = 0; px < cell; px++)
                                    a[(h - 1 - ((y + GlowPad) * cell + py)) * w + (x + GlowPad) * cell + px] = 1f;
                for (int pass = 0; pass < 3; pass++)
                {
                    a = Blur(a, w, h, 1, 0, 5);
                    a = Blur(a, w, h, 0, 1, 5);
                }
                float max = 0f;
                foreach (float v in a)
                    max = Mathf.Max(max, v);
                glowTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var px2 = new Color[w * h];
                for (int i = 0; i < px2.Length; i++)
                    px2[i] = new Color(1f, 1f, 1f, max > 0f ? a[i] / max : 0f);
                glowTex.SetPixels(px2);
                glowTex.Apply();
                return glowTex;
            }
        }

        private static float[] Blur(float[] src, int w, int h, int dx, int dy, int r)
        {
            var dst = new float[src.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float sum = 0f;
                    for (int k = -r; k <= r; k++)
                    {
                        int sx = Mathf.Clamp(x + k * dx, 0, w - 1), sy = Mathf.Clamp(y + k * dy, 0, h - 1);
                        sum += src[sy * w + sx];
                    }
                    dst[y * w + x] = sum / (2 * r + 1);
                }
            return dst;
        }

        public static void Icon(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Switch);
            GUI.color = old;
            WinterUi.IconSnow(r);
        }

        public static void Header(string text, GUIStyle style)
        {
            GUILayout.BeginHorizontal();
            var r = GUILayoutUtility.GetRect(28, 16, GUILayout.Width(28), GUILayout.Height(style.lineHeight + 6));
            Icon(new Rect(r.x, r.y + (r.height - 16) / 2f, 28, 16), Amber);
            GUILayout.Space(8);
            GUILayout.Label(text, style);
            GUILayout.EndHorizontal();
        }

        public static void Dot(Rect r, Color c)
        {
            if (circle == null)
                circle = Rounded(Color.white, Color.white, 4);
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, circle);
            GUI.color = old;
        }

        private static GUIStyle Label(int size, Color color, FontStyle style) =>
            new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = style, normal = { textColor = color } };

        private static GUIStyle Button(Color fill, Color hover, Color hoverBorder, Color text) =>
            new GUIStyle
            {
                normal = { background = Rounded(fill, fill == Amber ? fill : Border, 11), textColor = text },
                hover = { background = Rounded(hover, fill == Amber ? hover : hoverBorder, 11), textColor = text },
                active = { background = Rounded(fill, fill == Amber ? fill : hoverBorder, 11), textColor = text },
                border = new RectOffset(11, 11, 11, 11),
                padding = new RectOffset(16, 16, 9, 9),
                margin = new RectOffset(5, 5, 0, 0),
                fontSize = 13,
                fontStyle = fill == Amber ? FontStyle.Bold : FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

        private static Texture2D Rounded(Color fill, Color edge, int radius)
        {
            int size = radius * 2 + 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[size * size];
            float r = radius;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - r);
                    float qy = Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - r);
                    float dist = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    float edgeMix = Mathf.Clamp01(dist + 1.5f);
                    var c = Color.Lerp(fill, edge, edgeMix);
                    c.a *= alpha;
                    px[y * size + x] = c;
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
