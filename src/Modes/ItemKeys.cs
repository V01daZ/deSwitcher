using System;
using System.Collections.Generic;
using System.Linq;
using DeSwitcher.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeSwitcher.Modes
{
    internal sealed class ItemKeys : MonoBehaviour
    {
        private static ItemKeys instance;
        private static readonly KeyCode[] Allowed = Enumerable.Range((int)KeyCode.A, 26).Concat(Enumerable.Range((int)KeyCode.Alpha0, 10))
            .Concat(Enumerable.Range((int)KeyCode.Keypad0, 10)).Concat(Enumerable.Range((int)KeyCode.F1, 12)).Select(k => (KeyCode)k)
            .Concat(new[] { KeyCode.Comma, KeyCode.Period, KeyCode.Slash, KeyCode.Semicolon, KeyCode.Quote, KeyCode.LeftBracket, KeyCode.RightBracket, KeyCode.Backslash, KeyCode.Minus, KeyCode.Equals, KeyCode.Insert, KeyCode.Home, KeyCode.End, KeyCode.PageUp, KeyCode.PageDown })
            .ToArray();

        private CatalogBehaviour catalog;
        private RectTransform canvas, popup;
        private string waiting;
        private readonly List<KeyValuePair<KeyCode, string>> bound = new List<KeyValuePair<KeyCode, string>>();

        private static Dictionary<string, string> Saved => Layout.Current.Keys;

        public static void Mark(CatalogBehaviour catalog)
        {
            if (instance == null || instance.catalog != catalog)
            {
                instance = catalog.gameObject.AddComponent<ItemKeys>();
                instance.catalog = catalog;
                instance.canvas = (RectTransform)catalog.GetComponentInParent<Canvas>().rootCanvas.transform;
                Kit.Learn(catalog.TooltipText, null);
                instance.Read();
            }
            foreach (var button in catalog.Items)
                if (button != null && button.Item != null)
                    (button.GetComponent<KeyTile>() ?? button.gameObject.AddComponent<KeyTile>()).Attach(button.Item.name);
        }

        private void Read()
        {
            bound.Clear();
            foreach (var pair in Saved)
                if (Enum.TryParse(pair.Key, out KeyCode key))
                    bound.Add(new KeyValuePair<KeyCode, string>(key, pair.Value));
        }

        public static string KeyOf(string item)
        {
            var pair = Saved.FirstOrDefault(p => p.Value == item);
            return pair.Key == null || !Enum.TryParse(pair.Key, out KeyCode key) ? null : Show(key);
        }

        private static string Show(KeyCode key)
        {
            string name = key.ToString();
            if (name.StartsWith("Alpha"))
                return name.Substring(5);
            if (name.StartsWith("Keypad"))
                return "Num " + name.Substring(6);
            switch (key)
            {
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Quote: return "'";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                default: return name;
            }
        }

        public static void Open(string item)
        {
            if (instance != null)
                instance.OpenFor(item);
        }

        public static void Ask(string item)
        {
            if (instance != null && item != null && instance.waiting == null)
                instance.Listen(item);
        }

        public static void Clear(string item)
        {
            if (instance == null || item == null)
                return;
            Forget(item);
            instance.Changed();
        }

        private void OpenFor(string item)
        {
            if (waiting != null)
                return;
            Close();
            string key = KeyOf(item);
            var lines = new List<KeyValuePair<string, Action>>
            {
                new KeyValuePair<string, Action>(key == null ? Kit.T("Назначить клавишу", "Set a key") : Kit.T("Сменить клавишу", "Change the key") + " (" + key + ")", () => Listen(item))
            };
            if (key != null)
                lines.Add(new KeyValuePair<string, Action>(Kit.T("Убрать клавишу", "Remove the key"), () =>
                {
                    Close();
                    Clear(item);
                }));
            popup = Popup.Create(canvas, Kit.Safe(item), 440f, lines);
        }

        private void Listen(string item)
        {
            Close();
            waiting = item;
            popup = Popup.Create(canvas, Kit.T("Нажмите клавишу, Esc - отмена", "Press a key, Esc to cancel"), 760f, new KeyValuePair<string, Action>[0]);
        }

        private void Close()
        {
            if (popup != null)
                Destroy(popup.gameObject);
            popup = null;
        }

        private void Stop()
        {
            Close();
            waiting = null;
        }

        private static void Forget(string item)
        {
            foreach (string key in Saved.Where(p => p.Value == item).Select(p => p.Key).ToList())
                Saved.Remove(key);
        }

        private void Changed()
        {
            Layout.Save();
            Read();
            foreach (var tile in catalog.ItemContainer.GetComponentsInChildren<KeyTile>(true))
                tile.Refresh();
            Details.Refresh();
        }

        private static readonly IReadOnlyDictionary<string, InputAction> own = (IReadOnlyDictionary<string, InputAction>)HarmonyLib.AccessTools.Field(typeof(InputSystem), "Defaults")?.GetValue(null);

        private static string UsedBy(KeyCode key, bool byGame)
        {
            foreach (var action in InputSystem.Actions)
                if (action.Value.Key == key && action.Value.SecondaryKey == KeyCode.None && action.Value.Universe != ActionUniverse.MapEditor && (own == null || own.ContainsKey(action.Key)) == byGame)
                    return action.Value.Name;
            return null;
        }

        private void Update()
        {
            if (waiting != null)
            {
                Capture();
                return;
            }
            if (Popup.Leaves(popup, canvas))
                Close();
            if (bound.Count == 0 || !Input.anyKeyDown || DialogBox.IsAnyDialogboxOpen || Global.ActiveUiBlock || Global.main.GetPausedMenu() || TriggerEditorBehaviour.IsBeingEdited || Typing())
                return;
            foreach (var pair in bound)
            {
                if (!Input.GetKeyDown(pair.Key))
                    continue;
                var item = catalog.GetSpawnable(pair.Value);
                if (item == null)
                {
                    NotificationControllerBehaviour.Show(Kit.T("Предмета нет в игре: ", "This item is not in the game: ") + Kit.Safe(pair.Value));
                    return;
                }
                catalog.SetItem(item);
                Kit.Blip();
                return;
            }
        }

        private static bool Typing()
        {
            var at = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (at == null)
                return false;
            var field = at.GetComponent<TMP_InputField>();
            var plain = at.GetComponent<UnityEngine.UI.InputField>();
            return field != null && field.isFocused || plain != null && plain.isFocused;
        }

        private void Capture()
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Global.main.GetPausedMenu())
            {
                Stop();
                return;
            }
            if (!Input.anyKeyDown)
                return;
            foreach (var key in Allowed)
            {
                if (!Input.GetKeyDown(key))
                    continue;
                string user = UsedBy(key, true);
                if (user != null)
                {
                    Kit.Warn();
                    popup.Find("title").GetComponent<TextMeshProUGUI>().text = Show(key) + Kit.T(" занята игрой: ", " is used by the game: ") + Kit.Safe(user);
                    return;
                }
                Forget(waiting);
                Saved[key.ToString()] = waiting;
                Kit.Blip();
                Stop();
                Changed();
                string mod = UsedBy(key, false);
                if (mod != null)
                    NotificationControllerBehaviour.Show(Show(key) + Kit.T(" назначена. Её же слушает мод: ", " is set. A mod listens to it too: ") + Kit.Safe(mod));
                return;
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }
    }

    internal sealed class KeyTile : MonoBehaviour, IPointerDownHandler
    {
        private string item;
        private RectTransform label;

        public void Attach(string name)
        {
            item = name;
            Refresh();
        }

        public void Refresh()
        {
            if (label != null)
                Destroy(label.gameObject);
            label = null;
            string key = ItemKeys.KeyOf(item);
            if (key == null)
                return;
            label = Kit.Box(transform, "key", Vector2.one, Vector2.one, Vector2.zero, Vector2.zero);
            label.pivot = Vector2.one;
            Kit.Paint(label, Color.black, false);
            var text = Kit.Text(Kit.Fill(label, "text"), key, 24f, Color.white, TextAlignmentOptions.Center, true);
            text.enableWordWrapping = false;
            label.sizeDelta = new Vector2(Mathf.Max(34f, text.GetPreferredValues(key).x + 14f), 34f);
            label.anchoredPosition = Vector2.zero;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Right && !DialogBox.IsAnyDialogboxOpen)
                ItemKeys.Open(item);
        }
    }
}
