using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DeSwitcher.Seasonal;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeSwitcher.Runtime
{
    public sealed class MenuSwitch : MonoBehaviour
    {
        private const float OpenSeconds = 0.75f;
        private const float LightSeconds = 0.18f;
        private const float HealSeconds = 1.1f;
        private const float ShakeSeconds = 0.3f;
        private const int RiftW = Crack.W, RiftH = Crack.H;
        private const int LoveClicks = 3;
        private const float ClickGap = 1.5f;

        private sealed class Bit
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Velocity;
            public Vector2 From, To;
            public bool Incoming;
            public float Life, Age;
            public float Gravity = -1400f;
            public float Sway;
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
        private Texture2D live;
        private Color32[] livePx;
        private readonly List<int> healOrder = new List<int>();
        private readonly List<float> healAt = new List<float>();
        private int healed;
        private static AudioClip breakClip, healClip, placeClip;
        private AudioSource placeSource;
        private float nextPlace;
        private static bool soundsLoaded;
        private static readonly bool Snowy = Winter.IsNow;
        private float nextFlake;
        private float lit;
        private Color32[] full;
        private int[] openOrder;
        private int opened, settled, passed;
        private Crack crack;
        private int lastKind;
        private int clicks;
        private float lastClick;
        private System.Reflection.PropertyInfo currentPage;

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

            bool onMain = mainPage != null && mainPage.activeInHierarchy && ReferenceEquals(CurrentPage(), mainPage);
            if (layer.gameObject.activeSelf != onMain)
                layer.gameObject.SetActive(onMain);

            float before = t;
            t = Mathf.MoveTowards(t, on ? 1f : 0f, Time.unscaledDeltaTime / (on ? OpenSeconds : HealSeconds));
            if (!on && before > 0f && t <= 0f)
                StartShake(0.18f);
            lit = Mathf.MoveTowards(lit, on ? 1f : 0f, Time.unscaledDeltaTime / (on ? LightSeconds : HealSeconds));
            float k = Mathf.SmoothStep(0f, 1f, lit);
            rift.color = new Color(1f, 1f, 1f, on || t > 0f ? 1f : 0f);
            if (on)
                OpenPixels();
            else
                HealPixels(1f - t);
            glow.color = new Color(Ui.Amber.r, Ui.Amber.g, Ui.Amber.b, 0.75f * k);
            icon.color = Color.Lerp(idle, Ui.Amber, k);
            Shake();
            Beat();
            if ((Snowy || Love) && on && onMain)
                Blow();
            Fly();
        }

        private object CurrentPage()
        {
            if (currentPage == null)
                currentPage = AccessTools.Property(menu.GetType(), "CurrentPage");
            return currentPage?.GetValue(menu);
        }

        private void Blow()
        {
            if (Time.unscaledTime < nextFlake || passed == 0)
                return;
            nextFlake = Time.unscaledTime + UnityEngine.Random.Range(0.04f, 0.1f);
            var size = layer.rect.size;
            float cell = size.y / RiftH;
            var rt = NewBit(cell * 0.6f, out var img);
            float dir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            rt.anchoredPosition = At(crack.Points[UnityEngine.Random.Range(0, passed)], cell) + new Vector2(dir * cell * 2f, 0f);
            bits.Add(new Bit
            {
                Rt = rt,
                Img = img,
                Velocity = new Vector2(dir * UnityEngine.Random.Range(cell * 6f, cell * 34f), UnityEngine.Random.Range(-cell * 2f, cell * 8f)),
                Gravity = Love ? cell * 6f : -cell * 7f,
                Sway = cell * 5f,
                Life = UnityEngine.Random.Range(2.5f, 5f)
            });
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
                    b.Velocity += new Vector2(0f, b.Gravity) * dt;
                    b.Rt.anchoredPosition += (b.Velocity + new Vector2(Mathf.Sin(b.Age * 2.4f + b.Life * 9f) * b.Sway, 0f)) * dt;
                    c.a = 1f - p * p;
                }
                b.Img.color = c;
            }
        }

        private bool Build()
        {
            float h = 30f;
            lastKind = UnityEngine.Random.Range(0, Crack.Kinds);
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
            button.onClick.AddListener(Ui.Blip);
            return true;
        }

        private void Toggle()
        {
            clicks = Time.unscaledTime - lastClick < ClickGap ? clicks + 1 : 1;
            lastClick = Time.unscaledTime;
            bool heart = clicks == LoveClicks;
            if (heart)
                clicks = 0;
            on = heart || !on;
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
            Open(heart);
        }

        private void NewCrack(bool heart)
        {
            var kind = heart ? CrackKind.Heart : (CrackKind)((lastKind + UnityEngine.Random.Range(1, Crack.Kinds)) % Crack.Kinds);
            if (!heart)
                lastKind = (int)kind;
            crack = Crack.Make(kind, UnityEngine.Random.Range(0, int.MaxValue), Snowy);
            full = new Color32[crack.Px.Length];
            var order = new List<int>();
            for (int i = 0; i < full.Length; i++)
            {
                uint c = crack.Px[i];
                if (c >> 24 == 0)
                    continue;
                full[i] = new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24));
                order.Add(i);
            }
            order.Sort((a, b) => crack.At[a].CompareTo(crack.At[b]));
            openOrder = order.ToArray();
        }

        private void Open(bool heart)
        {
            if (live == null)
                live = new Texture2D(RiftW, RiftH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int i = bits.Count - 1; i >= 0; i--)
                if (bits[i].Incoming)
                {
                    if (bits[i].Rt != null)
                        Destroy(bits[i].Rt.gameObject);
                    bits.RemoveAt(i);
                }
            NewCrack(heart);
            livePx = new Color32[full.Length];
            t = 0f;
            opened = settled = passed = 0;
            rift.rectTransform.localScale = Vector3.one;
            live.SetPixels32(livePx);
            live.Apply();
            rift.texture = live;
            StartShake(0.4f);
        }

        private void OpenPixels()
        {
            if (settled >= openOrder.Length)
                return;
            float p = Crack.Progress(t);
            var flash = new Color32(255, 255, 255, 255);
            while (opened < openOrder.Length && crack.At[openOrder[opened]] <= p)
            {
                int i = openOrder[opened++];
                livePx[i] = Color32.Lerp(full[i], flash, 0.75f);
            }
            while (settled < opened && crack.At[openOrder[settled]] <= p - Crack.Tail + 0.001f)
            {
                int i = openOrder[settled++];
                livePx[i] = full[i];
            }
            live.SetPixels32(livePx);
            live.Apply();

            float cell = layer.rect.height / RiftH;
            int before = passed;
            for (; passed < crack.Points.Count && crack.Points[passed].At <= p; passed++)
                if (UnityEngine.Random.value < 0.3f)
                    Chip(crack.Points[passed], cell, 1f);
            if (passed - before > 8)
                StartShake(0.45f);
            if (passed == before || passed < crack.Points.Count)
                return;
            StartShake(1f);
            for (int n = 0; n < 16; n++)
                Chip(crack.Points[passed - 1 - UnityEngine.Random.Range(0, Mathf.Min(8, passed))], cell, 1.5f);
        }

        private static Vector2 At(CrackPoint point, float cell) =>
            new Vector2((point.X + 0.5f - RiftW / 2f) * cell, (point.Y + 0.5f) * cell);

        private bool Love => crack != null && crack.Kind == CrackKind.Heart;

        private void Beat()
        {
            float beat = 0f;
            if (Love && on && t >= 1f)
            {
                float p = Time.unscaledTime % 1.1f;
                beat = Mathf.Max(Bump(p, 0.12f), Bump(p, 0.38f) * 0.6f);
            }
            rift.rectTransform.localScale = Vector3.one * (1f + 0.07f * beat);
        }

        private static float Bump(float p, float at) => Mathf.Max(0f, 1f - Mathf.Abs(p - at) / 0.12f);

        private void Chip(CrackPoint point, float cell, float power)
        {
            var rt = NewBit(cell, out var img);
            rt.anchoredPosition = At(point, cell);
            float dir = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            bits.Add(new Bit
            {
                Rt = rt,
                Img = img,
                Velocity = new Vector2(dir * UnityEngine.Random.Range(120f, 520f), UnityEngine.Random.Range(-20f, 480f)) * power,
                Life = UnityEngine.Random.Range(0.6f, 1.2f)
            });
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
            for (int i = 0; i < livePx.Length; i++)
                if (livePx[i].a > 0)
                    livePx[i] = full[i];
            t = 1f;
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
            for (int n = 0; n < times.Count; n += Mathf.Max(4, times.Count / 260))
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
            img.color = Love ? (shade < 0.6f ? new Color(0.89f, 0.25f, 0.35f, 1f) : shade < 0.85f ? new Color(1f, 0.6f, 0.66f, 1f) : new Color(0.7f, 0.14f, 0.25f, 1f)) : Snowy ? (shade < 0.6f ? new Color(0.95f, 0.96f, 0.97f, 1f) : shade < 0.85f ? new Color(0.75f, 0.87f, 0.94f, 1f) : new Color(0.53f, 0.71f, 0.82f, 1f)) : shade < 0.5f ? new Color(0.06f, 0.06f, 0.06f, 1f) : shade < 0.85f ? new Color(0.35f, 0.35f, 0.36f, 1f) : idle;
            return rt;
        }

        private static void Sounds()
        {
            if (soundsLoaded)
                return;
            soundsLoaded = true;
            breakClip = LoadWav(Path.Combine(Bootstrap.HomeDir, "Sounds", Snowy ? "ice-crack.wav" : "crack.wav"));
            healClip = LoadWav(Path.Combine(Bootstrap.HomeDir, "Sounds", Snowy ? "ice-heal.wav" : "heal.wav"));
            placeClip = LoadWav(Path.Combine(Bootstrap.HomeDir, "Sounds", Snowy ? "ice-place.wav" : "place.wav"));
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

    }
}
