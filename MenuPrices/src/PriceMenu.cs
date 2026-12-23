using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Kitchen;
using PreferenceSystem.Event;
using PreferenceSystem.Menus;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// Optional in-game menu: one "Menu Prices" entry (Options ==> PreferenceSystem ==> Menu Prices)
    /// that opens the price board (<see cref="PriceBoardMenu"/>). This is the only class that
    /// touches PreferenceSystem. If PreferenceSystem is not installed, TryRegister fails quietly
    /// and prices.txt keeps working on its own. prices.txt stays the single source of truth.
    /// </summary>
    public static class PriceMenu
    {
        private const int Default = -1;

        private static bool _attempted;

        public static void TryRegister()
        {
            if (_attempted) return;
            _attempted = true;
            try
            {
                Register();
            }
            catch (Exception e)
            {
                Debug.Log($"[MenuPrices] In-game menu off (PreferenceSystem not available: {e.GetType().Name}). Use prices.txt.");
            }
        }

        /// <summary>
        /// Adds "Menu Prices" to PreferenceSystem's list, and creates the board (plus the game's
        /// empty text-entry holder menu, used while the search box is open, which the pause menu
        /// doesn't have) whenever PreferenceSystem builds its submenus.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Register()
        {
            PreferenceSystemMenu<MenuAction>.RegisterMenu("Menu Prices", typeof(PriceBoardMenu), typeof(MenuAction));

            EventHandler<PreferenceMenu_CreateSubmenusArgs<MenuAction>> addPages = (s, args) =>
            {
                try
                {
                    if (!args.Menus.ContainsKey(typeof(PriceBoardMenu)))
                        args.Menus.Add(typeof(PriceBoardMenu), new PriceBoardMenu(args.Container, args.Module_list));
                    if (!args.Menus.ContainsKey(typeof(TextEntryMainMenu)))
                        args.Menus.Add(typeof(TextEntryMainMenu), new TextEntryMainMenu(args.Container, args.Module_list));
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[MenuPrices] Couldn't add the price board: {e.Message}");
                }
            };
            Events.PreferenceMenu_MainMenu_CreateSubmenusEvent += addPages;
            Events.PreferenceMenu_PauseMenu_CreateSubmenusEvent += addPages;
            Debug.Log("[MenuPrices] In-game menu registered (Menu Prices board).");
        }

        /// <summary>Kept for the board layout; there is no separate options page to sync any more.</summary>
        public static void SyncFromConfigSafe() { }

        public static int[] PriceValues(int current)
        {
            var list = new List<int> { Default };
            for (int i = 0; i <= 30; i++) list.Add(i);
            for (int i = 35; i <= 100; i += 5) list.Add(i);
            for (int i = 125; i <= 250; i += 25) list.Add(i);
            if (current >= 0 && !list.Contains(current)) list.Add(current);
            return list.OrderBy(v => v).ToArray();
        }

        public static string Clean(string raw) =>
            string.IsNullOrEmpty(raw) ? "Item" : raw.Replace("_", " ").Trim();
    }
}
