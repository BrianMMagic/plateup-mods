using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Kitchen;
using PreferenceSystem;
using PreferenceSystem.Event;
using PreferenceSystem.Menus;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// Optional in-game menu (Options ==> PreferenceSystem ==> Menu Prices).
    /// This is the only class that touches PreferenceSystem. If PreferenceSystem is not
    /// installed, TryRegister fails quietly and prices.txt keeps working on its own.
    /// prices.txt stays the single source of truth: the menu reads from it and writes to it.
    /// </summary>
    public static class PriceMenu
    {
        private const string MultiplierKey = "multiplier";
        private const int Default = -1;

        private static bool _attempted;
        private static object _manager; // PreferenceSystemManager, kept as object so this type loads without it
        private static bool _syncing;
        private static readonly Dictionary<int, string> Keys = new Dictionary<int, string>();

        public static void TryRegister()
        {
            if (_attempted) return;
            _attempted = true;
            try
            {
                Register();
                Config.Reloaded += SafeSyncFromConfig;
            }
            catch (Exception e)
            {
                Debug.Log($"[MenuPrices] In-game menu off (PreferenceSystem not available: {e.GetType().Name}). Use prices.txt.");
            }
        }

        private static void SafeSyncFromConfig()
        {
            try { SyncFromConfig(); }
            catch (Exception e) { Debug.LogWarning($"[MenuPrices] Menu sync failed: {e.Message}"); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Register()
        {
            var m = new PreferenceSystemManager(Mod.Guid, Mod.Name);
            _manager = m;

            float[] multValues = MultiplierValues(Config.Multiplier);
            m.AddLabel("Menu Prices")
             // Shown only to non-host players: prices come from the host's game.
             .AddHostStatusConditionalBlocker(block_if_host: true, block_if_client: false)
                 .AddInfo("Only the host can change prices. The host's prices apply to everyone.")
             .ConditionalBlockerDone()
             // Everything below is hidden from non-host players.
             .AddHostStatusConditionalBlocker(block_if_host: false, block_if_client: true)
             .AddInfo("Prices are saved to prices.txt. Multiplier scales every item left on Default.")
             .AddOption<float>(
                 MultiplierKey, 1f, multValues,
                 multValues.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture) + "x").ToArray(),
                 v => { if (!_syncing) Config.SetMultiplier(v); })
             .AddSpacer()
             .AddSubmenu("Dish prices", "dishPrices")
                 .AddLabel("Dish prices")
                 .AddPageSelector(8);

            foreach (var dish in PriceApplier.Dishes)
            {
                m.StartPagedItem()
                 .AddSubmenu(dish.Name, $"dish_{dish.Name}")
                     .AddLabel(dish.Name);

                foreach (var entry in dish.Items)
                {
                    int id = entry.Item.ID;
                    string key = $"item_{id}";
                    Keys[id] = key;
                    int[] values = PriceValues(Config.GetItemPrice(id));
                    m.AddLabel($"{Clean(entry.Item.name)}  (normal {entry.OriginalReward})")
                     .AddOption<int>(
                         key, Default, values,
                         values.Select(v => v < 0 ? "Default" : $"{v} coins").ToArray(),
                         v => { if (!_syncing) Config.SetItemPrice(id, v); });
                }

                m.AddSpacer()
                 .SubmenuDone()
                 .PagedItemDone();
            }

            m.SubmenuDone()
             .AddSpacer()
             .AddButtonWithConfirm("Reset all prices", "Set every price back to normal?",
                 decision =>
                 {
                     if (decision != Kitchen.GenericChoiceDecision.Accept) return;
                     Config.ResetAll();
                     SafeSyncFromConfig();
                 })
             .ConditionalBlockerDone();

            m.RegisterMenu(PreferenceSystemManager.MenuType.MainMenu);
            m.RegisterMenu(PreferenceSystemManager.MenuType.PauseMenu);

            RegisterSearchPage();

            SyncFromConfig();
            Debug.Log($"[MenuPrices] In-game menu registered ({Keys.Count} items).");
        }

        /// <summary>
        /// Adds "Search Menu Prices" to PreferenceSystem's list, and creates the page (plus the
        /// game's empty text-entry holder menu, which the pause menu doesn't have) whenever
        /// PreferenceSystem builds its submenus.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterSearchPage()
        {
            PreferenceSystemMenu<MenuAction>.RegisterMenu("Menu Prices Board", typeof(PriceBoardMenu), typeof(MenuAction));
            PreferenceSystemMenu<MenuAction>.RegisterMenu("Search Menu Prices", typeof(PriceSearchMenu), typeof(MenuAction));

            EventHandler<PreferenceMenu_CreateSubmenusArgs<MenuAction>> addPages = (s, args) =>
            {
                try
                {
                    if (!args.Menus.ContainsKey(typeof(PriceBoardMenu)))
                        args.Menus.Add(typeof(PriceBoardMenu), new PriceBoardMenu(args.Container, args.Module_list));
                    if (!args.Menus.ContainsKey(typeof(PriceSearchMenu)))
                        args.Menus.Add(typeof(PriceSearchMenu), new PriceSearchMenu(args.Container, args.Module_list));
                    if (!args.Menus.ContainsKey(typeof(TextEntryMainMenu)))
                        args.Menus.Add(typeof(TextEntryMainMenu), new TextEntryMainMenu(args.Container, args.Module_list));
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[MenuPrices] Couldn't add the search page: {e.Message}");
                }
            };
            Events.PreferenceMenu_MainMenu_CreateSubmenusEvent += addPages;
            Events.PreferenceMenu_PauseMenu_CreateSubmenusEvent += addPages;
        }

        internal static void SyncFromConfigSafe() => SafeSyncFromConfig();

        /// <summary>Make the menu show what prices.txt says (file wins over menu's own saved values).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SyncFromConfig()
        {
            if (!(_manager is PreferenceSystemManager m)) return;
            _syncing = true;
            try
            {
                m.Set<float>(MultiplierKey, Config.Multiplier);
                foreach (var kv in Keys)
                    m.Set<int>(kv.Value, Config.GetItemPrice(kv.Key));
            }
            finally { _syncing = false; }
        }

        private static float[] MultiplierValues(float current)
        {
            var list = new List<float> { 0.25f, 0.5f, 0.75f, 1f, 1.25f, 1.5f, 1.75f, 2f, 2.5f, 3f, 4f, 5f, 7.5f, 10f };
            if (!list.Any(v => Mathf.Approximately(v, current))) list.Add(current);
            return list.OrderBy(v => v).ToArray();
        }

        internal static int[] PriceValues(int current)
        {
            var list = new List<int> { Default };
            for (int i = 0; i <= 30; i++) list.Add(i);
            for (int i = 35; i <= 100; i += 5) list.Add(i);
            for (int i = 125; i <= 250; i += 25) list.Add(i);
            if (current >= 0 && !list.Contains(current)) list.Add(current);
            return list.OrderBy(v => v).ToArray();
        }

        internal static string Clean(string raw) =>
            string.IsNullOrEmpty(raw) ? "Item" : raw.Replace("_", " ").Trim();
    }
}
