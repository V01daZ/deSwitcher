using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal sealed class IconPicker : MonoBehaviour
    {
        private const float Cell = 68f, Step = 73f, Pad = 10f, Head = 64f, Foot = 46f, Bar = 18f, Label = 40f;
        private const int LeastAcross = 6, LeastRows = 3, WideAcross = 15, WideRows = 12;

        private readonly List<RectTransform> icons = new List<RectTransform>(), pictures = new List<RectTransform>();
        private RectTransform canvas, window, area, content, firstLabel, secondLabel;
        private TextMeshProUGUI more;
        private Vector2 want;

        private static Layout Saved => Layout.Current;

        private int MostAcross => Mathf.Clamp(Mathf.FloorToInt((canvas.rect.width - 20f - Pad * 2f - Bar) / Step), LeastAcross, 20);
        private int MostRows => Mathf.Max(LeastRows, Mathf.FloorToInt((canvas.rect.height - 20f - Head - Foot - Pad * 2f) / Step));
        private bool Wide => Saved.IconAcross >= Mathf.Min(WideAcross, MostAcross);

        private static Vector2 Size => new Vector2(Pad * 2f + Bar + Saved.IconAcross * Step - (Step - Cell), Head + Saved.IconRows * Step + Foot + Pad);

        public static RectTransform Open(RectTransform canvas, string title, IList<Sprite> icons, IList<Sprite> pictures, int chosen, Action<int> pick)
        {
            var window = Popup.Frame(canvas, title, Size.x, Size.y);
            var picker = window.gameObject.AddComponent<IconPicker>();
            picker.canvas = canvas;
            picker.window = window;
            picker.Build(icons, pictures, chosen, pick);
            return window;
        }

        private void Build(IList<Sprite> all, IList<Sprite> items, int chosen, Action<int> pick)
        {
            var bar = Kit.Box(window, "move", new Vector2(0f, 1f), Vector2.one, new Vector2(2f, -Head + 4f), new Vector2(-2f, -2f));
            bar.SetAsFirstSibling();
            Grip.Add(bar, Move, () => { }, true);
            Kit.Paint(Kit.Box(window, "handle", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-28f, -11f), new Vector2(28f, -7f)), Kit.Line, false);

            area = Kit.Box(window, "icons", Vector2.zero, Vector2.one, new Vector2(Pad, Pad + Foot + 5f), new Vector2(-Pad, -Head));
            Kit.Paint(area, Color.clear);
            Kit.Scroll(area, out content, Step);
            if (items.Count > 0)
            {
                firstLabel = Name(Kit.T("Предметы категории", "Items of the category"));
                for (int i = 0; i < items.Count; i++)
                    pictures.Add(Add(items[i], all.Count + i, chosen, pick));
                secondLabel = Name(Kit.T("Значки", "Icons"));
            }
            for (int i = 0; i < all.Count; i++)
                icons.Add(Add(all[i], i, chosen, pick));

            var button = Kit.Box(window, "more", Vector2.zero, new Vector2(1f, 0f), new Vector2(Pad, Pad), new Vector2(-Pad - Foot - 5f, Pad + Foot));
            more = Kit.Push(button, "", 22f, Toggle);
            var corner = Kit.Box(window, "size", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-Pad - Foot, Pad), new Vector2(-Pad, Pad + Foot));
            Grip.Add(corner, Resize, Layout.Save, true);
            for (int i = 0; i < 3; i++)
            {
                var line = Kit.Box(corner, "line", new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, Vector2.zero);
                line.pivot = new Vector2(0.5f, 0.5f);
                line.sizeDelta = new Vector2(12f + i * 12f, 3f);
                line.anchoredPosition = new Vector2(-9f - i * 4.3f, 9f + i * 4.3f);
                line.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Kit.Paint(line, Kit.Dim, false);
            }
            Fit();
        }

        private RectTransform Name(string text)
        {
            var label = Kit.OneLine(Kit.Box(content, "label", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero), text, 21f, new Color(1f, 1f, 1f, 0.7f));
            return label.rectTransform;
        }

        private RectTransform Add(Sprite sprite, int at, int chosen, Action<int> pick)
        {
            var box = Kit.Box(content, "icon", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            Kit.Press(box, () => pick(at));
            var image = Kit.Paint(Kit.Box(box, "image", Vector2.zero, Vector2.one, new Vector2(12f, 12f), new Vector2(-12f, -12f)), Color.white, false);
            image.sprite = sprite;
            image.preserveAspect = true;
            if (at == chosen)
                Kit.Border(box, 2f, Color.white);
            return box;
        }

        private void Toggle()
        {
            bool open = !Wide;
            Saved.IconAcross = open ? WideAcross : LeastAcross;
            Saved.IconRows = open ? WideRows : 5;
            Fit();
            Layout.Save();
        }

        private void Move(Vector2 by) => Put(window.anchoredPosition + by);

        private void Put(Vector2 at)
        {
            var size = canvas.rect.size;
            window.anchoredPosition = new Vector2(Mathf.Clamp(at.x, 0f, Mathf.Max(0f, size.x - window.sizeDelta.x)), Mathf.Clamp(at.y, Mathf.Min(0f, window.sizeDelta.y - size.y), 0f));
        }

        private void Resize(Vector2 by)
        {
            want += new Vector2(by.x, -by.y);
            int across = Mathf.Clamp(Mathf.RoundToInt(want.x / Step), LeastAcross, MostAcross), rows = Mathf.Clamp(Mathf.RoundToInt(want.y / Step), LeastRows, MostRows);
            if (across == Saved.IconAcross && rows == Saved.IconRows)
                return;
            var kept = want;
            Saved.IconAcross = across;
            Saved.IconRows = rows;
            Fit();
            want = kept;
            Kit.Tick();
        }

        private void Fit()
        {
            Saved.IconAcross = Mathf.Clamp(Saved.IconAcross, LeastAcross, MostAcross);
            Saved.IconRows = Mathf.Clamp(Saved.IconRows, LeastRows, MostRows);
            want = new Vector2(Saved.IconAcross, Saved.IconRows) * Step;
            window.sizeDelta = Size;
            Put(window.anchoredPosition);
            float y = 0f;
            if (firstLabel != null)
            {
                y = Under(firstLabel, y);
                y = Lay(pictures, y);
                y = Under(secondLabel, y);
            }
            y = Lay(icons, y);
            content.sizeDelta = new Vector2(content.sizeDelta.x, y);
            more.text = Wide ? Kit.T("Свернуть", "Show less") : Kit.T("Раскрыть", "Show more");
        }

        private static float Under(RectTransform label, float y)
        {
            Kit.TopLeft(label, 0f, y, LeastAcross * Step, Label - 5f);
            return y + Label;
        }

        private static float Lay(List<RectTransform> list, float y)
        {
            int across = Saved.IconAcross;
            for (int i = 0; i < list.Count; i++)
                Kit.TopLeft(list[i], i % across * Step, y + i / across * Step, Cell, Cell);
            return y + (list.Count + across - 1) / across * Step;
        }
    }
}
