using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeSwitcher.Runtime;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeSwitcher.Modes
{
    internal static class LinkTiles
    {
        private const string DiscordUrl = "https://discord.gg/yXhyhTtuYZ";
        private const string ModsUrl = "https://deswitchstudio.com/mods";
        private const int Side = 72;

        private static readonly string[] DiscordHalf =
        {
            "..................##........",
            "..............#######.......",
            "...........##########.......",
            ".........###################",
            "........####################",
            ".......#####################",
            ".......#####################",
            "......######################",
            "......######################",
            ".....#######################",
            ".....#######################",
            "....########################",
            "....########################",
            "...#########################",
            "...#########################",
            "...#########################",
            "..##########################",
            "..##########################",
            "..###############....#######",
            ".##############.......######",
            ".##############........#####",
            ".#############.........#####",
            ".#############..........####",
            ".#############..........####",
            "##############..........####",
            "##############.........#####",
            "##############.........#####",
            "###############.......######",
            "################.....#######",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "############################",
            "#############...############",
            ".#############....##########",
            "...#############.......#####",
            "....#############...........",
            "......###########...........",
            "........########............",
            "..........#####.............",
            ".............##.............",
        };

        private static readonly string[] SwitchRows =
        {
            ".############.",
            "##..........##",
            "#.......#####.",
            "#......######.",
            "#......######.",
            "#.......#####.",
            "##..........##",
            ".############.",
        };

        private static readonly List<GameObject> tiles = new List<GameObject>();
        private static Sprite discord, mods;
        private static bool on = true;
        private static string search;

        private static string OffFile => Path.Combine(Bootstrap.HomeDir, "links-off.txt");

        public static bool On => on;

        public static int Count => tiles.Count(t => t != null);

        public static void Create(CatalogBehaviour catalog)
        {
            foreach (var old in tiles)
                if (old != null)
                    UnityEngine.Object.Destroy(old);
            tiles.Clear();
            on = !File.Exists(OffFile);

            if (discord == null)
                discord = Draw(DiscordHalf.Select(r => r + new string(r.Reverse().ToArray())).ToArray(), 1, new Color32(88, 101, 242, 255));
            if (mods == null)
                mods = Draw(SwitchRows, 4, new Color32(241, 184, 75, 255));

            bool ru = Bootstrap.Ru;
            Add(catalog, "Discord", ru ? "Discord-сервер deSwitch Studio" : "deSwitch Studio Discord server", DiscordUrl,
                ru ? "Открыть наш Discord в браузере?" : "Open our Discord in the browser?", discord);
            Add(catalog, ru ? "Скачать моды" : "Get mods", "deswitchstudio.com", ModsUrl,
                ru ? "Открыть сайт с модами в браузере?" : "Open the mods website in the browser?", mods);

            for (int i = 0; i < tiles.Count; i++)
                tiles[i].transform.SetSiblingIndex(i);
            ShowFor(catalog);
        }

        public static void Switch(CatalogBehaviour catalog, bool show)
        {
            try
            {
                if (show)
                    File.Delete(OffFile);
                else
                    File.WriteAllText(OffFile, "");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.Warn("Link tiles setting not saved: " + e.Message);
            }
            on = show;
            Again(catalog);
        }

        public static void Follow(CatalogBehaviour catalog)
        {
            if (on != File.Exists(OffFile))
                return;
            on = !on;
            Again(catalog);
        }

        private static void Again(CatalogBehaviour catalog)
        {
            if (string.IsNullOrEmpty(search))
                ShowFor(catalog);
            else
                Filter(search);
        }

        public static void ShowFor(CatalogBehaviour catalog)
        {
            search = null;
            bool first = catalog.Catalog.Categories.Length > 0 && catalog.SelectedCategory == catalog.Catalog.Categories[0];
            foreach (var tile in tiles)
                if (tile != null)
                    tile.SetActive(on && first);
        }

        public static void Filter(string filter)
        {
            search = filter;
            foreach (var tile in tiles)
                if (tile != null)
                    tile.SetActive(on && tile.name.IndexOf(filter ?? "", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static void Add(CatalogBehaviour catalog, string name, string description, string url, string question, Sprite sprite)
        {
            var tile = UnityEngine.Object.Instantiate(catalog.ItemButtonPrefab, catalog.ItemContainer);
            tiles.Add(tile);
            tile.name = name;
            var item = tile.GetComponentInChildren<ItemButtonBehaviour>();
            item.enabled = false;
            item.CatalogBehaviour = catalog;
            foreach (var extra in new[] { item.Incompatible?.gameObject, item.RemoveButton?.gameObject, item.PublishButton?.gameObject, item.WorkshopButton, item.InfoButton })
                if (extra != null)
                    extra.SetActive(false);
            item.GetComponent<Image>().sprite = sprite;
            foreach (var tip in item.GetComponentsInChildren<HasTooltipBehaviour>())
            {
                tip.TooltipText = catalog.TooltipText;
                tip.Text = "<b>" + name + "</b>" + Environment.NewLine + description;
            }
            var label = tile.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
                label.text = name;
            var click = item.gameObject.AddComponent<LinkTile>();
            click.Url = url;
            click.Question = question;
        }

        private static Sprite Draw(string[] rows, int scale, Color32 fill)
        {
            int w = rows[0].Length, h = rows.Length;
            var pixels = new Color32[Side * Side];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(0, 0, 0, 255);
            int left = (Side - w * scale) / 2, top = (Side - h * scale) / 2;
            for (int y = 0; y < h * scale; y++)
                for (int x = 0; x < w * scale; x++)
                    if (rows[y / scale][x / scale] == '#')
                        pixels[(Side - 1 - top - y) * Side + left + x] = fill;
            var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, Side, Side), new Vector2(0.5f, 0.5f), 72f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }

    internal sealed class LinkTile : MonoBehaviour, IPointerDownHandler
    {
        public string Url, Question;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (DialogBox.IsAnyDialogboxOpen)
                return;
            string url = Url;
            DialogBoxManager.Dialog(Question,
                new DialogButton(Bootstrap.Ru ? "Открыть" : "Open", true, () => Application.OpenURL(url)),
                new DialogButton(Bootstrap.Ru ? "Отмена" : "Cancel", true));
        }
    }
}
