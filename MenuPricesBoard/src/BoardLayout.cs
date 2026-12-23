using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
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
        private static bool _confirmResetAll;
        private static string _query = "";

        // Inline search typing state (see InstallSearch).
        private static bool _typing;
        private static bool _dirty;
        private static IBoardPage _typingPage;
        private static ModuleSet _typingList;
        private static ButtonElement _searchButton;
        private static bool _installed;
        private const string HarmonyId = "brian.menuprices.board.search";
        private const string HandlerKey = "MenuPrices.Board.TextHandler";

        /// <summary>
        /// While typing, the board takes the keyboard: the menu hands every key to its list first
        /// (ModuleSet.HandleInteraction) and stops if that returns true, so a prefix that claims
        /// the input keeps letters from moving the selection or closing the menu. Letters come
        /// from the Input System's text event. Done once per loaded layout build; a new build
        /// removes the previous build's patch and handler first.
        /// </summary>
        private static void InstallSearch()
        {
            if (_installed) return;
            _installed = true;
            try
            {
                var harmony = new HarmonyLib.Harmony(HarmonyId);
                HarmonyLib.Harmony.UnpatchID(HarmonyId); // the previous layout build's patch
                harmony.Patch(HarmonyLib.AccessTools.Method(typeof(ModuleSet), "HandleInteraction"),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(BoardLayout).GetMethod(nameof(HandleInteractionPrefix),
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)));

                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                if (keyboard != null)
                {
                    if (AppDomain.CurrentDomain.GetData(HandlerKey) is Action<char> old) keyboard.onTextInput -= old;
                    Action<char> handler = OnChar;
                    keyboard.onTextInput += handler;
                    AppDomain.CurrentDomain.SetData(HandlerKey, handler);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MenuPrices] Inline search unavailable: {e.Message}");
            }
        }

        private static void OnChar(char c)
        {
            if (!_typing) return;
            if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '\'')) return;
            if (_query.Length >= 20) return;
            _query += c;
            _page = 0;
            _selectedId = 0;
            _dirty = true;
        }

        private static bool HandleInteractionPrefix(ModuleSet __instance, ref bool __result)
        {
            if (!_typing) return true;
            if (_searchButton == null) { _typing = false; return true; } // board closed
            if (!ReferenceEquals(__instance, _typingList)) return true;

            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame
                    || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    _typing = false;
                    _dirty = true;
                }
                else if (keyboard.backspaceKey.wasPressedThisFrame && _query.Length > 0)
                {
                    _query = _query.Substring(0, _query.Length - 1);
                    _page = 0;
                    _selectedId = 0;
                    _dirty = true;
                }
            }

            if (_dirty)
            {
                _dirty = false;
                _typingPage?.Reopen();
            }
            __result = true; // keys are ours while typing
            return false;
        }

        public static void Build(IBoardPage page)
        {
            page.AddLabel(Title("Menu Prices"));

            // Search, typed straight into the board: click Search Items, then type.
            InstallSearch();
            _typingPage = page;
            bool searching = !string.IsNullOrEmpty(_query);
            string searchText = _typing ? $"Search: {_query}_" : searching ? $"Search: {_query}" : "Search Items";
            _searchButton = page.AddButton(searchText, () =>
            {
                _confirmResetAll = false;
                _typing = !_typing;
                page.Reopen();
            });
            _typingList = page.List;
            if (_typing)
                page.AddInfo("Type To Search. Enter Or Esc When Done.");
            else if (searching)
            {
                page.AddButton("Clear Search", () =>
                {
                    _query = "";
                    _page = 0;
                    page.Reopen();
                });
            }

            bool hasToday = PriceBoardMenu.TodaysMenu.Count > 0;
            bool showAll = _showAll || !hasToday || searching;
            if (hasToday && !searching)
            {
                Option<bool> filter = new Option<bool>(new List<bool> { false, true }, showAll,
                    new List<string> { Title("Current Menu Only"), Title("All Items") });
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
                multValues.Select(v => Title("All Prices: " + v.ToString("0.##", CultureInfo.InvariantCulture) + "x")).ToList());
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
                page.AddInfo(Title(string.IsNullOrEmpty(_query) ? "No menu items found." : "No items match."));
                AddBackButton(page);
                return;
            }

            if (!items.Any(e => e.Item.ID == _selectedId))
                _selectedId = items[0].Item.ID;
            PriceApplier.MenuEntry selected = items.First(e => e.Item.ID == _selectedId);

            page.New<SpacerElement>(true);
            page.AddLabel(Title($"{Name(selected)}  (normal {selected.OriginalReward})"));
            int current = Config.GetItemPrice(selected.Item.ID);
            int[] values = PriceMenu.PriceValues(current);
            int selectedId = selected.Item.ID;
            Option<int> price = new Option<int>(values.ToList(), current,
                values.Select(v => Title(v < 0 ? $"Default ({Effective(selected, -1)} coins)" : $"{v} coins")).ToList());
            price.OnChanged += (_, value) =>
            {
                Config.SetItemPrice(selectedId, value);
                PriceMenu.SyncFromConfigSafe();
                _focusPrice = true;
                page.Reopen();
            };
            SelectElement priceSelect = page.AddSelect(price);

            AddRows(page, items);
            AddResetButtons(page, selected);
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
                    pages.Select(p => Title($"Page {p + 1} of {pageCount} ({items.Count} items)")).ToList());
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
            float coinGap = tileH * 0.15f; // space between picture and its coin
            float top = list.BoundingBox.min.y - gap - tileH / 2f;
            for (int i = 0; i < pageItems.Count; i++)
            {
                PriceApplier.MenuEntry entry = pageItems[i];
                int id = entry.Item.ID;
                int row = i / Columns;
                int col = i % Columns;
                int inRow = Mathf.Min(Columns, pageItems.Count - row * Columns);
                float x = (col - (inRow - 1) / 2f) * (tileW + colGap);
                float y = top - row * (tileH + coinGap + labelH + gap);

                GridMenuElement tile = page.New<GridMenuElement>(true);
                Place(list, tile, new Vector2(x, y));
                Texture2D picture = Picture(entry);
                if (picture != null) tile.Set(picture);
                tile.OnActivate += () => Select(page, id);
                if (id == _selectedId) Outline(tile, tileW, tileH);

                LabelElement label = page.New<LabelElement>(true);
                // Size box = picture width, so the menu's panel isn't stretched by the label.
                label.SetSize(tileW + colGap, labelH);
                string colour = id == _selectedId ? "#FFD700" : "#FFFFFF";
                label.SetLabel($"<sprite name=\"coin\" color=#FF9800> <color={colour}>{Effective(entry, Config.GetItemPrice(id))}</color>");
                Vector2 labelAt = new Vector2(x, y - tileH / 2f - coinGap - labelH / 2f);
                Place(list, label, labelAt);
                CentreText(label, list, labelAt);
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

        /// <summary>Gold rounded outline around the picked picture.</summary>
        private static void Outline(GridMenuElement tile, float tileW, float tileH)
        {
            try
            {
                GameObject go = new GameObject("MenuPrices Outline");
                go.transform.SetParent(tile.transform, false);
                go.transform.localPosition = new Vector3(0f, 0f, -0.01f);
                Shapes.Rectangle rect = go.AddComponent<Shapes.Rectangle>();
                rect.Type = Shapes.Rectangle.RectangleType.RoundedHollow;
                rect.Width = tileW * 1.12f;
                rect.Height = tileH * 1.12f;
                rect.CornerRadius = tileW * 0.12f;
                rect.Thickness = tileW * 0.05f;
                rect.Color = new Color(1f, 0.84f, 0f);

                // Draw in the same layer/order as the tile's own shapes so it shows on the menu.
                Shapes.ShapeRenderer own = tile.GetComponentInChildren<Shapes.ShapeRenderer>(true);
                if (own != null)
                {
                    go.layer = own.gameObject.layer;
                    rect.SortingLayerID = own.SortingLayerID;
                    rect.SortingOrder = own.SortingOrder + 5;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MenuPrices] Couldn't draw outline: {e.Message}");
            }
        }

        /// <summary>Capital first letter on every word (text inside rich-text tags is left alone).</summary>
        private static string Title(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            char[] c = text.ToCharArray();
            bool start = true, inTag = false;
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == '<') inTag = true;
                if (inTag) { if (c[i] == '>') inTag = false; continue; }
                if (char.IsLetter(c[i]))
                {
                    if (start) c[i] = char.ToUpperInvariant(c[i]);
                    start = false;
                }
                else if (char.IsWhiteSpace(c[i]) || c[i] == '(' || c[i] == '-' || c[i] == '/')
                {
                    start = true;
                }
                else
                {
                    start = false; // e.g. "1x" and "today's" stay as they are
                }
            }
            return new string(c);
        }

        private static void Select(IBoardPage page, int id)
        {
            _confirmResetAll = false;
            _typing = false;
            _selectedId = id;
            _focusPrice = true;
            page.Reopen();
        }

        private static readonly Dictionary<int, Texture2D> Pictures = new Dictionary<int, Texture2D>();
        private static GameObject _itemViewPrefab;

        /// <summary>
        /// Picture of the item as served. Many items share one model (every plated fish uses
        /// "Fish - Plated") and the game fills in the parts at play time, so render it the way the
        /// game's own order icons do: the generic item view, given the item and its parts.
        /// Falls back to a plain picture of the model.
        /// </summary>
        private static Texture2D Picture(PriceApplier.MenuEntry entry)
        {
            Item item = entry.Item;
            if (Pictures.TryGetValue(item.ID, out Texture2D cached) && cached != null) return cached;

            Texture2D picture = null;
            try
            {
                GameObject view = ItemViewPrefab();
                if (view != null)
                {
                    var data = new ItemView.ViewData { ItemID = item.ID, Components = Parts(item) };
                    picture = PrefabSnapshot.GetFoodSnapshot(view, data);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MenuPrices] Full picture failed for {item.name}: {e.Message}");
            }

            if (picture == null)
            {
                try { picture = item.Prefab != null ? PrefabSnapshot.GetItemSnapshot(item.Prefab) : null; }
                catch (Exception e) { Debug.LogWarning($"[MenuPrices] No picture for {item.name}: {e.Message}"); }
            }

            Pictures[item.ID] = picture;
            return picture;
        }

        private static GameObject ItemViewPrefab()
        {
            if (_itemViewPrefab != null) return _itemViewPrefab;
            foreach (AssetDirectory dir in Resources.FindObjectsOfTypeAll<AssetDirectory>())
            {
                if (dir.ViewPrefabs != null && dir.ViewPrefabs.TryGetValue(ViewType.Item, out GameObject prefab) && prefab != null)
                {
                    _itemViewPrefab = prefab;
                    break;
                }
            }
            if (_itemViewPrefab == null) Debug.LogWarning("[MenuPrices] Item view prefab not found; using plain pictures.");
            return _itemViewPrefab;
        }

        /// <summary>The parts a finished item is made of: the first required items of each set.</summary>
        private static ItemList Parts(Item item)
        {
            var parts = new List<int>();
            if (item is ItemGroup group && group.DerivedSets != null)
            {
                foreach (ItemGroup.ItemSet set in group.DerivedSets)
                {
                    if (set.Items == null || set.OrderingOnly) continue;
                    int count = Math.Max(set.Min, set.IsMandatory ? 1 : 0);
                    for (int k = 0; k < count && k < set.Items.Count; k++)
                        if (set.Items[k] != null) parts.Add(set.Items[k].ID);
                }
            }
            return new ItemList(parts);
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
                    if (!string.IsNullOrEmpty(_query)
                        && Name(entry).IndexOf(_query, StringComparison.OrdinalIgnoreCase) < 0
                        && dish.Name.IndexOf(_query, StringComparison.OrdinalIgnoreCase) < 0) continue;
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

        private static void AddResetButtons(IBoardPage page, PriceApplier.MenuEntry selected)
        {
            page.New<SpacerElement>(true);
            int id = selected.Item.ID;
            if (Config.GetItemPrice(id) >= 0)
            {
                page.AddButton("Reset This Item", () =>
                {
                    Config.SetItemPrice(id, -1);
                    PriceMenu.SyncFromConfigSafe();
                    _confirmResetAll = false;
                    page.Reopen();
                });
            }

            // Two clicks, so one stray click can't wipe every price.
            string label = _confirmResetAll ? "Click Again To Reset" : "Reset All Prices";
            page.AddButton(label, () =>
            {
                if (_confirmResetAll)
                {
                    Config.ResetAll();
                    PriceMenu.SyncFromConfigSafe();
                    _confirmResetAll = false;
                }
                else
                {
                    _confirmResetAll = true;
                }
                page.Reopen();
            });
        }

        private static void AddBackButton(IBoardPage page)
        {
            page.New<SpacerElement>(true);
            page.AddButton(page.BackLabel, page.Back);
        }
    }
}
