using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using DeSwitcher.Core;
using DeSwitcher.Runtime;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace DeSwitcher.Modes
{
    internal sealed class Untouched : MonoBehaviour
    {
    }

    internal sealed class GameText : MonoBehaviour, ITextPreprocessor
    {
        private const float Smallest = 0.6f;
        private const int Settle = 2;
        private const float Pause = 0.25f;

        private sealed class Size
        {
            public float Own, Given, Measured = -1f;
            public string Text;
        }

        private static readonly Dictionary<int, bool> fonts = new Dictionary<int, bool>();
        private static readonly ConditionalWeakTable<TMP_Text, Size> sizes = new ConditionalWeakTable<TMP_Text, Size>();
        private static readonly Dictionary<TMP_Text, int> waiting = new Dictionary<TMP_Text, int>();
        private static readonly List<TMP_Text> due = new List<TMP_Text>();
        private static Harmony harmony;
        private static System.Reflection.MethodInfo parse, before;
        private static Phrases book;
        private static GameText reader;
        private static TMP_Text current;
        private static bool on, failed;

        private static string OffFile => Path.Combine(Bootstrap.HomeDir, "game-english.txt");

        public static bool Allowed
        {
            get => !File.Exists(OffFile);
            set
            {
                if (value)
                    File.Delete(OffFile);
                else
                    File.WriteAllText(OffFile, "");
                Follow();
            }
        }

        public static bool On => on;

        public static void Apply(Harmony patcher)
        {
            harmony = patcher;
            Bootstrap.LanguageChanged += () =>
            {
                Follow();
                Redo("mod list", ModsPage.Renew);
                Redo("catalog", Shelves.Renew);
                Redo("descriptions", Details.Renew);
            };
            Follow();
        }

        private static void Redo(string what, Action act)
        {
            try
            {
                act();
            }
            catch (Exception e)
            {
                Log.Warn("Language of the " + what + " not changed: " + e);
            }
        }

        private static void Follow()
        {
            bool want = Bootstrap.Ru && Allowed && !failed;
            if (want == on)
                return;
            try
            {
                Switch(want);
            }
            catch (Exception e)
            {
                failed = true;
                on = false;
                Bootstrap.MarkBroken("game translation", e);
            }
        }

        private static void Switch(bool want)
        {
            if (want)
            {
                if (book == null)
                    using (var stream = typeof(GameText).Assembly.GetManifestResourceStream("russian.txt"))
                    using (var text = new StreamReader(stream))
                        book = new Phrases(text);
                if (reader == null)
                {
                    var holder = new GameObject("deSwitcherText");
                    DontDestroyOnLoad(holder);
                    reader = holder.AddComponent<GameText>();
                }
                parse = AccessTools.Method(typeof(TMP_Text), "ParseInputText");
                before = AccessTools.Method(typeof(GameText), nameof(BeforeParse));
                harmony.Patch(parse, prefix: new HarmonyMethod(before));
            }
            else
                OwnPatches.Release(harmony, parse, before);
            on = want;
            reader.enabled = want;
            waiting.Clear();
            int count = 0;
            foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
            {
                if (text == null || !text.gameObject.scene.IsValid())
                    continue;
                if (!want && sizes.TryGetValue(text, out var size))
                    Restore(text, size);
                text.havePropertiesChanged = true;
                count++;
            }
            Log.Info("Game text: " + (want ? "Russian, " + book.Count + " phrases" : "English") + ", redrawn " + count);
        }

        public static string Translate(string text) => on ? book.Find(text) : null;

        private static void BeforeParse(TMP_Text __instance, ref ITextPreprocessor ___m_TextPreprocessor)
        {
            current = __instance;
            if (___m_TextPreprocessor == null)
                ___m_TextPreprocessor = reader;
        }

        public string PreprocessText(string text)
        {
            var asked = current;
            current = null;
            if (!on || asked is null || string.IsNullOrEmpty(text))
                return text;
            try
            {
                string found = book.Find(text);
                if (found == null)
                {
                    if (sizes.TryGetValue(asked, out var old) && old.Text != text)
                        Wait(asked);
                    return text;
                }
                if (!Readable(asked.font) || Foreign(asked))
                    return text;
                if (!sizes.TryGetValue(asked, out var size) || size.Text != text)
                    Wait(asked);
                return found;
            }
            catch (Exception e)
            {
                Log.Warn("Text not translated: " + e.Message);
                return text;
            }
        }

        private static bool Readable(TMP_FontAsset font)
        {
            if (font == null)
                return false;
            int id = font.GetInstanceID();
            if (!fonts.TryGetValue(id, out bool known))
                fonts[id] = known = font.HasCharacter('\u0416', true) && font.HasCharacter('\u044F', true);
            return known;
        }

        private static bool Foreign(TMP_Text text)
        {
            var field = text.GetComponentInParent<TMP_InputField>();
            return field != null && field.textComponent == text
                || text.GetComponentInParent<DisplayBehaviour>() != null
                || text.GetComponentInParent<Untouched>() != null;
        }

        private static void Wait(TMP_Text text)
        {
            if (!waiting.ContainsKey(text))
                waiting[text] = Time.frameCount + Settle;
        }

        private void LateUpdate()
        {
            if (waiting.Count == 0)
                return;
            due.Clear();
            foreach (var pair in waiting)
                if (pair.Value <= Time.frameCount)
                    due.Add(pair.Key);
            foreach (var text in due)
            {
                if (text != null && sizes.TryGetValue(text, out var size) && Time.unscaledTime - size.Measured < Pause)
                    continue;
                waiting.Remove(text);
                if (text == null || !text.isActiveAndEnabled)
                    continue;
                try
                {
                    Fit(text);
                }
                catch (Exception e)
                {
                    Log.Warn("Text not fitted: " + e.Message);
                }
            }
        }

        private static void Restore(TMP_Text text, Size size)
        {
            if (size.Given != size.Own && Mathf.Approximately(text.fontSize, size.Given))
                text.fontSize = size.Own;
            size.Given = size.Own;
            size.Text = null;
        }

        private static void Fit(TMP_Text text)
        {
            if (text.enableAutoSizing)
                return;
            string raw = text.text, shown = book.Find(raw);
            var room = text.rectTransform.rect.size;
            if (!sizes.TryGetValue(text, out var size))
            {
                if (shown == null)
                    return;
                sizes.Add(text, size = new Size { Own = text.fontSize, Given = text.fontSize });
            }
            if (!Mathf.Approximately(text.fontSize, size.Given))
                size.Own = size.Given = text.fontSize;
            float before = text.fontSize, wanted = size.Own;
            if (shown != null && room.x > 1f && room.y > 1f)
            {
                text.fontSize = size.Own;
                wanted = size.Own * Share(text, raw, shown, room);
            }
            text.fontSize = wanted;
            size.Given = wanted;
            size.Text = room.x > 1f && room.y > 1f ? raw : null;
            size.Measured = Time.unscaledTime;
            if (!Mathf.Approximately(before, wanted) || shown != null)
                text.havePropertiesChanged = true;
        }

        private static float Share(TMP_Text text, string raw, string shown, Vector2 room)
        {
            var edge = text.margin;
            float wide = room.x - edge.x - edge.z, high = room.y - edge.y - edge.w;
            if (!text.enableWordWrapping)
            {
                float need = text.GetPreferredValues(shown).x;
                if (need <= wide + 0.5f)
                    return 1f;
                wide = Mathf.Max(wide, text.GetPreferredValues(raw).x);
                return Mathf.Clamp(wide / need, Smallest, 1f);
            }
            float share = 1f;
            string longest = Words(shown).OrderByDescending(w => w.Length).FirstOrDefault();
            if (longest != null)
            {
                float word = text.GetPreferredValues(longest).x;
                if (word > wide)
                    share = Mathf.Clamp(Mathf.Max(wide, text.GetPreferredValues(Words(raw).OrderByDescending(w => w.Length).FirstOrDefault() ?? "").x) / word * 0.98f, Smallest, 1f);
            }
            float own = text.fontSize, tall = text.GetPreferredValues(raw, wide, float.PositiveInfinity).y;
            high = Mathf.Max(high, tall) + 0.5f;
            for (; share > Smallest; share *= 0.95f)
            {
                text.fontSize = own * share;
                if (text.GetPreferredValues(shown, wide, float.PositiveInfinity).y <= high)
                    break;
            }
            return Mathf.Max(share, Smallest);
        }

        private static IEnumerable<string> Words(string text) =>
            Regex.Replace(text, "<[^>]*>", " ").Split(new[] { ' ', '\n', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
