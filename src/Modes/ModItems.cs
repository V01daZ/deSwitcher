using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace DeSwitcher.Modes
{
    internal sealed class KnownItem
    {
        public string Name;
        public int X, Y, W, H;
    }

    internal sealed class KnownMod
    {
        public string Hash, Picture;
        public List<KnownItem> Items = new List<KnownItem>();
    }

    internal sealed class ModItems : MonoBehaviour
    {
        private const int Cell = 96, Across = 10, Most = 100;

        private static Dictionary<string, KnownMod> known;
        private static string shownFolder;
        private static KnownMod shownMod;
        private static Texture2D sheet;
        private static List<KeyValuePair<string, Sprite>> shown;

        private readonly Queue<KeyValuePair<LoadedMod, List<KeyValuePair<string, Sprite>>>> queue = new Queue<KeyValuePair<LoadedMod, List<KeyValuePair<string, Sprite>>>>();

        private static string Dir => Path.Combine(Bootstrap.HomeDir, "Items");
        private static string Index => Path.Combine(Dir, "items.json");

        private static Dictionary<string, KnownMod> Known
        {
            get
            {
                if (known != null)
                    return known;
                known = new Dictionary<string, KnownMod>(StringComparer.OrdinalIgnoreCase);
                var read = Store.Read<Dictionary<string, KnownMod>>(Index, out string problem);
                foreach (var pair in read)
                    if (pair.Value?.Items != null)
                        known[pair.Key] = pair.Value;
                if (problem != null)
                    Log.Warn("Item lists not read: " + problem);
                return known;
            }
        }

        public static bool Seen(string folder) => folder != null && Known.ContainsKey(folder);

        public static int Count(string folder) => folder != null && Known.TryGetValue(folder, out var mod) ? mod.Items.Count : 0;

        public static List<KeyValuePair<string, Sprite>> Of(string folder)
        {
            if (folder == null)
                return new List<KeyValuePair<string, Sprite>>();
            if (ModsPage.Items.TryGetValue(folder, out var live) && live.Any(i => i.Value != null))
                return live;
            if (!Known.TryGetValue(folder, out var mod))
                return live ?? new List<KeyValuePair<string, Sprite>>();
            if (shownMod == mod && string.Equals(shownFolder, folder, StringComparison.OrdinalIgnoreCase))
                return shown;
            Drop();
            shownFolder = folder;
            shownMod = mod;
            sheet = Load(mod.Picture);
            return shown = mod.Items.Select(i => new KeyValuePair<string, Sprite>(i.Name, Cut(sheet, i))).ToList();
        }

        private static void Drop()
        {
            if (shown != null)
                foreach (var item in shown)
                    if (item.Value != null)
                        Destroy(item.Value);
            if (sheet != null)
                Destroy(sheet);
            shown = null;
            shownMod = null;
            sheet = null;
        }

        private static Texture2D Load(string name)
        {
            string file = name == null ? null : Path.Combine(Dir, Path.GetFileName(name));
            try
            {
                if (file == null || !File.Exists(file))
                    return null;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                if (texture.LoadImage(File.ReadAllBytes(file), true))
                    return texture;
                Destroy(texture);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.Warn("Item pictures not read: " + e.Message);
            }
            return null;
        }

        internal static Sprite Cut(Texture2D from, KnownItem item)
        {
            if (from == null || item.W <= 0 || item.H <= 0 || item.X < 0 || item.Y < 0 || item.X + item.W > from.width || item.Y + item.H > from.height)
                return null;
            var sprite = Sprite.Create(from, new Rect(item.X, item.Y, item.W, item.H), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        public static void Learn(CatalogBehaviour catalog)
        {
            var keeper = catalog.GetComponent<ModItems>();
            if (keeper == null)
            {
                keeper = catalog.gameObject.AddComponent<ModItems>();
                keeper.StartCoroutine(keeper.Work());
            }
            keeper.queue.Clear();
            foreach (var mod in CSharpModLoader.Instance.Loaded)
            {
                if (!mod.Info.Active || mod.Assembly == null || mod.Hash == null || mod.StartError != null)
                    continue;
                ModsPage.Items.TryGetValue(mod.Info.Folder, out var items);
                items = items ?? new List<KeyValuePair<string, Sprite>>();
                if (!Known.TryGetValue(mod.Info.Folder, out var old) || old.Hash != mod.Hash || !old.Items.Select(i => i.Name).SequenceEqual(items.Select(i => i.Key)))
                    keeper.queue.Enqueue(new KeyValuePair<LoadedMod, List<KeyValuePair<string, Sprite>>>(mod, items));
            }
        }

        private IEnumerator Work()
        {
            yield return new WaitForSecondsRealtime(3f);
            bool changed = false;
            while (true)
            {
                if (queue.Count == 0)
                {
                    if (changed)
                        Save();
                    changed = false;
                    yield return new WaitForSecondsRealtime(1f);
                    continue;
                }
                var next = queue.Dequeue();
                Known.TryGetValue(next.Key.Info.Folder, out var old);
                var mod = new KnownMod { Hash = next.Key.Hash };
                Task saving = null;
                try
                {
                    var data = Draw(next.Value, mod.Items, out int width, out int height);
                    if (data != null)
                    {
                        Directory.CreateDirectory(Dir);
                        mod.Picture = old?.Picture ?? Guid.NewGuid().ToString("N").Substring(0, 12) + ".png";
                        string file = Path.Combine(Dir, Path.GetFileName(mod.Picture));
                        saving = Task.Run(() => File.WriteAllBytes(file, ImageConversion.EncodeArrayToPNG(data, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height)));
                    }
                }
                catch (Exception e)
                {
                    Log.Warn("Item pictures of " + next.Key.Info.Name + " not made: " + e.Message);
                }
                while (saving != null && !saving.IsCompleted)
                    yield return null;
                if (saving != null && saving.IsFaulted)
                    Log.Warn("Item pictures of " + next.Key.Info.Name + " not saved: " + saving.Exception.GetBaseException().Message);
                Known[next.Key.Info.Folder] = mod;
                changed = true;
                yield return null;
            }
        }

        private static void Save()
        {
            try
            {
                foreach (string gone in Known.Keys.Where(f => !Directory.Exists(f)).ToList())
                {
                    if (Known[gone].Picture != null)
                        File.Delete(Path.Combine(Dir, Path.GetFileName(Known[gone].Picture)));
                    Known.Remove(gone);
                }
                Directory.CreateDirectory(Dir);
                Store.Write(Index, Known);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.Warn("Item lists not saved: " + e.Message);
            }
        }

        internal static byte[] Draw(List<KeyValuePair<string, Sprite>> items, List<KnownItem> result, out int width, out int height)
        {
            int pictures = Mathf.Min(items.Count, Most);
            width = Mathf.Min(pictures, Across) * Cell;
            height = (pictures + Across - 1) / Across * Cell;
            foreach (var item in items)
                result.Add(new KnownItem { Name = item.Key });
            if (items.Take(Most).All(i => i.Value == null || i.Value.texture == null))
                return null;
            var before = RenderTexture.active;
            var all = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D copy = null;
            try
            {
                RenderTexture.active = all;
                GL.Clear(true, true, Color.clear);
                for (int i = 0; i < pictures; i++)
                    if (items[i].Value != null && items[i].Value.texture != null)
                        Place(items[i].Value, all, result[i], i % Across * Cell, i / Across * Cell);
                RenderTexture.active = all;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                return copy.GetRawTextureData();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(all);
                if (copy != null)
                    Destroy(copy);
            }
        }

        private static void Place(Sprite sprite, RenderTexture all, KnownItem item, int x, int y)
        {
            if (sprite.packed && sprite.packingMode == SpritePackingMode.Tight)
                return;
            var from = sprite.texture;
            var rect = sprite.textureRect;
            if (rect.width < 1f || rect.height < 1f)
                return;
            float fit = Mathf.Min(1f, Cell / Mathf.Max(rect.width, rect.height));
            int w = Mathf.Max(1, Mathf.RoundToInt(rect.width * fit)), h = Mathf.Max(1, Mathf.RoundToInt(rect.height * fit));
            int wide = w, high = h;
            while (wide * 2 < rect.width || high * 2 < rect.height)
            {
                wide *= 2;
                high *= 2;
            }
            var now = RenderTexture.GetTemporary(wide, high, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(from, now, new Vector2(rect.width / from.width, rect.height / from.height), new Vector2(rect.x / from.width, rect.y / from.height));
            while (wide > w)
            {
                wide /= 2;
                high /= 2;
                var half = RenderTexture.GetTemporary(wide, high, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                now.filterMode = FilterMode.Bilinear;
                Graphics.Blit(now, half);
                RenderTexture.ReleaseTemporary(now);
                now = half;
            }
            Graphics.CopyTexture(now, 0, 0, 0, 0, w, h, all, 0, 0, x, y);
            RenderTexture.ReleaseTemporary(now);
            item.X = x;
            item.Y = y;
            item.W = w;
            item.H = h;
        }
    }
}
