using System;
using System.Collections.Generic;
using System.Linq;
using KitchenData;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// Rewrites Item.Reward (coins a customer pays) on the live GameData.
    /// The game sets Reward in Item.SetupForGame and reads it live when an order
    /// is placed (AssignMenuRequests.OrderItem) and paid (GrantMoneyForSatisfactions),
    /// so changing it here takes effect from the next order.
    /// </summary>
    public static class PriceApplier
    {
        public class MenuEntry
        {
            public Item Item;
            public int OriginalReward;
        }

        public class DishEntry
        {
            public string Name;
            public List<MenuEntry> Items = new List<MenuEntry>();
        }

        private static GameData _snapshotFor;
        private static readonly Dictionary<int, int> OriginalItemRewards = new Dictionary<int, int>();
        private static readonly Dictionary<int, int[]> OriginalGroupRewards = new Dictionary<int, int[]>();

        public static List<DishEntry> Dishes { get; } = new List<DishEntry>();

        /// <summary>True once originals are captured for the current GameData.</summary>
        public static bool IsReadyFor(GameData data) => data != null && ReferenceEquals(_snapshotFor, data);

        /// <summary>Capture original prices before any change. Safe to call repeatedly.</summary>
        public static void Snapshot(GameData data)
        {
            if (data == null || IsReadyFor(data))
                return;

            OriginalItemRewards.Clear();
            OriginalGroupRewards.Clear();
            Dishes.Clear();

            var seen = new HashSet<int>();
            foreach (var dish in data.Get<Dish>().OrderBy(d => d.name))
            {
                if (dish.UnlocksMenuItems == null || dish.UnlocksMenuItems.Count == 0)
                    continue;

                var entry = new DishEntry { Name = Pretty(dish.name) };
                foreach (var menuItem in dish.UnlocksMenuItems)
                {
                    var item = menuItem.Item;
                    if (item == null || !seen.Add(item.ID))
                        continue;

                    OriginalItemRewards[item.ID] = item.Reward;
                    entry.Items.Add(new MenuEntry { Item = item, OriginalReward = item.Reward });
                }

                if (entry.Items.Count > 0)
                    Dishes.Add(entry);
            }

            // Bonus coins from components of grouped items (e.g. toppings).
            foreach (var group in data.Get<ItemGroup>())
            {
                if (group.Rewards == null || group.Rewards.Count == 0)
                    continue;
                OriginalGroupRewards[group.ID] = group.Rewards.Select(r => r.RewardAmount).ToArray();
            }

            _snapshotFor = data;
            Debug.Log($"[MenuPrices] Captured prices for {OriginalItemRewards.Count} menu items in {Dishes.Count} dishes.");
        }

        public static void Apply(GameData data)
        {
            if (!IsReadyFor(data))
                return;

            float multiplier = Config.Multiplier;

            foreach (var kv in OriginalItemRewards)
            {
                if (!data.TryGet<Item>(kv.Key, out var item, false))
                    continue;

                int custom = Config.GetItemPrice(kv.Key);
                item.Reward = custom >= 0 ? custom : Scale(kv.Value, multiplier);
            }

            foreach (var kv in OriginalGroupRewards)
            {
                if (!data.TryGet<ItemGroup>(kv.Key, out var group, false))
                    continue;

                for (int i = 0; i < group.Rewards.Count && i < kv.Value.Length; i++)
                {
                    var reward = group.Rewards[i]; // struct: copy, modify, write back
                    reward.RewardAmount = Scale(kv.Value[i], multiplier);
                    group.Rewards[i] = reward;
                }
            }

            Debug.Log($"[MenuPrices] Applied prices (multiplier {Config.Multiplier}x, {OriginalItemRewards.Count} items).");
        }

        private static int Scale(int original, float multiplier) =>
            Math.Max(0, Mathf.RoundToInt(original * multiplier));

        private static string Pretty(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return "Unknown";
            return raw.Replace("_", " ").Replace(" - Base", "").Replace("Base Dish", "").Trim();
        }
    }
}
