using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using Kitchen.Modules;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// "Search Menu Prices" page (Options ==> PreferenceSystem ==> Search Menu Prices).
    /// Type part of an item or dish name with the game's own text box, or pick a first letter,
    /// and every matching item is listed with its price setting.
    /// Setup is rebuilt from the static state below each time the page opens.
    /// </summary>
    public class PriceSearchMenu : Menu<MenuAction>
    {
        private const int ItemsPerPage = 6;
        private const string AllLetters = "All";

        private static string _query = "";
        private static string _letter = AllLetters;
        private static int _page;

        public PriceSearchMenu(Transform container, ModuleList module_list) : base(container, module_list) { }

        public override void Setup(int player_id)
        {
            AddLabel("Search Menu Prices");

            // Prices come from the host's game; a client changing them does nothing.
            if (Session.HostIdentifier != 0)
            {
                AddInfo("Only the host can change prices. The host's prices apply to everyone.");
                AddBackButton();
                return;
            }

            AddButton(string.IsNullOrEmpty(_query) ? "Type a name..." : $"Search: \"{_query}\"", _ => OpenTextBox());

            if (!string.IsNullOrEmpty(_query))
            {
                AddButton("Clear search", _ =>
                {
                    _query = "";
                    _page = 0;
                    Reopen();
                }, 0, 0.75f, 0.2f);
            }

            // Fallback that needs no keyboard: first letter of the item name.
            List<string> letters = new List<string> { AllLetters };
            letters.AddRange("ABCDEFGHIJKLMNOPQRSTUVWXYZ".Select(c => c.ToString()));
            Option<string> letterOption = new Option<string>(letters, _letter,
                letters.Select(l => l == AllLetters ? "Starts with: any letter" : $"Starts with: {l}").ToList());
            letterOption.OnChanged += (_, value) =>
            {
                _letter = value;
                _page = 0;
                Reopen();
            };
            AddSelect(letterOption);

            New<SpacerElement>(true);

            List<Match> matches = FindMatches();
            if (string.IsNullOrEmpty(_query) && _letter == AllLetters)
            {
                AddInfo("Type part of an item or dish name, or pick a letter.");
            }
            else if (matches.Count == 0)
            {
                AddInfo("No items match.");
            }
            else
            {
                int pageCount = (matches.Count + ItemsPerPage - 1) / ItemsPerPage;
                _page = Mathf.Clamp(_page, 0, pageCount - 1);

                if (pageCount > 1)
                {
                    List<int> pages = Enumerable.Range(0, pageCount).ToList();
                    Option<int> pageOption = new Option<int>(pages, _page,
                        pages.Select(p => $"Page {p + 1} of {pageCount} ({matches.Count} items)").ToList());
                    pageOption.OnChanged += (_, value) =>
                    {
                        _page = value;
                        Reopen();
                    };
                    AddSelect(pageOption);
                }

                foreach (Match match in matches.Skip(_page * ItemsPerPage).Take(ItemsPerPage))
                {
                    AddItemRow(match);
                }
            }

            New<SpacerElement>(true);
            AddBackButton();
        }

        private void AddItemRow(Match match)
        {
            int id = match.Entry.Item.ID;
            string itemName = PriceMenu.Clean(match.Entry.Item.name);
            string dishPart = string.Equals(itemName, match.DishName, StringComparison.OrdinalIgnoreCase)
                ? "" : $" - {match.DishName}";
            AddLabel($"{itemName}{dishPart}  (normal {match.Entry.OriginalReward})");

            int[] values = PriceMenu.PriceValues(Config.GetItemPrice(id));
            Option<int> option = new Option<int>(values.ToList(), Config.GetItemPrice(id),
                values.Select(v => v < 0 ? "Default" : $"{v} coins").ToList());
            option.OnChanged += (_, value) =>
            {
                Config.SetItemPrice(id, value);
                PriceMenu.SyncFromConfigSafe(); // keep the Dish prices pages in step
            };
            AddSelect(option);
        }

        private void AddBackButton()
        {
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }

        private void OpenTextBox()
        {
            if (TextInputView.Main == null)
            {
                Debug.LogWarning("[MenuPrices] Text box not available here; use the letter picker.");
                return;
            }
            // Same pattern the game uses for naming profiles: an empty holder menu while the box is open.
            RequestSubMenu(typeof(TextEntryMainMenu), skip_stack: true);
            TextInputView.RequestTextInput("Search items", _query, 20, OnTextEntered);
        }

        private void OnTextEntered(TextInputView.TextInputState result, string text)
        {
            if (result == TextInputView.TextInputState.TextEntryComplete)
            {
                _query = (text ?? "").Trim();
                _page = 0;
            }
            Reopen();
        }

        private void Reopen() => RequestSubMenu(typeof(PriceSearchMenu), skip_stack: true);

        private struct Match
        {
            public string DishName;
            public PriceApplier.MenuEntry Entry;
        }

        private static List<Match> FindMatches()
        {
            List<Match> found = new List<Match>();
            if (string.IsNullOrEmpty(_query) && _letter == AllLetters) return found;

            HashSet<int> seen = new HashSet<int>();
            foreach (var dish in PriceApplier.Dishes)
            {
                foreach (var entry in dish.Items)
                {
                    string name = PriceMenu.Clean(entry.Item.name);
                    if (_letter != AllLetters && !name.StartsWith(_letter, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(_query)
                        && name.IndexOf(_query, StringComparison.OrdinalIgnoreCase) < 0
                        && dish.Name.IndexOf(_query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!seen.Add(entry.Item.ID)) continue;
                    found.Add(new Match { DishName = dish.Name, Entry = entry });
                }
            }
            return found.OrderBy(m => PriceMenu.Clean(m.Entry.Item.name), StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
