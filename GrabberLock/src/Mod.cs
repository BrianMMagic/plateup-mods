using Kitchen;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace GrabberLock
{
    /// <summary>
    /// Grabber Lock: rotating grabbers keep their direction during a real day.
    ///   Day (customers):  pressing interact on a rotating grabber does nothing.
    ///   Practice mode:    interact switches the output direction, as in the base game.
    ///   Prep (night):     ping (the notify button) switches the output direction.
    ///                     Interact still rotates the whole grabber, as in the base game.
    /// Interactions run on the host, so in multiplayer only the host needs this mod.
    /// </summary>
    public class Mod : IModInitializer
    {
        public const string Name = "Grabber Lock";
        public const string Version = "1.0.0";

        public void PostActivate(KitchenMods.Mod mod) => Debug.Log($"[{Name}] v{Version} loaded.");
        public void PreInject() { }
        public void PostInject() { }
    }

    /// <summary>
    /// Replaces the game's InteractRotatePush (the "switch direction" action) with
    /// LockedRotatePush below. Checked every frame because systems are created in no fixed order.
    /// </summary>
    public class DisableVanillaRotatePush : GenericSystemBase, IModSystem
    {
        private bool _logged;

        protected override void OnUpdate()
        {
            InteractRotatePush vanilla = World.GetExistingSystem<InteractRotatePush>();
            if (vanilla != null && vanilla.Enabled)
            {
                vanilla.Enabled = false;
                if (!_logged)
                {
                    _logged = true;
                    Debug.Log($"[{Mod.Name}] Day-time grabber direction switching is now locked outside practice mode.");
                }
            }
        }
    }

    /// <summary>Day and practice: same as the game's action, but refused during a real day.</summary>
    [UpdateInGroup(typeof(LowPriorityInteractionGroup))]
    public class LockedRotatePush : InteractRotatePush, IModSystem
    {
        protected override bool IsPossible(ref InteractionData data)
        {
            if (Has<SIsDayTime>() && !Has<SPracticeMode>())
            {
                return false;
            }
            return base.IsPossible(ref data);
        }
    }

    /// <summary>Prep: ping a rotating grabber to switch its output direction.</summary>
    [UpdateInGroup(typeof(InteractionGroup))]
    [UpdateBefore(typeof(ShowPingedApplianceInfo))]
    public class PrepPingRotatePush : InteractRotatePush, IModSystem
    {
        protected override InteractionMode RequiredMode => InteractionMode.Appliances;

        protected override InteractionType RequiredType => InteractionType.Notify;

        protected override bool IsPossible(ref InteractionData data)
        {
            if (!Has<SIsNightTime>())
            {
                return false;
            }
            return base.IsPossible(ref data);
        }
    }
}
