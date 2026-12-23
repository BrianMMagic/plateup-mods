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
        public const string Version = "1.0.0";

        private static Harmony _harmony;

        public void PostActivate(KitchenMods.Mod mod)
        {
            if (_harmony != null) return;
            try
            {
                _harmony = new Harmony(Id);
                // Patch each part on its own, so one failing (e.g. after a game update) doesn't stop the others.
                foreach (Type patch in new[] { typeof(DecorationBonusSetElement_Set_Patch), typeof(ParametersDisplayView_UpdateData_Patch) })
                {
                    try { _harmony.CreateClassProcessor(patch).Patch(); }
                    catch (Exception e) { Debug.LogError($"[{Name}] Couldn't apply {patch.Name}: {e.Message}"); }
                }
                PanelToggle.Create();
                Debug.Log($"[{Name}] v{Version} loaded. Click Hide/Show bonuses or press {PanelToggle.KeyName} to minimise or expand the prep panel's bonus list.");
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
    /// Minimise / expand the bonus list in the prep panel, with a clickable label above the list
    /// ("[-] Hide bonuses" / "[+] Show bonuses") or the F2 key. The choice is remembered between
    /// games (PlayerPrefs). Customers per hour and group size always stay visible.
    /// Lives on its own hidden GameObject so it gets a frame update in every scene.
    /// </summary>
    internal class PanelToggle : MonoBehaviour
    {
        public const string KeyName = "F2";
        private const UnityEngine.InputSystem.Key ToggleKey = UnityEngine.InputSystem.Key.F2;
        private const string PrefKey = "ThemeBonuses.Minimised";

        public static bool Minimised { get; private set; }

        private static readonly List<PanelButton> Buttons = new List<PanelButton>();

        public static void Create()
        {
            Minimised = PlayerPrefs.GetInt(PrefKey, 0) == 1;
            GameObject go = new GameObject("ThemeBonuses.PanelToggle");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<PanelToggle>();
        }

        public static void Register(PanelButton button)
        {
            if (!Buttons.Contains(button)) Buttons.Add(button);
        }

        public static void Unregister(PanelButton button) => Buttons.Remove(button);

        public static void Toggle()
        {
            Minimised = !Minimised;
            PlayerPrefs.SetInt(PrefKey, Minimised ? 1 : 0);
            PlayerPrefs.Save();
            Buttons.RemoveAll(b => b == null); // panels destroyed on scene change
            foreach (PanelButton button in Buttons) button.Refresh();
        }

        private void Update()
        {
            UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard[ToggleKey].wasPressedThisFrame) Toggle();
        }
    }

    /// <summary>
    /// Clickable label added to the prep panel. It joins the game's own mouse system
    /// (Controllers.MouseUI), the same one the menu buttons use: MouseUI asks IntersectsPoint
    /// where the pointer is, and calls OnMouseUIDown on a click.
    /// The label is a copy of the panel's own "Group Sizes" text, so it uses the game's font
    /// (which has no square brackets, hence plain words). It sits in the gap just above the
    /// first bonus card, measured from that card's real position on screen.
    /// </summary>
    internal class PanelButton : MonoBehaviour, IMouseUIElement
    {
        private const string HideText = "Hide Bonuses";
        private const string ShowText = "Show Bonuses";
        private const float FontScale = 0.4f;
        private static readonly FieldInfo ModulesField = AccessTools.Field(typeof(DecorationBonusSetElement), "Modules");

        private TextMeshPro _label;
        private DecorationBonusSetElement _list;
        private Vector3 _listPos;
        private Color _colour;
        private bool _registered;
        private static bool _loggedBounds;
        private static readonly FieldInfo StartOffsetField = AccessTools.Field(typeof(DecorationBonusSetElement), "StartOffset");

        /// <summary>Adds the label to a prep panel once. Returns null if the panel isn't as expected.</summary>
        public static PanelButton Attach(Component view, DecorationBonusSetElement list, TextMeshPro template)
        {
            // The label sits next to the bonus list (same parent), so positions share one space.
            Transform parent = list.transform.parent != null ? list.transform.parent : view.transform;
            Transform existing = parent.Find("ThemeBonuses.Button");
            if (existing != null) return existing.GetComponent<PanelButton>();

            // Copy the style of a bonus card's own text when there is one: the Group Sizes text
            // belongs to the panel above and is clipped to that panel's edges.
            TextMeshPro cardText = FirstCardText(list);
            if (cardText != null) template = cardText;
            TextMeshPro label = Instantiate(template, parent, false);
            label.gameObject.name = "ThemeBonuses.Button";
            label.enableAutoSizing = false;
            label.fontSize = template.fontSize * (cardText != null ? 1f : FontScale); // card text is already small
            label.alignment = TextAlignmentOptions.Center;

            // Keep the template's on-screen size whatever the parent's scale.
            Vector3 want = template.transform.lossyScale, have = parent.lossyScale;
            label.transform.localScale = new Vector3(
                have.x != 0 ? want.x / have.x : 1f,
                have.y != 0 ? want.y / have.y : 1f,
                have.z != 0 ? want.z / have.z : 1f);
            label.transform.localRotation = Quaternion.identity;

            // Never clipped to a panel: switch the stencil test off on our own material copy.
            Material mat = new Material(label.fontSharedMaterial);
            if (mat.HasProperty("_StencilComp")) mat.SetFloat("_StencilComp", 8f); // Always
            if (mat.HasProperty("_Stencil")) mat.SetFloat("_Stencil", 0f);
            label.fontSharedMaterial = mat;

            PanelButton button = label.gameObject.AddComponent<PanelButton>();
            button._label = label;
            button._list = list;
            button._listPos = list.transform.localPosition;
            button._colour = label.color;

            // Sit where the first bonus box used to start.
            Vector3 start = StartOffsetField?.GetValue(list) is Vector3 offset
                ? Vector3.Scale(offset, list.transform.localScale)
                : Vector3.zero;
            label.transform.localPosition = button._listPos + new Vector3(start.x, start.y, 0f);
            button.Refresh();
            return button;
        }

        private void OnEnable()
        {
            if (!_registered && MouseUI.Main != null)
            {
                MouseUI.Main.Register(this);
                _registered = true;
            }
            PanelToggle.Register(this);
        }

        private void OnDisable()
        {
            if (_registered && MouseUI.Main != null) MouseUI.Main.Deregister(this);
            _registered = false;
            if (_label != null) _label.color = _colour;
        }

        private void OnDestroy() => PanelToggle.Unregister(this);

        public void Refresh()
        {
            if (_label == null || _list == null) return;
            _label.text = PanelToggle.Minimised ? ShowText : HideText;
            _label.ForceMeshUpdate();
            _list.transform.localPosition = _listPos;

            // Cards only report a size while shown, so show the list briefly to measure it.
            // Measure in the bonus list's own space: the panel is tilted in the 3D scene, so
            // world "up" isn't screen "up", but the list stacks its cards along its own -Y.
            if (!_list.gameObject.activeSelf) _list.gameObject.SetActive(true);
            if (TryFirstCard(out Bounds card))
            {
                Transform list = _list.transform;
                float labelHeight = _label.textBounds.size.y
                    * _label.transform.lossyScale.y / Mathf.Max(list.lossyScale.y, 0.0001f);
                Vector3 local = new Vector3(card.center.x, card.max.y + labelHeight * 0.5f + card.size.y * 0.08f, card.center.z);
                _label.transform.position = list.TransformPoint(local);
                _label.transform.rotation = list.rotation;
                _label.gameObject.GetComponent<Renderer>().enabled = true;
            }
            else
            {
                // No bonus cards at all (no theme, no decor): nothing to hide, so no label.
                _label.gameObject.GetComponent<Renderer>().enabled = false;
            }
            if (PanelToggle.Minimised) _list.gameObject.SetActive(false);

            if (!_loggedBounds)
            {
                _loggedBounds = true;
                Bounds b = _label.GetComponent<Renderer>().bounds;
                Debug.Log($"[{Mod.Name}] Hide/Show label placed (world {_label.transform.position}, renderer {b.size}, text size {_label.textBounds.size}, font {_label.fontSize}, first card in list space {(TryFirstCard(out Bounds c) ? c.ToString() : "none")}).");
            }
        }

        private static TextMeshPro FirstCardText(DecorationBonusSetElement list)
        {
            if (!(ModulesField?.GetValue(list) is IList modules) || modules.Count == 0) return null;
            return modules[0] is Component first && first != null
                ? first.GetComponentInChildren<TextMeshPro>(true)
                : null;
        }

        /// <summary>First bonus card's box in the list's local space (the game's own BoundingBox).</summary>
        private bool TryFirstCard(out Bounds bounds)
        {
            bounds = default;
            if (!(ModulesField?.GetValue(_list) is IList modules) || modules.Count == 0) return false;
            if (!(modules[0] is DecorationBonusElement first) || first == null) return false;
            bounds = first.BoundingBox;
            return bounds.size.y > 0f;
        }

        public bool IntersectsPoint(Vector3 world_point)
        {
            if (_label == null || !isActiveAndEnabled || !_label.GetComponent<Renderer>().enabled) return false;
            // Like the game's own buttons (MouseElement): compare in local space, ignoring depth,
            // because the panel is tilted in the 3D scene.
            Vector3 p = _label.transform.InverseTransformPoint(world_point);
            Bounds b = _label.textBounds;
            b.Expand(new Vector3(b.size.y * 0.5f, b.size.y * 0.5f, 0f)); // a little easier to hit
            p.z = b.center.z;
            return b.Contains(p);
        }

        public void OnMouseUIDown() => PanelToggle.Toggle();

        public void OnMouseUIUp(Vector3 position) { }

        public void OnMouseUIRollOver()
        {
            if (_label != null) _label.color = Color.Lerp(_colour, Color.yellow, 0.6f);
        }

        public void OnMouseUIRollOut()
        {
            if (_label != null) _label.color = _colour;
        }
    }

    /// <summary>Adds the Hide/Show label to the prep panel (Kitchen.ParametersDisplayView).</summary>
    [HarmonyPatch]
    internal static class ParametersDisplayView_UpdateData_Patch
    {
        private static FieldInfo _bonusSetField;
        private static FieldInfo _groupSizeField;
        private static bool _warned;

        static bool Prepare()
        {
            Type view = AccessTools.TypeByName("Kitchen.ParametersDisplayView");
            _bonusSetField = view == null ? null : AccessTools.Field(view, "BonusSetModule");
            _groupSizeField = view == null ? null : AccessTools.Field(view, "GroupSize");
            if (_bonusSetField == null || _groupSizeField == null)
            {
                Debug.LogWarning($"[{Mod.Name}] Prep panel not found (game update?); no Hide/Show button.");
                return false; // skip this patch only
            }
            return true;
        }

        // The view has two UpdateData methods (its own, taking ViewData, and the base class's),
        // so name the parameter type to pick its own.
        static MethodBase TargetMethod()
        {
            Type view = AccessTools.TypeByName("Kitchen.ParametersDisplayView");
            Type data = AccessTools.Inner(view, "ViewData");
            return AccessTools.DeclaredMethod(view, "UpdateData", new[] { data });
        }

        static void Postfix(Component __instance)
        {
            try
            {
                if (!(_bonusSetField.GetValue(__instance) is DecorationBonusSetElement list)) return;
                if (!(_groupSizeField.GetValue(__instance) is TextMeshPro template)) return;
                PanelButton.Attach(__instance, list, template)?.Refresh();
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning($"[{Mod.Name}] Couldn't add the Hide/Show button: {e.Message}");
                }
            }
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
                int index = 0;
                foreach (DecorationType type in DecorationValues.Types)
                {
                    if (type == DecorationType.Null) continue;

                    int points = values[type];
                    bool isTheme = (themes & type) == type;
                    if (points <= 0 && !isTheme) continue;

                    int levels = isTheme
                        ? MaxLevel
                        : Mathf.Clamp(values.GetBonusLevel(type), 1, MaxLevel);

                    for (int level = 1; level <= levels; level++)
                    {
                        SetModule.Invoke(__instance, new object[] { index++, type, level, points });
                    }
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
