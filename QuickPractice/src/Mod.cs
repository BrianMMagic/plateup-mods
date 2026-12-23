using System;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Platforms;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace QuickPractice
{
    /// <summary>
    /// Quick Practice: F3 switches between prep (building) and practice mode, for any player.
    ///   At prep:      starts practice straight away, with no walk to the "?" sign and no popup.
    ///                 If the game would refuse (someone is carrying an appliance, or its own start
    ///                 checks block it), the game's usual "can't start practice" message shows instead.
    ///   In practice:  ends practice straight away, as if the end-practice prompt was confirmed.
    ///
    /// The host's game runs the restaurant, so a friend's F3 is sent to the host as a request,
    /// through the same player-input channel the game uses for its own requests (Restart Day does
    /// the same). The friend needs this mod too; a host without it ignores the request.
    /// </summary>
    public class Mod : IModInitializer
    {
        public const string Id = "brian.quickpractice";
        public const string Name = "Quick Practice";
        public const string Version = "1.1.0";
        public const Key ToggleKey = Key.F3;

        private static Harmony _harmony;

        public void PostActivate(KitchenMods.Mod mod)
        {
            KeyWatcher.Create();
            if (_harmony == null)
            {
                try
                {
                    _harmony = new Harmony(Id);
                    _harmony.CreateClassProcessor(typeof(PlayerManager_HandleRequest_Patch)).Patch();
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[{Name}] Friends' F3 won't work (couldn't hook player requests): {e.Message}");
                }
            }
            Debug.Log($"[{Name}] v{Version} loaded. Press {ToggleKey} to switch between prep and practice.");
        }

        public void PreInject() { }
        public void PostInject() { }
    }

    /// <summary>
    /// Watches F3 on every machine. On the host it queues a toggle for the host system;
    /// on a friend's machine it sends the request to the host.
    /// </summary>
    internal class KeyWatcher : MonoBehaviour
    {
        /// <summary>Request value sent to the host. Vanilla uses 0..7; far above to avoid clashes.</summary>
        public const GameStateRequest RequestValue = (GameStateRequest)0x5150; // "QP"

        /// <summary>Set by the host's own key or a friend's request; handled by QuickPracticeToggle.</summary>
        public static volatile bool TogglePending;

        public static void Create()
        {
            GameObject go = new GameObject("QuickPractice.KeyWatcher");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<KeyWatcher>();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard[Mod.ToggleKey].wasPressedThisFrame) return;
            if (GameInfo.CurrentScene != SceneType.Kitchen) return;

            if (Session.NetworkedPlayState == NetworkedPlayState.Client)
            {
                SendToHost();
            }
            else
            {
                TogglePending = true;
            }
        }

        private static void SendToHost()
        {
            try
            {
                BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
                int playerId = -1;
                foreach (PlayerInfo player in Players.Main.All())
                {
                    if (player.IsLocalUser) { playerId = player.ID; break; }
                }
                if (source == null || playerId < 0)
                {
                    Debug.LogWarning($"[{Mod.Name}] Couldn't send F3 to the host (no local player yet).");
                    return;
                }
                source.MakeRequest(playerId, RequestValue);
                Debug.Log($"[{Mod.Name}] Sent F3 to the host.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[{Mod.Name}] Couldn't send F3 to the host: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Host side: PlayerManager hands every player request to HandleRequest. Ours becomes a
    /// queued toggle; vanilla has no case for this value, so it's skipped either way.
    /// </summary>
    [HarmonyPatch(typeof(PlayerManager), "HandleRequest")]
    internal static class PlayerManager_HandleRequest_Patch
    {
        static bool Prefix(GameStateRequest request)
        {
            if (request != KeyWatcher.RequestValue) return true;
            KeyWatcher.TogglePending = true;
            Debug.Log($"[{Mod.Name}] F3 received from a player.");
            return false;
        }
    }

    /// <summary>Host: carries out a queued toggle with the game's own practice start/end.</summary>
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
            if (!KeyWatcher.TogglePending) return;
            KeyWatcher.TogglePending = false;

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
