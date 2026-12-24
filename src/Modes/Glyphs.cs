using System;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal static class Glyphs
    {
        private const int Side = 96, Fine = 4;

        private static Sprite star, clock;
        private static Sprite[] icons;

        public static readonly string[] Names =
        {
            "folder", "heart", "star5", "skull", "bomb", "flame", "bolt", "target", "shield", "crown", "gem", "flag",
            "pistol", "rifle", "lasergun", "turret", "bullet", "grenade", "dynamite", "tnt", "mine", "cannon", "rocket", "tank",
            "sword", "knife", "axe", "hammer", "spear", "trident", "scythe", "bow", "shuriken", "wrench", "screwdriver", "saw",
            "person", "hand", "foot", "brain", "lungs", "bone", "tooth", "eye", "drop", "dna", "syringe", "pill",
            "medical", "bandage", "zombie", "ghost", "alien", "robot", "drama", "smile", "angry", "helmet", "gasmask", "shirt",
            "spider", "bug", "bat", "butterfly", "fish", "crab", "octopus", "snake", "duck", "rabbit", "cat", "paw",
            "dino", "mushroom", "pumpkin", "flower", "leaf", "tree", "cactus", "island", "mountain", "volcano", "wave", "sun",
            "moon", "planet", "cloud", "rain", "snow", "tornado", "car", "truck", "bike", "train", "plane", "helicopter",
            "airballoon", "parachute", "ship", "submarine", "anchor", "ufo", "wheel", "gear", "nut", "battery", "bulb", "plug",
            "magnet", "chip", "monitor", "phone", "gamepad", "camera", "speaker", "note", "dish", "wifi", "fan", "power",
            "lock", "key", "magnifier", "hourglass", "scissors", "clip", "pencil", "brush", "palette", "book", "bell", "flask",
            "barrel", "crate", "door", "chair", "bed", "house", "tent", "castle", "city", "factory", "fence", "brick",
            "cup", "bottle", "pizza", "burger", "apple", "icecream", "candy", "gift", "balloon", "umbrella", "tophat", "boot",
            "ball", "trophy", "medal", "coin", "moneybag", "dice", "puzzle", "pawn", "spade", "club", "magic", "portal",
            "radiation", "biohazard", "warning", "atom", "spiral", "hexagon", "infinity", "yin", "peace", "arrow", "check", "cross"
        };

        public static Sprite Star => star != null ? star : star = Draw(InStar);
        public static Sprite Clock => clock != null ? clock : clock = Draw(InClock);

        public static Sprite Icon(string name)
        {
            if (icons == null || icons[0] == null)
                icons = Cut();
            return icons[Mathf.Max(0, Array.IndexOf(Names, name))];
        }

        private static Sprite[] Cut()
        {
            const int across = 12;
            byte[] file;
            using (var stream = typeof(Glyphs).Assembly.GetManifestResourceStream("icons.png"))
            {
                file = new byte[stream.Length];
                for (int at = 0; at < file.Length;)
                    at += stream.Read(file, at, file.Length - at);
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.LoadImage(file, true);
            var result = new Sprite[Names.Length];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = Sprite.Create(texture, new Rect(i % across * Side, texture.height - (i / across + 1) * Side, Side, Side), new Vector2(0.5f, 0.5f), Side, 0, SpriteMeshType.FullRect);
                result[i].hideFlags = HideFlags.HideAndDontSave;
            }
            return result;
        }

        private static bool InStar(float x, float y)
        {
            y -= 0.04f;
            float turn = Mathf.Repeat(Mathf.Atan2(x, -y) / (Mathf.PI * 0.4f) + 0.5f, 1f) - 0.5f;
            float angle = Mathf.Abs(turn) * Mathf.PI * 0.4f, far = Mathf.Sqrt(x * x + y * y);
            const float tip = 0.94f, dent = 0.42f;
            var a = new Vector2(0f, tip);
            var b = new Vector2(Mathf.Sin(Mathf.PI * 0.2f), Mathf.Cos(Mathf.PI * 0.2f)) * dent;
            var p = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * far;
            return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) <= 0f;
        }

        private static bool InClock(float x, float y)
        {
            float far = Mathf.Sqrt(x * x + y * y);
            if (far <= 0.88f && far >= 0.68f)
                return true;
            return Mathf.Abs(x) <= 0.09f && y >= -0.48f && y <= 0.09f || Mathf.Abs(y) <= 0.09f && x >= -0.09f && x <= 0.4f;
        }

        private static Sprite Draw(Func<float, float, bool> inside)
        {
            var pixels = new Color32[Side * Side];
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int hits = 0;
                    for (int i = 0; i < Fine * Fine; i++)
                    {
                        float px = (x + (i % Fine + 0.5f) / Fine) / Side * 2f - 1f, py = (y + (i / Fine + 0.5f) / Fine) / Side * 2f - 1f;
                        if (inside(px, -py))
                            hits++;
                    }
                    pixels[y * Side + x] = new Color32(255, 255, 255, (byte)(255 * hits / (Fine * Fine)));
                }
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, Side, Side), new Vector2(0.5f, 0.5f), Side);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
