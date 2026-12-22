using System.Collections.Generic;
using DeSwitcher.Seasonal;
using UnityEngine;

namespace DeSwitcher.Runtime
{
    internal static class WinterUi
    {
        private static readonly Color SnowColor = new Color(0.949f, 0.961f, 0.973f, 1f);
        private static readonly Color ShadeColor = new Color(0.765f, 0.812f, 0.863f, 1f);
        private static readonly Dictionary<int, Texture2D> Caps = new Dictionary<int, Texture2D>();
        private static readonly Snow Flakes = new Snow(34, 7);
        private static readonly bool On = Winter.IsNow;
        private static float last;

        private static float Snap(float v) => Mathf.Round(v * Ui.S) / Ui.S;

        public static void Cap(Rect r, float inset)
        {
            if (!On || Event.current.type != EventType.Repaint)
                return;
            float cell = Mathf.Max(1f, Mathf.Round(1.5f * Ui.S)) / Ui.S;
            int cells = (int)((r.width - inset * 2f) / cell);
            if (cells < 8)
                return;
            GUI.DrawTexture(new Rect(Snap(r.x + (r.width - cells * cell) / 2f), Snap(r.y) - Winter.Edge * cell, cells * cell, Winter.CapRows * cell), Texture(cells));
        }

        public static void Fall(Rect box)
        {
            if (!On || Event.current.type != EventType.Repaint)
                return;
            float now = Time.unscaledTime;
            const float pad = 4f;
            Flakes.Step(now - last, box.width - pad * 2f, box.height - pad * 2f);
            last = now;
            foreach (var f in Flakes.Flakes)
            {
                float size = Mathf.Min(f.Size, box.height - pad * 2f - f.Y);
                float wide = Mathf.Min(f.Size, box.width - pad * 2f - f.X);
                if (size <= 0f || wide <= 0f || f.X < 0f || f.Y < 0f)
                    continue;
                var c = SnowColor;
                c.a = f.Alpha;
                Ui.Fill(new Rect(box.x + pad + f.X, box.y + pad + f.Y, wide, size), c);
            }
        }

        private static readonly string[] IconRows =
        {
            "...###..####..",
            ".#####.######.",
            ".############.",
            "==.##.==##.===",
            "...=....==....",
        };

        private static Texture2D iconTex;

        public static void IconSnow(Rect icon)
        {
            if (!On || Event.current.type != EventType.Repaint)
                return;
            int w = IconRows[0].Length, h = IconRows.Length;
            if (iconTex == null)
            {
                iconTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        iconTex.SetPixel(x, h - 1 - y, IconRows[y][x] == '#' ? SnowColor : IconRows[y][x] == '=' ? ShadeColor : Color.clear);
                iconTex.Apply();
            }
            float cell = icon.width / w;
            GUI.DrawTexture(new Rect(icon.x, icon.y - cell * 2f, icon.width, cell * h), iconTex);
        }

        private static Texture2D Texture(int cells)
        {
            if (Caps.TryGetValue(cells, out var tex) && tex != null)
                return tex;
            var grid = Winter.Cap(cells, 11);
            tex = new Texture2D(cells, Winter.CapRows, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < cells; x++)
                for (int y = 0; y < Winter.CapRows; y++)
                    tex.SetPixel(x, Winter.CapRows - 1 - y, grid[x, y] == 0 ? Color.clear : grid[x, y] == 1 ? SnowColor : ShadeColor);
            tex.Apply();
            if (Caps.Count > 24)
            {
                foreach (var old in Caps.Values)
                    Object.Destroy(old);
                Caps.Clear();
            }
            Caps[cells] = tex;
            return tex;
        }
    }
}
