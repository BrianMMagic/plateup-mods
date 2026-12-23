using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kitchen;
using Kitchen.Modules;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// "Menu Prices Board" page: a grid of food pictures (the game's own picture tiles, the ones
    /// the outfit picker uses) with the coin price under each. Click a picture, then change its
    /// price with the selector above the grid. Shows today's menu during a run, or every item.
    /// The page is rebuilt from the static state below each time it opens.
    /// </summary>
    public class PriceBoardMenu : Menu<MenuAction>
    {
        private const int Rows = 2;

        private static bool _showAll;
        private static int _page;
        private static int _selectedId;

        /// <summary>Item IDs on the current run's menu; filled by <see cref="TrackTodaysMenu"/>.</summary>
        internal static readonly HashSet<int> TodaysMenu = new HashSet<int>();

        public PriceBoardMenu(Transform container, ModuleList module_list) : base(container, module_list) { }

        public override void Setup(int player_id)
        {
            AddLabel("Menu Prices Board");

            if (Session.HostIdentifier != 0)
            {
                AddInfo("Only the host can change prices. The host's prices apply to everyone.");
                AddBackButton();
                return;
            }

            bool hasToday = TodaysMenu.Count > 0;
            bool showAll = _showAll || !hasToday;
            if (hasToday)
            {
                Option<bool> filter = new Option<bool>(new List<bool> { false, true }, showAll,
                    new List<string> { "Showing: today's menu", "Showing: all items" });
                filter.OnChanged += (_, value) =>
                {
                    _showAll = value;
                    _page = 0;
                    Reopen();
                };
                AddSelect(filter);
            }

            float[] multValues = MultiplierValues(Config.Multiplier);
            Option<float> mult = new Option<float>(multValues.ToList(), Config.Multiplier,
                multValues.Select(v => "All prices: " + v.ToString("0.##", CultureInfo.InvariantCulture) + "x").ToList());
            mult.OnChanged += (_, value) =>
            {
                Config.SetMultiplier(value);
                PriceMenu.SyncFromConfigSafe();
                Reopen(); // tile prices change with the multiplier
            };
            AddSelect(mult);

            List<PriceApplier.MenuEntry> items = Items(showAll);
            if (items.Count == 0)
            {
                AddInfo("No menu items found.");
                AddBackButton();
                return;
            }

            if (!items.Any(e => e.Item.ID == _selectedId))
                _selectedId = items[0].Item.ID;
            PriceApplier.MenuEntry selected = items.First(e => e.Item.ID == _selectedId);

            New<SpacerElement>(true);
            AddLabel($"{Name(selected)}  (normal {selected.OriginalReward})");
            int current = Config.GetItemPrice(selected.Item.ID);
            int[] values = PriceMenu.PriceValues(current);
            int selectedId = selected.Item.ID;
            Option<int> price = new Option<int>(values.ToList(), current,
                values.Select(v => v < 0 ? $"Default ({Effective(selected, -1)} coins)" : $"{v} coins").ToList());
            price.OnChanged += (_, value) =>
            {
                Config.SetItemPrice(selectedId, value);
                PriceMenu.SyncFromConfigSafe();
                Reopen();
            };
            AddSelect(price);

            // Picture grid. If the game's tile can't be made here, fall back to a plain list.
            try
            {
                AddGrid(items);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MenuPrices] Picture grid unavailable ({e.GetType().Name}: {e.Message}); showing a list.");
                foreach (var entry in items.Take(8))
                {
                    int id = entry.Item.ID;
                    AddButton($"{Name(entry)}: {Effective(entry, Config.GetItemPrice(id))} coins", _ => Select(id), 0, 0.75f, 0.1f);
                }
            }

            AddBackButton();
        }

        private void AddGrid(List<PriceApplier.MenuEntry> items)
        {
            // Measure one tile first, so the grid matches the game's tile size.
            GridMenuElement probe = New<GridMenuElement>(false);
            Bounds tileBounds = probe.BoundingBox;
            probe.Destroy();

            float width = Mathf.Max(ModuleList.BoundingBox.size.x, 1f);
            float tileW = Mathf.Max(tileBounds.size.x, 0.1f);
            float tileH = Mathf.Max(tileBounds.size.y, 0.1f);
            float gap = tileW * 0.12f;
            int cols = Mathf.Clamp(Mathf.FloorToInt((width * 1.4f + gap) / (tileW + gap)), 3, 6);
            int perPage = cols * Rows;

            int pageCount = (items.Count + perPage - 1) / perPage;
            _page = Mathf.Clamp(_page, 0, pageCount - 1);
            if (pageCount > 1)
            {
                List<int> pages = Enumerable.Range(0, pageCount).ToList();
                Option<int> pageOption = new Option<int>(pages, _page,
                    pages.Select(p => $"Page {p + 1} of {pageCount} ({items.Count} items)").ToList());
                pageOption.OnChanged += (_, value) =>
                {
                    _page = value;
                    Reopen();
                };
                AddSelect(pageOption);
            }
            else
            {
                New<SpacerElement>(true);
            }

            List<PriceApplier.MenuEntry> pageItems = items.Skip(_page * perPage).Take(perPage).ToList();
            float labelH = tileH * 0.45f;
            float top = ModuleList.BoundingBox.min.y - gap - tileH / 2f;
            Debug.Log($"[MenuPrices] Board grid: tile {tileW:0.00}x{tileH:0.00}, menu width {width:0.00}, {cols} columns, {pageItems.Count} on page.");

            for (int i = 0; i < pageItems.Count; i++)
            {
                PriceApplier.MenuEntry entry = pageItems[i];
                int id = entry.Item.ID;
                int row = i / cols;
                int col = i % cols;
                int inRow = Mathf.Min(cols, pageItems.Count - row * cols);
                float x = (col - (inRow - 1) / 2f) * (tileW + gap);
                float y = top - row * (tileH + labelH + gap);

                GridMenuElement tile = New<GridMenuElement>(true);
                Place(tile, new Vector2(x, y));
                Texture2D picture = Picture(entry);
                if (picture != null) tile.Set(picture);
                tile.OnActivate += () => Select(id);

                LabelElement label = New<LabelElement>(true);
                label.SetSize(tileW + gap * 0.8f, labelH);
                string name = Name(entry);
                string priceText = $"{Effective(entry, Config.GetItemPrice(id))} coins";
                label.SetLabel(id == _selectedId ? $"> {name} <\n{priceText}" : $"{name}\n{priceText}");
                Place(label, new Vector2(x, y - tileH / 2f - labelH / 2f));
            }
        }

        /// <summary>Move a module the list already placed, and keep the list's own record in step.</summary>
        private void Place(Element element, Vector2 position)
        {
            element.Position = position;
            foreach (ModuleInstance instance in ModuleList.Modules)
            {
                if (ReferenceEquals(instance.Module, element))
                    instance.Position = position;
            }
        }

        private void Select(int id)
        {
            _selectedId = id;
            Reopen();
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
                    if (!showAll && !TodaysMenu.Contains(entry.Item.ID)) continue;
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

        private void AddBackButton()
        {
            New<SpacerElement>(true);
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }

        private void Reopen() => RequestSubMenu(typeof(PriceBoardMenu), skip_stack: true);
    }

    /// <summary>Keeps <see cref="PriceBoardMenu.TodaysMenu"/> in step with the run's menu items.</summary>
    public class TrackTodaysMenu : GenericSystemBase, KitchenMods.IModSystem
    {
        private Unity.Entities.EntityQuery _menuItems;
        private float _next;

        protected override void Initialise()
        {
            base.Initialise();
            _menuItems = GetEntityQuery(typeof(CMenuItem));
        }

        protected override void OnUpdate()
        {
            if (UnityEngine.Time.realtimeSinceStartup < _next) return;
            _next = UnityEngine.Time.realtimeSinceStartup + 1f;

            PriceBoardMenu.TodaysMenu.Clear();
            using (var items = _menuItems.ToComponentDataArray<CMenuItem>(Unity.Collections.Allocator.Temp))
            {
                foreach (CMenuItem item in items)
                    PriceBoardMenu.TodaysMenu.Add(item.Item);
            }
        }
    }
}
