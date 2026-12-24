using System;
using System.Linq;
using DeSwitcher.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal static class Kit
    {
        public static readonly Color Panel = new Color(0f, 0f, 0f, 0.33f);
        public static readonly Color PanelHover = new Color(0f, 0f, 0f, 0.5f);
        public static readonly Color Faint = new Color(0f, 0f, 0f, 0.18f);
        public static readonly Color Line = new Color(1f, 1f, 1f, 0.28f);
        public static readonly Color Handle = Hex(0x737373);
        public static readonly Color Dim = new Color(1f, 1f, 1f, 0.42f);
        public static readonly Color Green = Hex(0x5AFF23);
        public static readonly Color Orange = Hex(0xFF9423);
        public static readonly Color Yellow = Hex(0xFFD93B);
        public static readonly Color Red = Hex(0xFF2323);
        public static readonly Color Violet = Hex(0x8D2BFF);
        public const string DimTag = "<alpha=#6B>";
        public const string FullTag = "<alpha=#FF>";

        private static TMP_FontAsset font, mono;
        private static Material fontMaterial, monoMaterial;
        private static Sprite cross;

        public static bool Ready => font != null;

        public static void Learn(TMP_Text plain, TMP_Text status)
        {
            if (plain != null)
            {
                font = plain.font;
                fontMaterial = plain.fontSharedMaterial;
            }
            if (status != null)
            {
                mono = status.font;
                monoMaterial = status.fontSharedMaterial;
            }
        }

        public static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        public static Sprite Cross
        {
            get
            {
                if (cross == null)
                    cross = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s => s.name == "Delete");
                return cross;
            }
        }

        public static RectTransform Box(Transform parent, string name, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.gameObject.layer = parent.gameObject.layer;
            rt.SetParent(parent, false);
            Place(rt, min, max, offsetMin, offsetMax);
            return rt;
        }

        public static RectTransform Fill(Transform parent, string name) => Box(parent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        public static void Place(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        public static void TopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        public static Image Paint(RectTransform rt, Color color, bool solid = true)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = solid;
            return image;
        }

        public static TextMeshProUGUI Text(RectTransform rt, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, bool bold = false)
        {
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSharedMaterial = fontMaterial;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        public static TextMeshProUGUI OneLine(RectTransform rt, string text, float size, Color color, bool bold = false)
        {
            var label = Text(rt, text, size, color, TextAlignmentOptions.Left, bold);
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        public static RectTransform Chip(Transform parent, string text, Color color, float height, float size, float minWidth)
        {
            var rt = Box(parent, "status", Vector2.one, Vector2.one, Vector2.zero, Vector2.zero);
            rt.pivot = Vector2.one;
            Paint(rt, Color.black, false);
            var label = Text(Fill(rt, "text"), text, size, color, TextAlignmentOptions.Center);
            label.enableWordWrapping = false;
            if (mono != null)
            {
                label.font = mono;
                label.fontSharedMaterial = monoMaterial;
            }
            float width = Mathf.Max(minWidth, label.GetPreferredValues(text).x + size);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        public static void Border(RectTransform rt, float width, Color color)
        {
            Paint(Box(rt, "top", new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -width), Vector2.zero), color, false);
            Paint(Box(rt, "bottom", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, width)), color, false);
            Paint(Box(rt, "left", Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, width), new Vector2(width, -width)), color, false);
            Paint(Box(rt, "right", new Vector2(1f, 0f), Vector2.one, new Vector2(-width, width), new Vector2(0f, -width)), color, false);
        }

        public static Button Button(Transform parent, GameObject source, string text, float size, Action click)
        {
            var go = UnityEngine.Object.Instantiate(source, parent);
            go.name = text;
            go.SetActive(true);
            foreach (var extra in go.GetComponents<MonoBehaviour>())
                if (!(extra is Button) && !(extra is Graphic) && !(extra is LayoutElement))
                    UnityEngine.Object.DestroyImmediate(extra);
            var button = go.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => click());
            button.onClick.AddListener(Blip);
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            var label = go.GetComponentInChildren<TextMeshProUGUI>(true);
            label.text = text;
            label.enableAutoSizing = false;
            label.fontSize = size;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return button;
        }

        public static TextMeshProUGUI Push(RectTransform rt, string text, float size, Action click)
        {
            Press(rt, click);
            return Text(Fill(rt, "text"), text, size, Color.white, TextAlignmentOptions.Center, true);
        }

        public static void Press(RectTransform rt, Action click)
        {
            var image = Paint(rt, Color.white);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            var colors = button.colors;
            colors.normalColor = colors.selectedColor = Hex(0x0F0F0F);
            colors.highlightedColor = Hex(0x161616);
            colors.pressedColor = Hex(0x2D2D2D);
            colors.fadeDuration = 0f;
            button.colors = colors;
            colors.fadeDuration = 0.02f;
            button.colors = colors;
            button.onClick.AddListener(Blip);
            button.onClick.AddListener(() => click());
        }

        public static void Reset(RectTransform rt, Action click)
        {
            Paint(rt, Color.white).sprite = Cross;
            var button = rt.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = Hex(0xFF6161);
            colors.pressedColor = Hex(0x9C0000);
            button.colors = colors;
            button.onClick.AddListener(() => click());
            button.onClick.AddListener(Blip);
        }

        public static void SetText(Button button, string text) => button.GetComponentInChildren<TextMeshProUGUI>(true).text = text;

        public static void Enable(Button button, bool on)
        {
            button.interactable = on;
            button.GetComponentInChildren<TextMeshProUGUI>(true).alpha = on ? 1f : 0.35f;
        }

        public static ScrollRect Scroll(RectTransform area, out RectTransform content, float sensitivity, float pad = 0f)
        {
            const float bar = 10f, gap = 8f;
            var view = Box(area, "viewport", Vector2.zero, Vector2.one, new Vector2(pad, pad), new Vector2(-bar - gap, -pad));
            Paint(view, Color.clear);
            view.gameObject.AddComponent<RectMask2D>();
            content = Box(view, "content", new Vector2(0f, 1f), Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1f);

            var track = Box(area, "scrollbar", new Vector2(1f, 0f), Vector2.one, new Vector2(-bar, 0f), Vector2.zero);
            Paint(track, Panel);
            var slide = Fill(track, "area");
            var handle = Fill(slide, "handle");
            var image = Paint(handle, Handle);
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = image;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var colors = scrollbar.colors;
            colors.highlightedColor = Hex(0xF5F5F5);
            colors.pressedColor = Hex(0xC8C8C8);
            scrollbar.colors = colors;

            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;
            scroll.scrollSensitivity = sensitivity;
            scrollbar.value = 1f;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            return scroll;
        }

        public static void Blip()
        {
            if (UISoundBehaviour.Main != null)
                UISoundBehaviour.Main.Blip();
        }

        public static void Warn()
        {
            if (UISoundBehaviour.Main != null)
                UISoundBehaviour.Main.Warning();
        }

        public static void Tick()
        {
            if (UISoundBehaviour.Main != null)
                UISoundBehaviour.Main.Scroll();
        }

        public static string T(string ru, string en) => Bootstrap.Ru ? ru : en;

        public static string Safe(string text) => Utils.EscapeRichText(text ?? "");
    }

    internal sealed class Grip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public Action<Vector2> Moved;
        public Action Done;
        private Image image;
        private bool over, held, quiet;
        private Vector2 last;

        private static readonly Color Rest = new Color(0f, 0f, 0f, 0.33f), Over = new Color(0f, 0f, 0f, 0.8f), Held = new Color(0f, 0f, 0f, 0.9f), Hidden = new Color(0f, 0f, 0f, 0f);

        public static Grip Add(RectTransform rt, Action<Vector2> moved, Action done, bool quiet = false)
        {
            var grip = rt.gameObject.AddComponent<Grip>();
            grip.image = Kit.Paint(rt, quiet ? Hidden : Rest);
            grip.quiet = quiet;
            grip.Moved = moved;
            grip.Done = done;
            return grip;
        }

        private void Repaint() => image.color = held ? Held : over ? Over : quiet ? Hidden : Rest;

        public static bool Local(RectTransform space, PointerEventData data, out Vector2 point) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(space, data.position, data.pressEventCamera, out point);

        public void OnPointerEnter(PointerEventData data)
        {
            over = true;
            Repaint();
        }

        public void OnPointerExit(PointerEventData data)
        {
            over = false;
            Repaint();
        }

        public void OnPointerDown(PointerEventData data)
        {
            held = Local((RectTransform)GetComponentInParent<Canvas>().transform, data, out last);
            Repaint();
        }

        public void OnDrag(PointerEventData data)
        {
            if (!held || !Local((RectTransform)GetComponentInParent<Canvas>().transform, data, out var now))
                return;
            var delta = now - last;
            last = now;
            Moved(delta);
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (!held)
                return;
            held = false;
            Repaint();
            Done();
        }
    }
}
