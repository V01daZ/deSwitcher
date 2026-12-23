using System;
using System.IO;
using System.Linq;
using DeSwitcher.Runtime;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal static class LauncherLook
    {
        private const int Panel = 128, Side = 6;
        private static bool done;

        public static void Save()
        {
            if (done || UISoundBehaviour.Main == null)
                return;
            done = true;
            string dir = Path.Combine(Bootstrap.HomeDir, "Look");
            try
            {
                Directory.CreateDirectory(dir);
                var sounds = UISoundBehaviour.Main;
                Sound(Path.Combine(dir, "click.wav"), sounds.DefaultClip);
                Sound(Path.Combine(dir, "up.wav"), sounds.UpClip);
                Sound(Path.Combine(dir, "down.wav"), sounds.DownClip);
                Sound(Path.Combine(dir, "warning.wav"), sounds.WarningClip);
                Wall(Path.Combine(dir, "panels.png"));
            }
            catch (Exception e)
            {
                Log.Warn("Launcher look not saved: " + e.Message);
            }
        }

        private static void Sound(string file, AudioClip clip)
        {
            if (File.Exists(file) || clip == null || clip.samples == 0 || clip.length > 3f)
                return;
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0))
                return;
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                int bytes = data.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + bytes);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)clip.channels);
                w.Write(clip.frequency);
                w.Write(clip.frequency * clip.channels * 2);
                w.Write((short)(clip.channels * 2));
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(bytes);
                foreach (float v in data)
                    w.Write((short)(Mathf.Clamp(v, -1f, 1f) * 32767f));
                w.Flush();
                File.WriteAllBytes(file, stream.ToArray());
            }
        }

        private static void Wall(string file)
        {
            if (File.Exists(file))
                return;
            var panels = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m.name == "MenuPanels" && m.HasProperty("_Panels"))?.GetTexture("_Panels");
            if (panels == null)
                return;
            var pixels = Read(panels, out int width, out int height);
            int across = width / Panel, down = height / Panel;
            if (across == 0 || down == 0)
                return;
            var random = new System.Random(7);
            var wall = new Texture2D(Panel * Side, Panel * Side, TextureFormat.RGB24, false);
            var result = new Color32[Panel * Side * Panel * Side];
            for (int ty = 0; ty < Side; ty++)
                for (int tx = 0; tx < Side; tx++)
                {
                    int fromX = random.Next(across) * Panel, fromY = random.Next(down) * Panel;
                    int darker = random.Next(3) == 0 ? 1 : 0;
                    for (int y = 0; y < Panel; y++)
                        for (int x = 0; x < Panel; x++)
                        {
                            var p = pixels[(fromY + y) * width + fromX + x];
                            result[(ty * Panel + y) * Panel * Side + tx * Panel + x] = new Color32(Tone(p.r, 29 + darker), Tone(p.g, 29 + darker), Tone(p.b, 25 + darker), 255);
                        }
                }
            wall.SetPixels32(result);
            File.WriteAllBytes(file, wall.EncodeToPNG());
            UnityEngine.Object.Destroy(wall);
        }

        private static byte Tone(byte value, int darker) => (byte)Math.Max(0, value - darker);

        private static Color32[] Read(Texture source, out int width, out int height)
        {
            width = source.width;
            height = source.height;
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            var copy = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(copy);
            }
        }
    }
}
