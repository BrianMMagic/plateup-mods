using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Controllers;
using TMPro;
using HarmonyLib;
using Kitchen.Modules;
using KitchenData;
using KitchenMods;
using UnityEngine;

namespace ThemeBonuses
{
    /// <summary>
    /// Theme Bonuses: the prep-time info panel lists every bonus tier of your chosen theme
    /// straight away, with progress at 0, instead of hiding the theme until you own decor for it.
    ///
    /// Base game (DecorationBonusSetElement.Set(values, themes)):
    ///   - skips any decor type with 0 points, even your theme;
    ///   - for your theme shows one tier past the level you've reached; other types show up to theirs.
    /// This mod: your theme always shows all 3 tiers (3, 6 and 9 points). Other types unchanged.
    /// Display only; nothing in the run or the save changes.
    /// </summary>
    public class Mod : IModInitializer
    {
        public const string Id = "brian.themebonuses";
        public const string Name = "Theme Bonuses";
        public const string Version = "1.1.0";

        private static Harmony _harmony;

        public void PostActivate(KitchenMods.Mod mod)
        {
            if (_harmony != null) return;
            try
            {
                _harmony = new Harmony(Id);
                // Patch each part on its own, so one failing (e.g. after a game update) doesn't stop the others.
                foreach (Type patch in new[] { typeof(DecorationBonusSetElement_Set_Patch) })
                {
                    try { _harmony.CreateClassProcessor(patch).Patch(); }
                    catch (Exception e) { Debug.LogError($"[{Name}] Couldn't apply {patch.Name}: {e.Message}"); }
                }
                PanelToggle.Create();
                Debug.Log($"[{Name}] v{Version} loaded. Click the Hide/Show Bonuses card or press {PanelToggle.KeyName} to minimise or expand the prep panel's bonus list.");
            }
            catch (Exception e)
            {
                Debug.LogError($"[{Name}] Couldn't patch the bonus panel: {e}");
            }
        }

        public void PreInject() { }
        public void PostInject() { }
    }

    /// <summary>
    /// Minimise / expand the bonus list in the prep panel, with a clickable card at the end of
    /// the list ("Hide Bonuses" / "Show Bonuses") or the F2 key. The choice is remembered between
    /// games (PlayerPrefs). Customers per hour and group size always stay visible.
    /// Lives on its own hidden GameObject so it gets a frame update in every scene.
    /// </summary>
    internal class PanelToggle : MonoBehaviour
    {
        public const string KeyName = "F2";
        private const UnityEngine.InputSystem.Key ToggleKey = UnityEngine.InputSystem.Key.F2;
        private const string PrefKey = "ThemeBonuses.Minimised";

        public static bool Minimised { get; private set; }

        /// <summary>Bonus lists drawn so far, with what they showed, so a toggle can redraw them.</summary>
        private static readonly List<(DecorationBonusSetElement list, DecorationValues values, DecorationType themes)> Lists =
            new List<(DecorationBonusSetElement, DecorationValues, DecorationType)>();

        public static void Remember(DecorationBonusSetElement list, DecorationValues values, DecorationType themes)
        {
            Lists.RemoveAll(e => e.list == null || e.list == list);
            Lists.Add((list, values, themes));
        }

        public static void Create()
        {
            Minimised = PlayerPrefs.GetInt(PrefKey, 0) == 1;
            GameObject go = new GameObject("ThemeBonuses.PanelToggle");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<PanelToggle>();
        }

        public static void Toggle()
        {
            Minimised = !Minimised;
            PlayerPrefs.SetInt(PrefKey, Minimised ? 1 : 0);
            PlayerPrefs.Save();
            Lists.RemoveAll(e => e.list == null); // panels destroyed on scene change
            foreach (var e in Lists.ToArray())
            {
                try { e.list.Set(e.values, e.themes); }
                catch (Exception ex) { Debug.LogWarning($"[{Mod.Name}] Couldn't redraw bonuses: {ex.Message}"); }
            }
        }

        private void Update()
        {
            UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard[ToggleKey].wasPressedThisFrame) Toggle();
        }
    }

    /// <summary>
    /// Makes the "Hide Bonuses" / "Show Bonuses" card (a normal bonus card at the end of the
    /// list) clickable. It joins the game's own mouse system (Controllers.MouseUI), the one the
    /// menu buttons use, and tests the pointer in the list's own space like the game's
    /// MouseElement does, because the panel is tilted in the 3D scene.
    /// </summary>
    internal class ToggleCard : MonoBehaviour, IMouseUIElement
    {
        private DecorationBonusElement _card;
        private bool _registered;

        public static void Attach(DecorationBonusElement card)
        {
            ToggleCard t = card.GetComponent<ToggleCard>() ?? card.gameObject.AddComponent<ToggleCard>();
            t._card = card;
            t.enabled = true;
            t.Register();
        }

        /// <summary>Card reused for a normal bonus: stop being a button.</summary>
        public static void Detach(DecorationBonusElement card)
        {
            ToggleCard t = card.GetComponent<ToggleCard>();
            if (t != null) t.enabled = false;
        }

        private void OnEnable() => Register();

        private void Register()
        {
            if (!_registered && MouseUI.Main != null)
            {
                MouseUI.Main.Register(this);
                _registered = true;
            }
        }

        private void OnDisable()
        {
            if (_registered && MouseUI.Main != null) MouseUI.Main.Deregister(this);
            _registered = false;
            OnMouseUIRollOut();
        }

        public bool IntersectsPoint(Vector3 world_point)
        {
            if (_card == null || !isActiveAndEnabled) return false;
            // Test against the card's drawn background, in its own space (ignoring depth):
            // the card's anchor point sits above the drawn card, so its BoundingBox is offset.
            MeshRenderer bg = _card.Background;
            MeshFilter mesh = bg != null ? bg.GetComponent<MeshFilter>() : null;
            if (mesh == null || mesh.sharedMesh == null)
            {
                if (_card.transform.parent == null) return false;
                Vector3 q = _card.transform.parent.InverseTransformPoint(world_point);
                Bounds bb = _card.BoundingBox;
                q.z = bb.center.z;
                return bb.Contains(q);
            }
            Vector3 p = bg.transform.InverseTransformPoint(world_point);
            Bounds b = mesh.sharedMesh.bounds;
            bool inX = p.x >= b.min.x && p.x <= b.max.x;
            // A flat mesh lies in X/Y (quad) or X/Z (plane): use whichever second axis it spans.
            return b.size.y >= b.size.z
                ? inX && p.y >= b.min.y && p.y <= b.max.y
                : inX && p.z >= b.min.z && p.z <= b.max.z;
        }

        public void OnMouseUIDown() => PanelToggle.Toggle();

        public void OnMouseUIUp(Vector3 position) { }

        public void OnMouseUIRollOver()
        {
            if (_card != null && _card.Label != null) _card.Label.color = Color.yellow;
        }

        public void OnMouseUIRollOut()
        {
            if (_card != null && _card.Label != null) _card.Label.color = Color.white;
        }
    }

    [HarmonyPatch(typeof(DecorationBonusSetElement), nameof(DecorationBonusSetElement.Set),
        new[] { typeof(DecorationValues), typeof(DecorationType) })]
    internal static class DecorationBonusSetElement_Set_Patch
    {
        private const int MaxLevel = 3;

        private static readonly MethodInfo SetModule = AccessTools.Method(typeof(DecorationBonusSetElement), "SetModule",
            new[] { typeof(int), typeof(DecorationType), typeof(int), typeof(int) });

        private static readonly MethodInfo ClearAfterIndex = AccessTools.Method(typeof(DecorationBonusSetElement), "ClearAfterIndex",
            new[] { typeof(int) });

        private static readonly MethodInfo ModuleAtIndex = AccessTools.Method(typeof(DecorationBonusSetElement), "ModuleAtIndex",
            new[] { typeof(int) });

        private static bool _warned;

        static bool Prefix(DecorationBonusSetElement __instance, DecorationValues values, DecorationType themes)
        {
            if (SetModule == null || ClearAfterIndex == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning($"[{Mod.Name}] Bonus panel methods not found (game update?); using the normal panel.");
                }
                return true; // run the game's own version
            }

            try
            {
                PanelToggle.Remember(__instance, values, themes);
                int index = 0;
                bool any = false;
                foreach (DecorationType type in DecorationValues.Types)
                {
                    if (type == DecorationType.Null) continue;

                    int points = values[type];
                    bool isTheme = (themes & type) == type;
                    if (points <= 0 && !isTheme) continue;

                    int levels = isTheme
                        ? MaxLevel
                        : Mathf.Clamp(values.GetBonusLevel(type), 1, MaxLevel);

                    any = true;
                    if (PanelToggle.Minimised) continue; // hidden: only the Show card below
                    for (int level = 1; level <= levels; level++)
                    {
                        if (ModuleAtIndex?.Invoke(__instance, new object[] { index }) is DecorationBonusElement reused)
                            ToggleCard.Detach(reused);
                        SetModule.Invoke(__instance, new object[] { index++, type, level, points });
                    }
                }

                // Last card: the Hide / Show button (only when there are bonuses to hide).
                if (any && ModuleAtIndex?.Invoke(__instance, new object[] { index }) is DecorationBonusElement card)
                {
                    index++;
                    card.Set(PanelToggle.Minimised ? "Show Bonuses" : "Hide Bonuses", DecorationType.Null, 0, 1);
                    card.Label.color = Color.white;
                    card.Requirements.text = PanelToggle.KeyName;
                    ToggleCard.Attach(card);
                }
                ClearAfterIndex.Invoke(__instance, new object[] { index });
                return false; // skip the game's version
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogError($"[{Mod.Name}] Failed to draw bonuses, using the normal panel: {e}");
                }
                return true;
            }
        }
    }
}
