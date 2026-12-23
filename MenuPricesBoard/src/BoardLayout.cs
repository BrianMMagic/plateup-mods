using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kitchen;
using Kitchen.Modules;
using UnityEngine;

namespace MenuPrices.Live
{
    /// <summary>
    /// Contents of the Menu Prices Board page: food pictures with name and price, today's menu
    /// or every item. Click a row to pick it, then change its price with the selector above.
    /// Live-reloaded: see BoardHost in MenuPrices. State here resets when a new build loads.
    /// </summary>
    public static class BoardLayout
    {
        private const int Columns = 5;
        private const int PerPage = Columns * 3;

        private static bool _showAll;
        private static int _page;
        private static int _selectedId;
        private static bool _focusPrice;

        public static void Build(IBoardPage page)
        {
            page.AddLabel("Menu Prices Board");

            bool hasToday = PriceBoardMenu.TodaysMenu.Count > 0;
            bool showAll = _showAll || !hasToday;
            if (hasToday)
            {
                Option<bool> filter = new Option<bool>(new List<bool> { false, true }, showAll,
                    new List<string> { "Showing: today's menu", "Showing: all items" });
                filter.OnChanged += (_, value) =>
                {
                    _showAll = value;
                    _page = 0;
                    page.Reopen();
                };
                page.AddSelect(filter);
            }

            float[] multValues = MultiplierValues(Config.Multiplier);
            Option<float> mult = new Option<float>(multValues.ToList(), Config.Multiplier,
                multValues.Select(v => "All prices: " + v.ToString("0.##", CultureInfo.InvariantCulture) + "x").ToList());
            mult.OnChanged += (_, value) =>
            {
                Config.SetMultiplier(value);
                PriceMenu.SyncFromConfigSafe();
                page.Reopen(); // row prices change with the multiplier
            };
            page.AddSelect(mult);

            List<PriceApplier.MenuEntry> items = Items(showAll);
            if (items.Count == 0)
            {
                page.AddInfo("No menu items found.");
                AddBackButton(page);
                return;
            }

            if (!items.Any(e => e.Item.ID == _selectedId))
                _selectedId = items[0].Item.ID;
            PriceApplier.MenuEntry selected = items.First(e => e.Item.ID == _selectedId);

            page.New<SpacerElement>(true);
            page.AddLabel($"{Name(selected)}  (normal {selected.OriginalReward})");
            int current = Config.GetItemPrice(selected.Item.ID);
            int[] values = PriceMenu.PriceValues(current);
            int selectedId = selected.Item.ID;
            Option<int> price = new Option<int>(values.ToList(), current,
                values.Select(v => v < 0 ? $"Default ({Effective(selected, -1)} coins)" : $"{v} coins").ToList());
            price.OnChanged += (_, value) =>
            {
                Config.SetItemPrice(selectedId, value);
                PriceMenu.SyncFromConfigSafe();
                _focusPrice = true;
                page.Reopen();
            };
            SelectElement priceSelect = page.AddSelect(price);

            AddRows(page, items);
            AddBackButton(page);

            // After picking a picture (or changing a price), keep the price selector focused so
            // left/right (or its arrows) change the price straight away.
            if (_focusPrice)
            {
                _focusPrice = false;
                try { page.List.Select(priceSelect); }
                catch (Exception e) { Debug.LogWarning($"[MenuPrices] Couldn't focus price: {e.Message}"); }
            }
        }

        private static void AddRows(IBoardPage page, List<PriceApplier.MenuEntry> items)
        {
            // Measure one tile first, so the rows match the game's tile size.
            GridMenuElement probe = page.New<GridMenuElement>(false);
            Bounds tileBounds = probe.BoundingBox;
            probe.Destroy();

            ModuleList list = page.List;
            float width = Mathf.Max(list.BoundingBox.size.x, 1f);
            float tileW = Mathf.Max(tileBounds.size.x, 0.1f);
            float tileH = Mathf.Max(tileBounds.size.y, 0.1f);
            float gap = tileH * 0.15f;

            int pageCount = (items.Count + PerPage - 1) / PerPage;
            _page = Mathf.Clamp(_page, 0, pageCount - 1);
            if (pageCount > 1)
            {
                List<int> pages = Enumerable.Range(0, pageCount).ToList();
                Option<int> pageOption = new Option<int>(pages, _page,
                    pages.Select(p => $"Page {p + 1} of {pageCount} ({items.Count} items)").ToList());
                pageOption.OnChanged += (_, value) =>
                {
                    _page = value;
                    page.Reopen();
                };
                page.AddSelect(pageOption);
            }
            else
            {
                page.New<SpacerElement>(true);
            }

            // Grid of pictures, each with a coin and its price underneath.
            // Clicking a picture picks it for the price selector above.
            List<PriceApplier.MenuEntry> pageItems = items.Skip(_page * PerPage).Take(PerPage).ToList();
            float colGap = tileW * 0.35f;
            float labelH = tileH * 0.45f;
            float top = list.BoundingBox.min.y - gap - tileH / 2f;
            for (int i = 0; i < pageItems.Count; i++)
            {
                PriceApplier.MenuEntry entry = pageItems[i];
                int id = entry.Item.ID;
                int row = i / Columns;
                int col = i % Columns;
                int inRow = Mathf.Min(Columns, pageItems.Count - row * Columns);
                float x = (col - (inRow - 1) / 2f) * (tileW + colGap);
                float y = top - row * (tileH + labelH + gap);

                GridMenuElement tile = page.New<GridMenuElement>(true);
                Place(list, tile, new Vector2(x, y));
                Texture2D picture = Picture(entry);
                if (picture != null) tile.Set(picture);
                tile.OnActivate += () => Select(page, id);

                LabelElement label = page.New<LabelElement>(true);
                // Size box = picture width, so the menu's panel isn't stretched by the label.
                label.SetSize(tileW + colGap, labelH);
                string colour = id == _selectedId ? "#FFD700" : "#FFFFFF";
                label.SetLabel($"<sprite name=\"coin\" color=#FF9800> <color={colour}>{Effective(entry, Config.GetItemPrice(id))}</color>");
                Place(list, label, new Vector2(x, y - tileH / 2f - labelH / 2f));
                CentreText(label, list, new Vector2(x, y - tileH / 2f - labelH / 2f));
            }
            Debug.Log($"[MenuPrices] Board grid: tile {tileW:0.00}x{tileH:0.00}, menu width {width:0.00}.");
        }

        /// <summary>Move a module the list already placed, and keep the list's own record in step.</summary>
        private static void Place(ModuleList list, Element element, Vector2 position)
        {
            element.Position = position;
            foreach (ModuleInstance instance in list.Modules)
            {
                if (ReferenceEquals(instance.Module, element))
                    instance.Position = position;
            }
        }

        /// <summary>
        /// The game's label is left-aligned, wraps and sizes text to the full menu width. Make this
        /// one one line, centred under its picture, and bigger.
        /// </summary>
        private static void CentreText(LabelElement label, ModuleList list, Vector2 target)
        {
            TMPro.TMP_Text text = label.GetComponentInChildren<TMPro.TMP_Text>(true);
            if (text == null) return;
            text.enableWordWrapping = false;
            text.overflowMode = TMPro.TextOverflowModes.Overflow;
            text.enableAutoSizing = false;
            text.fontSize *= 1.6f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.ForceMeshUpdate();

            // Shift the label so the drawn text's centre sits on the target point.
            Bounds b = text.textBounds;
            Vector3 world = text.transform.TransformPoint(b.center);
            Vector3 local = label.transform.parent != null ? label.transform.parent.InverseTransformPoint(world) : world;
            Vector2 offset = new Vector2(target.x - local.x, target.y - local.y);
            Place(list, label, label.Position + offset);
        }

        private static void Select(IBoardPage page, int id)
        {
            _selectedId = id;
            _focusPrice = true;
            page.Reopen();
        }

        private static Texture2D Picture(PriceApplier.MenuEntry entry)
        {
            try
            {
                return entry.Item.Prefab != null ? PrefabSnapshot.GetItemSnapshot(entry.Item.Prefab) : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MenuPrices] No picture for {entry.Item.name}: {e.Message}");
                return null;
            }
        }

        private static List<PriceApplier.MenuEntry> Items(bool showAll)
        {
            HashSet<int> seen = new HashSet<int>();
            List<PriceApplier.MenuEntry> list = new List<PriceApplier.MenuEntry>();
            foreach (var dish in PriceApplier.Dishes)
            {
                foreach (var entry in dish.Items)
                {
                    if (!showAll && !PriceBoardMenu.TodaysMenu.Contains(entry.Item.ID)) continue;
                    if (seen.Add(entry.Item.ID)) list.Add(entry);
                }
            }
            return list.OrderBy(Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Coins the item pays now: its custom price, or normal price times the multiplier.</summary>
        private static int Effective(PriceApplier.MenuEntry entry, int custom) =>
            custom >= 0 ? custom : Math.Max(0, Mathf.RoundToInt(entry.OriginalReward * Config.Multiplier));

        private static string Name(PriceApplier.MenuEntry entry) => PriceMenu.Clean(entry.Item.name);

        private static float[] MultiplierValues(float current)
        {
            var list = new List<float> { 0.25f, 0.5f, 0.75f, 1f, 1.25f, 1.5f, 1.75f, 2f, 2.5f, 3f, 4f, 5f, 7.5f, 10f };
            if (!list.Any(v => Mathf.Approximately(v, current))) list.Add(current);
            return list.OrderBy(v => v).ToArray();
        }

        private static void AddBackButton(IBoardPage page)
        {
            page.New<SpacerElement>(true);
            page.AddButton(page.BackLabel, page.Back);
        }
    }
}
