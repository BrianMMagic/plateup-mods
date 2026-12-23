using Kitchen;
using KitchenMods;
using Platforms;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace QuickPractice
{
    /// <summary>
    /// Quick Practice: F3 switches between prep (building) and practice mode.
    ///   At prep:      starts practice straight away, with no walk to the "?" sign and no popup.
    ///                 If the game would refuse (you're carrying an appliance, or its own start
    ///                 checks block it), F3 asks the game instead, so its usual "can't start
    ///                 practice" message explains why.
    ///   In practice:  ends practice straight away, as if you'd confirmed the end-practice prompt.
    /// Everything goes through the game's own practice start/end, so practice behaves as normal
    /// (including the reload when it ends). Only the host's key counts; clients can't start or
    /// end practice for everyone.
    /// </summary>
    public class Mod : IModInitializer
    {
        public const string Name = "Quick Practice";
        public const string Version = "1.0.0";
        public const Key ToggleKey = Key.F3;

        public void PostActivate(KitchenMods.Mod mod) =>
            Debug.Log($"[{Name}] v{Version} loaded. Press {ToggleKey} to switch between prep and practice.");

        public void PreInject() { }
        public void PostInject() { }
    }

    public class QuickPracticeToggle : GenericSystemBase, IModSystem
    {
        private EntityQuery _heldAppliances;
        private EntityQuery _startWarnings;
        private EntityQuery _leaveView;

        protected override void Initialise()
        {
            base.Initialise();
            _heldAppliances = GetEntityQuery(ComponentType.ReadOnly<CHeldAppliance>());
            _startWarnings = GetEntityQuery(ComponentType.ReadOnly<SStartDayWarnings>());
            _leaveView = GetEntityQuery(ComponentType.ReadWrite<LeavePracticeMode.SLeavePracticeView>());
        }

        protected override void OnUpdate()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard[Mod.ToggleKey].wasPressedThisFrame) return;
            if (Session.NetworkedPlayState == NetworkedPlayState.Client) return; // host decides
            if (GameInfo.CurrentScene != SceneType.Kitchen) return;
            if (Has<SPerformSceneTransition>()) return; // already loading

            if (Has<SPracticeMode>())
            {
                EndPractice();
            }
            else if (Has<SIsNightTime>())
            {
                StartPractice();
            }
        }

        private void StartPractice()
        {
            if (Has<StartNewDay.STriggerStartDay>()) return; // a day is already starting

            bool carrying = !_heldAppliances.IsEmpty;
            bool blocked = _startWarnings.IsEmpty
                || _startWarnings.GetSingleton<SStartDayWarnings>().PostUnopened.IsBlocking();

            if (carrying || blocked)
            {
                // Let the game handle it: it shows its own "practice blocked" message.
                Set<CRequestPracticeMode>();
                Debug.Log($"[{Mod.Name}] Practice can't start yet ({(carrying ? "carrying an appliance" : "the game's start checks")}).");
                return;
            }

            // Exactly what accepting the game's "Start practice?" popup does.
            Set<SPracticeMode>();
            Set<StartNewDay.STriggerStartDay>();
            Debug.Log($"[{Mod.Name}] Practice started.");
        }

        private void EndPractice()
        {
            // The game creates its end-practice prompt as soon as practice begins; marking it
            // Ready is what confirming that prompt does. If it isn't there yet, try next press.
            if (_leaveView.IsEmpty)
            {
                Debug.Log($"[{Mod.Name}] End-practice prompt not ready yet; press {Mod.ToggleKey} again in a moment.");
                return;
            }
            var view = _leaveView.GetSingleton<LeavePracticeMode.SLeavePracticeView>();
            view.Ready = true;
            _leaveView.SetSingleton(view);
            Debug.Log($"[{Mod.Name}] Practice ended.");
        }
    }
}
