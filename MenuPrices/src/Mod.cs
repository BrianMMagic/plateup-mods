using Kitchen;
using KitchenData;
using KitchenMods;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MenuPrices.BoardLayout")]

namespace MenuPrices
{
    public class Mod : IModInitializer
    {
        public const string Guid = "brian.menuprices";
        public const string Name = "Menu Prices";
        public const string Version = "1.1.0";

        public void PostActivate(KitchenMods.Mod mod)
        {
            Debug.Log($"[MenuPrices] v{Version} loaded.");
        }

        public void PreInject() { }

        public void PostInject() { }
    }

    /// <summary>
    /// Runs every frame (cheap checks only). Once game data exists it captures original
    /// prices, loads prices.txt, and re-applies prices whenever the file changes.
    /// </summary>
    public class ApplyMenuPrices : GenericSystemBase, IModSystem
    {
        protected override void OnUpdate()
        {
            var data = GameData.Main;
            if (data == null)
                return;

            if (!PriceApplier.IsReadyFor(data))
            {
                PriceApplier.Snapshot(data);
                Config.Initialise();
                PriceMenu.TryRegister(); // optional: needs PreferenceSystem
            }
            else
            {
                Config.PollForChanges();
            }

            if (Config.Dirty)
            {
                Config.Dirty = false;
                PriceApplier.Apply(data);
            }
        }
    }
}
