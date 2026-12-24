using UnityEngine;

namespace DeSwitcher.Runtime
{
    internal static class Ui
    {
        public static readonly Color Bg = Color.black;
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.28f);
        public static readonly Color Border = Hex(0x2D2D2D);
        public static readonly Color Text = Color.white;
        public static readonly Color Dim = Hex(0x9B9B9B);
        public static readonly Color Muted = Hex(0x737373);
        public static readonly Color Amber = Hex(0xF1B84B);
        public static readonly Color Warning = Hex(0xFF9423);
        public static readonly Color Attention = Hex(0xFFD93B);
        public static readonly Color Ok = Hex(0x5AFF23);
        public static readonly Color Danger = Hex(0xFF2323);
        public static readonly Color Trusted = Color.white;

        private static bool ready;
        public static GUIStyle Panel, Primary, Secondary, Title, Body, Small, Mono, Pill, ScrollBar, ScrollThumb;

        public static void Ensure()
        {
            if (ready)
                return;
            ready = true;
            Panel = new GUIStyle { normal = { background = Framed(Bg, Hex(0x474747)) }, border = new RectOffset(2, 2, 2, 2), padding = new RectOffset(26, 26, 22, 22) };
            Primary = Secondary = new GUIStyle
            {
                normal = { background = Framed(Hex(0x0F0F0F), Hex(0x0F0F0F)), textColor = Text },
                hover = { background = Framed(Hex(0x161616), Hex(0x161616)), textColor = Text },
                active = { background = Framed(Hex(0x2D2D2D), Hex(0x2D2D2D)), textColor = Text },
                border = new RectOffset(2, 2, 2, 2),
                padding = new RectOffset(16, 16, 8, 8),
                margin = new RectOffset(2, 2, 0, 0),
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            Title = Label(22, Text, FontStyle.Normal);
            Body = Label(18, Text, FontStyle.Normal);
            Body.wordWrap = true;
            Small = Label(14, Dim, FontStyle.Normal);
            Mono = Label(16, Muted, FontStyle.Normal);
            ScrollBar = new GUIStyle { normal = { background = Framed(Hex(0x1A1A1A), Hex(0x1A1A1A)) }, fixedWidth = 6, margin = new RectOffset(8, 0, 0, 0) };
            ScrollThumb = new GUIStyle { normal = { background = Framed(Muted, Muted) }, hover = { background = Framed(Hex(0x6F6F6F), Hex(0x6F6F6F)) }, active = { background = Framed(Hex(0x5A5A5A), Hex(0x5A5A5A)) }, fixedWidth = 6 };
            Pill = Label(14, Text, FontStyle.Normal);
            Pill.padding = new RectOffset(36, 8, 6, 6);
            Pill.alignment = TextAnchor.MiddleLeft;
            Pill.wordWrap = false;
        }

        private static GUIStyle oldBar, oldThumb;

        public static Vector2 BeginScroll(Vector2 at)
        {
            oldBar = GUI.skin.verticalScrollbar;
            oldThumb = GUI.skin.verticalScrollbarThumb;
            GUI.skin.verticalScrollbar = ScrollBar;
            GUI.skin.verticalScrollbarThumb = ScrollThumb;
            return GUILayout.BeginScrollView(at, false, false, GUIStyle.none, ScrollBar, GUIStyle.none);
        }

        public static void EndScroll()
        {
            GUILayout.EndScrollView();
            GUI.skin.verticalScrollbar = oldBar;
            GUI.skin.verticalScrollbarThumb = oldThumb;
        }

        public static bool Button(string text, params GUILayoutOption[] options)
        {
            if (!GUILayout.Button(text, Secondary, options))
                return false;
            Blip();
            return true;
        }

        public static bool Button(string text, Color color, params GUILayoutOption[] options)
        {
            Secondary.normal.textColor = Secondary.hover.textColor = Secondary.active.textColor = color;
            bool pressed = Button(text, options);
            Secondary.normal.textColor = Secondary.hover.textColor = Secondary.active.textColor = Text;
            return pressed;
        }

        public static void Language(Rect place)
        {
            if (!GUI.Button(place, Bootstrap.Ru ? "English" : "Русский", new GUIStyle(Secondary) { fontSize = 14 }))
                return;
            Blip();
            Bootstrap.SwitchLanguage();
        }

        public static void Blip()
        {
            try
            {
                if (blip == null)
                    blip = HarmonyLib.AccessTools.Method(GameTypes.Find("UISoundBehaviour"), "Blip");
                var main = HarmonyLib.AccessTools.Field(GameTypes.Find("UISoundBehaviour"), "Main")?.GetValue(null) as Object;
                if (main != null)
                    blip?.Invoke(main, null);
            }
            catch (System.Exception e)
            {
                Log.Warn("Button sound failed: " + e.Message);
            }
        }

        private static System.Reflection.MethodInfo blip;

        public static void Outlined(Rect r, string text, GUIStyle style, Color color)
        {
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, color.a);
            foreach (var d in Around)
                GUI.Label(new Rect(r.x + d.x, r.y + d.y, r.width, r.height), text, style);
            style.normal.textColor = color;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        private static readonly Vector2[] Around =
        {
            new Vector2(-1f, 0f), new Vector2(1f, 0f), new Vector2(0f, -1f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 2f)
        };

        private static Vector2 moved;
        private static bool dragging;

        public static string Cut(string text, int most) =>
            text == null ? "" : text.Length <= most ? text : text.Substring(0, most) + "...";

        public static Rect Window(float w, float h)
        {
            var box = new Rect((W - w) / 2f + moved.x, (H - h) / 2f + moved.y, w, h);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && box.Contains(e.mousePosition) && e.mousePosition.y < box.y + 60f)
                dragging = true;
            else if (e.rawType == EventType.MouseUp)
                dragging = false;
            else if (e.type == EventType.MouseDrag && dragging)
                moved += e.delta;
            moved.x = Mathf.Clamp(moved.x, -Mathf.Max(0f, (W - w) / 2f), Mathf.Max(0f, (W - w) / 2f));
            moved.y = Mathf.Clamp(moved.y, -Mathf.Max(0f, (H - h) / 2f), Mathf.Max(0f, (H - h) / 2f));
            GUI.Box(box, GUIContent.none, Panel);
            return box;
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
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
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

        private static GUIStyle Label(int size, Color color, FontStyle style) =>
            new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = style, normal = { textColor = color } };

        private static Texture2D Framed(Color fill, Color edge)
        {
            const int size = 8;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, x < 2 || y < 2 || x >= size - 2 || y >= size - 2 ? edge : fill);
            tex.Apply();
            return tex;
        }

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
