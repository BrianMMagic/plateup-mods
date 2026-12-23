using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// Settings live in a plain text file:
    ///   %USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\MenuPrices\prices.txt
    /// The file is created with every menu item on first run. Edits are picked up
    /// automatically within a couple of seconds (no restart needed).
    /// </summary>
    public static class Config
    {
        private const int Default = -1;

        public static float Multiplier { get; private set; } = 1f;

        /// <summary>Set when settings change; the system re-applies prices next frame.</summary>
        public static bool Dirty;

        private static readonly Dictionary<int, int> ItemPrices = new Dictionary<int, int>();
        private static readonly Dictionary<int, string> ItemKeys = new Dictionary<int, string>();

        private static DateTime _lastWrite = DateTime.MinValue;
        private static float _nextCheck;

        public static string FilePath =>
            Path.Combine(Application.persistentDataPath, "MenuPrices", "prices.txt");

        /// <summary>Custom coin price for an item, or -1 for "normal price × multiplier".</summary>
        public static int GetItemPrice(int itemId) =>
            ItemPrices.TryGetValue(itemId, out var p) ? p : Default;

        /// <summary>Change the multiplier (from the in-game menu) and save the file.</summary>
        public static void SetMultiplier(float value)
        {
            if (Mathf.Approximately(Multiplier, value)) return;
            Multiplier = Mathf.Max(0f, value);
            Save();
            Dirty = true;
        }

        /// <summary>Change one item's price (-1 = default) from the in-game menu and save the file.</summary>
        public static void SetItemPrice(int itemId, int price)
        {
            if (GetItemPrice(itemId) == price) return;
            if (price < 0) ItemPrices.Remove(itemId);
            else ItemPrices[itemId] = price;
            Save();
            Dirty = true;
        }

        /// <summary>Back to normal prices: multiplier 1, every item on default.</summary>
        public static void ResetAll()
        {
            Multiplier = 1f;
            ItemPrices.Clear();
            Save();
            Dirty = true;
        }

        /// <summary>Raised after prices.txt is reloaded from disk, so the menu can resync.</summary>
        public static event Action Reloaded;

        /// <summary>Build item keys from captured dishes, then load (or create) the file.</summary>
        public static void Initialise()
        {
            ItemKeys.Clear();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dish in PriceApplier.Dishes)
            {
                foreach (var entry in dish.Items)
                {
                    string key = Clean(entry.Item.name);
                    if (!used.Add(key))
                    {
                        key = $"{key} #{entry.Item.ID}";
                        used.Add(key);
                    }
                    ItemKeys[entry.Item.ID] = key;
                }
            }

            Load(forceRewriteIfMissing: true);
        }

        /// <summary>Called every frame; checks the file's timestamp every 2 seconds.</summary>
        public static void PollForChanges()
        {
            if (Time.realtimeSinceStartup < _nextCheck)
                return;
            _nextCheck = Time.realtimeSinceStartup + 2f;

            try
            {
                if (File.Exists(FilePath) && File.GetLastWriteTimeUtc(FilePath) != _lastWrite)
                {
                    Load(forceRewriteIfMissing: false);
                    Debug.Log("[MenuPrices] prices.txt changed, reloaded.");
                    Reloaded?.Invoke();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MenuPrices] Could not check prices.txt: {e.Message}");
            }
        }

        private static void Load(bool forceRewriteIfMissing)
        {
            Multiplier = 1f;
            ItemPrices.Clear();

            var keyToId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in ItemKeys)
                keyToId[kv.Value] = kv.Key;

            var foundKeys = new HashSet<int>();
            bool hasFile = File.Exists(FilePath);

            if (hasFile)
            {
                int lineNo = 0;
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    lineNo++;
                    // "//" starts an inline comment; a line starting with '#' is a comment.
                    // ('#' elsewhere is allowed, for duplicate-name keys like "Name #123".)
                    string line = raw;
                    int slash = line.IndexOf("//", StringComparison.Ordinal);
                    if (slash >= 0) line = line.Substring(0, slash);
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    int eq = line.LastIndexOf('=');
                    if (eq <= 0)
                    {
                        Debug.LogWarning($"[MenuPrices] prices.txt line {lineNo}: expected 'Name = value'.");
                        continue;
                    }

                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();

                    if (key.Equals("multiplier", StringComparison.OrdinalIgnoreCase))
                    {
                        if (float.TryParse(value.TrimEnd('x', 'X'), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m >= 0)
                            Multiplier = m;
                        else
                            Debug.LogWarning($"[MenuPrices] prices.txt line {lineNo}: bad multiplier '{value}'.");
                        continue;
                    }

                    if (!keyToId.TryGetValue(key, out var id))
                    {
                        Debug.LogWarning($"[MenuPrices] prices.txt line {lineNo}: unknown item '{key}'.");
                        continue;
                    }

                    foundKeys.Add(id);
                    if (value.Equals("default", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var price) && price >= 0)
                        ItemPrices[id] = price;
                    else
                        Debug.LogWarning($"[MenuPrices] prices.txt line {lineNo}: bad price '{value}' for {key}.");
                }
            }

            // First run, or new items (e.g. game update) missing from the file: rewrite it,
            // keeping every value already set.
            if (!hasFile || (forceRewriteIfMissing && foundKeys.Count < ItemKeys.Count))
                Save();

            _lastWrite = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
            Dirty = true;
        }

        private static void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Menu Prices - coins customers pay for each menu item.");
            sb.AppendLine("# Save this file while PlateUp is running: changes apply within 2 seconds, from the next order.");
            sb.AppendLine("#");
            sb.AppendLine("# multiplier: scales every item left on 'default' (and topping bonuses). 1 = normal, 2 = double.");
            sb.AppendLine("# Item lines: 'default' = normal price x multiplier, or a whole number of coins (0 or more).");
            sb.AppendLine("# In multiplayer, the host's file decides prices.");
            sb.AppendLine();
            sb.AppendLine($"multiplier = {Multiplier.ToString("0.##", CultureInfo.InvariantCulture)}");

            foreach (var dish in PriceApplier.Dishes)
            {
                sb.AppendLine();
                sb.AppendLine($"# ---- {dish.Name} ----");
                foreach (var entry in dish.Items)
                {
                    if (!ItemKeys.TryGetValue(entry.Item.ID, out var key))
                        continue;
                    string value = ItemPrices.TryGetValue(entry.Item.ID, out var p) ? p.ToString(CultureInfo.InvariantCulture) : "default";
                    sb.AppendLine($"{key} = {value}    // normal: {entry.OriginalReward}");
                }
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, sb.ToString());
                _lastWrite = File.GetLastWriteTimeUtc(FilePath); // our own write: don't reload it
                Debug.Log($"[MenuPrices] Wrote {FilePath}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[MenuPrices] Could not write prices.txt: {e.Message}");
            }
        }

        private static string Clean(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Item";
            // Keep names safe for the "Name = value" format.
            return raw.Replace("=", "-").Replace("//", "/").Replace("_", " ").Trim();
        }
    }
}
