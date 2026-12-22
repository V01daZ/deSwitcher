using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeSwitcher.Runtime
{
    public sealed class MenuSwitch : MonoBehaviour
    {
        private const float OpenSeconds = 0.18f;
        private const float HealSeconds = 1.1f;
        private const float ShakeSeconds = 0.3f;
        private const int RiftW = 48, RiftH = 180;

        private sealed class Bit
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Velocity;
            public Vector2 From, To;
            public bool Incoming;
            public float Life, Age;
        }

        private object menu;
        private GameObject mainPage;
        private TMP_Text title;
        private bool built;
        private bool on;
        private float t;
        private float shakeLeft;
        private float shakePower = 1f;
        private Vector2 pageHome;
        private RectTransform layer;
        private RectTransform root;
        private RawImage rift;
        private RawImage icon;
        private RawImage glow;
        private AudioSource audioSource;
        private Color idle = new Color(0.85f, 0.85f, 0.85f, 1f);
        private readonly List<Bit> bits = new List<Bit>();
        private static Texture2D riftTex;
        private Texture2D live;
        private Color32[] livePx;
        private readonly List<int> healOrder = new List<int>();
        private readonly List<float> healAt = new List<float>();
        private int healed;
        private static AudioClip breakClip, healClip, placeClip;
        private AudioSource placeSource;
        private float nextPlace;
        private static bool soundsLoaded;

        public static void Attach(object menu)
        {
            try
            {
                if (SceneManager.GetActiveScene().name != "Menu")
                    return;
                var pages = Traverse.Create(menu).Field("pages").GetValue() as GameObject[];
                if (pages == null || pages.Length == 0)
                    return;
                var canvas = pages[0].GetComponentInParent<Canvas>();
                if (canvas == null)
                    return;
                canvas = canvas.rootCanvas;
                var marker = canvas.gameObject.AddComponent<MenuSwitch>();
                marker.menu = menu;
                marker.mainPage = pages[0];
                foreach (var t in canvas.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (t.text != null && t.text.ToLowerInvariant().Contains("people playground"))
                    {
                        marker.title = t;
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("MenuSwitch: " + e);
            }
        }

        private void Update()
        {
            if (!built)
            {
                try
                {
                    built = Build();
                }
                catch (Exception e)
                {
                    Debug.LogWarning("MenuSwitch build: " + e);
                    enabled = false;
                }
                return;
            }

            bool onMain = mainPage != null && mainPage.activeInHierarchy && ReferenceEquals(Traverse.Create(menu).Property("CurrentPage").GetValue(), mainPage);
            if (layer.gameObject.activeSelf != onMain)
                layer.gameObject.SetActive(onMain);

            float before = t;
            t = Mathf.MoveTowards(t, on ? 1f : 0f, Time.unscaledDeltaTime / (on ? OpenSeconds : HealSeconds));
            if (!on && before > 0f && t <= 0f)
                StartShake(0.18f);
            float k = Mathf.SmoothStep(0f, 1f, t);
            var rrt = rift.rectTransform;
            if (on)
            {
                rift.color = new Color(1f, 1f, 1f, k);
                rrt.localScale = new Vector3(Mathf.Max(0.001f, k), 1f, 1f);
            }
            else
            {
                rift.color = new Color(1f, 1f, 1f, t > 0f ? 1f : 0f);
                rrt.localScale = Vector3.one;
                HealPixels(1f - t);
            }
            glow.color = new Color(Ui.Amber.r, Ui.Amber.g, Ui.Amber.b, 0.75f * k);
            icon.color = Color.Lerp(idle, Ui.Amber, k);
            Shake();
            Fly();
        }

        private void Place()
        {
            if (placeClip == null || Time.unscaledTime < nextPlace)
                return;
            nextPlace = Time.unscaledTime + 0.055f;
            placeSource.pitch = UnityEngine.Random.Range(0.8f, 1.2f);
            placeSource.PlayOneShot(placeClip, 0.5f);
        }

        private void Shake()
        {
            if (shakeLeft <= 0f || mainPage == null)
                return;
            var page = (RectTransform)mainPage.transform;
            shakeLeft -= Time.unscaledDeltaTime;
            if (shakeLeft <= 0f)
            {
                page.anchoredPosition = pageHome;
                return;
            }
            float power = 12f * shakeLeft / ShakeSeconds * shakePower;
            page.anchoredPosition = pageHome + new Vector2(UnityEngine.Random.Range(-power, power), UnityEngine.Random.Range(-power, power));
        }

        private void Fly()
        {
            float dt = Time.unscaledDeltaTime;
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.Age += dt;
                if (b.Age >= b.Life || b.Rt == null)
                {
                    if (b.Incoming)
                        Place();
                    if (b.Rt != null)
                        Destroy(b.Rt.gameObject);
                    bits.RemoveAt(i);
                    continue;
                }
                float p = b.Age / b.Life;
                var c = b.Img.color;
                if (b.Incoming)
                {
                    b.Rt.anchoredPosition = Vector2.Lerp(b.From, b.To, p * p * p);
                    c.a = Mathf.Min(1f, p * 3f);
                }
                else
                {
                    b.Velocity += new Vector2(0f, -1400f) * dt;
                    b.Rt.anchoredPosition += b.Velocity * dt;
                    c.a = 1f - p * p;
                }
                b.Img.color = c;
            }
        }

        private bool Build()
        {
            float h = 30f;
            if (title != null)
            {
                title.ForceMeshUpdate(false, false);
                Bounds b = title.textBounds;
                if (b.size.y <= 0f)
                    return false;
                h = b.size.y * 0.42f;
                idle = title.color;
            }

            var layerGo = new GameObject("deSwitcherLayer", typeof(RectTransform));
            layer = (RectTransform)layerGo.transform;
            layer.SetParent(transform, false);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            layer.offsetMin = layer.offsetMax = Vector2.zero;
            var canvas = layerGo.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 500;
            layerGo.AddComponent<GraphicRaycaster>();
            audioSource = gameObject.AddComponent<AudioSource>();
            placeSource = gameObject.AddComponent<AudioSource>();
            placeSource.playOnAwake = false;
            placeSource.ignoreListenerPause = true;
            audioSource.playOnAwake = false;
            audioSource.ignoreListenerPause = true;

            var riftGo = new GameObject("Rift", typeof(RectTransform));
            var rrt = (RectTransform)riftGo.transform;
            rrt.SetParent(layer, false);
            rrt.anchorMin = new Vector2(0.5f, 0f);
            rrt.anchorMax = new Vector2(0.5f, 1f);
            rrt.sizeDelta = new Vector2(layer.rect.height * RiftW / RiftH, 0f);
            rift = riftGo.AddComponent<RawImage>();
            rift.texture = RiftTexture();
            rift.color = Color.clear;
            rift.raycastTarget = false;

            var go = new GameObject("Toggle", typeof(RectTransform));
            root = (RectTransform)go.transform;
            root.SetParent(layer, false);
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one;
            root.sizeDelta = new Vector2(h * Ui.SwitchAspect, h);
            root.anchoredPosition = new Vector2(-h * 1.2f, -h * 1.2f);

            var glowGo = new GameObject("Glow", typeof(RectTransform));
            var grt = (RectTransform)glowGo.transform;
            grt.SetParent(root, false);
            grt.anchorMin = grt.anchorMax = grt.pivot = new Vector2(0.5f, 0.5f);
            grt.sizeDelta = root.sizeDelta + Vector2.one * (h / 8f) * Ui.GlowPad * 2f;
            glow = glowGo.AddComponent<RawImage>();
            glow.texture = Ui.Glow;
            glow.color = Color.clear;
            glow.raycastTarget = false;

            var iconGo = new GameObject("Icon", typeof(RectTransform));
            var irt = (RectTransform)iconGo.transform;
            irt.SetParent(root, false);
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = irt.offsetMax = Vector2.zero;
            icon = iconGo.AddComponent<RawImage>();
            icon.texture = Ui.SwitchOff;
            icon.color = idle;

            var button = go.AddComponent<Button>();
            button.targetGraphic = icon;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(Toggle);
            return true;
        }

        private void Toggle()
        {
            on = !on;
            icon.texture = on ? Ui.Switch : Ui.SwitchOff;
            Sounds();
            var clip = on ? breakClip : healClip;
            if (clip != null)
                audioSource.PlayOneShot(clip, on ? 0.85f : 0.45f);
            if (!on)
            {
                Gather();
                return;
            }
            rift.texture = RiftTexture();
            StartShake(1f);
            Burst();
        }

        private void StartShake(float power)
        {
            if (mainPage == null)
                return;
            if (shakeLeft <= 0f)
                pageHome = ((RectTransform)mainPage.transform).anchoredPosition;
            shakeLeft = ShakeSeconds;
            shakePower = power;
        }

        private void Gather()
        {
            var src = RiftTexture().GetPixels32();
            if (live == null)
                live = new Texture2D(RiftW, RiftH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            livePx = src;
            live.SetPixels32(livePx);
            live.Apply();
            rift.texture = live;

            var pixels = new List<int>();
            for (int i = 0; i < livePx.Length; i++)
                if (livePx[i].a > 0)
                    pixels.Add(i);
            healOrder.Clear();
            healAt.Clear();
            healed = 0;
            var times = new List<KeyValuePair<float, int>>();
            foreach (int i in pixels)
                times.Add(new KeyValuePair<float, int>(UnityEngine.Random.Range(0.15f, 1f), i));
            times.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var pair in times)
            {
                healAt.Add(pair.Key);
                healOrder.Add(pair.Value);
            }

            var size = layer.rect.size;
            float cell = size.y / RiftH;
            for (int n = 0; n < times.Count; n += 4)
            {
                int index = times[n].Value;
                float life = times[n].Key * HealSeconds;
                var to = new Vector2((index % RiftW + 0.5f - RiftW / 2f) * cell, (index / RiftW + 0.5f) * cell);
                var rt = NewBit(cell, out var img);
                rt.sizeDelta = new Vector2(cell, cell);
                float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                var from = to + new Vector2(side * UnityEngine.Random.Range(cell * 12f, cell * 50f), UnityEngine.Random.Range(-cell * 3f, cell * 3f));
                rt.anchoredPosition = from;
                img.color = new Color(img.color.r, img.color.g, img.color.b, 0f);
                bits.Add(new Bit { Rt = rt, Img = img, From = from, To = to, Incoming = true, Life = life });
            }
        }

        private void HealPixels(float progress)
        {
            if (livePx == null || rift.texture != live)
                return;
            bool changed = false;
            while (healed < healOrder.Count && healAt[healed] <= progress)
            {
                livePx[healOrder[healed]] = new Color32(0, 0, 0, 0);
                healed++;
                changed = true;
            }
            if (!changed)
                return;
            live.SetPixels32(livePx);
            live.Apply();
        }

        private RectTransform NewBit(float cell, out Image img)
        {
            var go = new GameObject("Bit", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            float s = cell * UnityEngine.Random.Range(1, 4);
            rt.sizeDelta = new Vector2(s, s);
            img = go.AddComponent<Image>();
            img.raycastTarget = false;
            float shade = UnityEngine.Random.value;
            img.color = shade < 0.5f ? new Color(0.06f, 0.06f, 0.06f, 1f) : shade < 0.85f ? new Color(0.35f, 0.35f, 0.36f, 1f) : idle;
            return rt;
        }

        private void Burst()
        {
            var size = layer.rect.size;
            float cell = size.y / RiftH;
            for (int i = 0; i < 70; i++)
            {
                var rt = NewBit(cell, out var img);
                rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-cell * 4f, cell * 4f), UnityEngine.Random.Range(0.05f, 0.95f) * size.y);
                float dir = rt.anchoredPosition.x < 0f ? -1f : 1f;
                bits.Add(new Bit
                {
                    Rt = rt,
                    Img = img,
                    Velocity = new Vector2(dir * UnityEngine.Random.Range(150f, 650f), UnityEngine.Random.Range(-50f, 550f)),
                    Life = UnityEngine.Random.Range(0.6f, 1.2f)
                });
            }
        }

        private static void Sounds()
        {
            if (soundsLoaded)
                return;
            soundsLoaded = true;
            breakClip = LoadWav(Path.Combine(Bootstrap.HomeDir, "Sounds", "crack.wav"));
            healClip = LoadWav(Path.Combine(Bootstrap.HomeDir, "Sounds", "heal.wav"));
            placeClip = LoadWav(Path.Combine(Bootstrap.HomeDir, "Sounds", "place.wav"));
        }

        private static AudioClip LoadWav(string file)
        {
            try
            {
                byte[] d = File.ReadAllBytes(file);
                int channels = 1, rate = 44100, bits = 16;
                int pos = 12;
                while (pos + 8 <= d.Length)
                {
                    string id = Encoding.ASCII.GetString(d, pos, 4);
                    int len = BitConverter.ToInt32(d, pos + 4);
                    if (id == "fmt ")
                    {
                        channels = BitConverter.ToInt16(d, pos + 10);
                        rate = BitConverter.ToInt32(d, pos + 12);
                        bits = BitConverter.ToInt16(d, pos + 22);
                    }
                    else if (id == "data")
                    {
                        if (bits != 16)
                            throw new InvalidDataException("only 16-bit wav is supported");
                        len = Math.Min(len, d.Length - pos - 8);
                        var samples = new float[len / 2];
                        for (int i = 0; i < samples.Length; i++)
                            samples[i] = BitConverter.ToInt16(d, pos + 8 + i * 2) / 32768f;
                        var clip = AudioClip.Create(Path.GetFileNameWithoutExtension(file), samples.Length / channels, channels, rate, false);
                        clip.SetData(samples, 0);
                        return clip;
                    }
                    pos += 8 + len + (len & 1);
                }
            }
            catch (Exception e)
            {
                Log.Warn("Sound " + Path.GetFileName(file) + " not loaded: " + e.Message);
            }
            return null;
        }

        private static Texture2D RiftTexture()
        {
            if (riftTex != null)
                return riftTex;
            var px = new Color32[RiftW * RiftH];
            var rnd = new System.Random(1118200);
            var dark = new Color32(6, 6, 6, 255);
            var edge = new Color32(70, 70, 72, 255);
            int x = RiftW / 2;
            for (int y = 0; y < RiftH; y++)
            {
                if (y % 4 == 0)
                    x = Mathf.Clamp(x + rnd.Next(-3, 4), 10, RiftW - 14);
                int width = 2 + rnd.Next(0, 3);
                for (int i = 0; i < width; i++)
                    px[y * RiftW + x + i] = dark;
                px[y * RiftW + x - 1] = edge;
                px[y * RiftW + x + width] = edge;
            }
            riftTex = new Texture2D(RiftW, RiftH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            riftTex.SetPixels32(px);
            riftTex.Apply();
            return riftTex;
        }
    }
}
