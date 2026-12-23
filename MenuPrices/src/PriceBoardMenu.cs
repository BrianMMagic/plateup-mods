using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Kitchen;
using Kitchen.Modules;
using UnityEngine;

namespace MenuPrices
{
    /// <summary>
    /// What the live board layout can do with the page. The layout code lives in
    /// BoardLayout.live (a separate DLL loaded from bytes), so it can be rebuilt and picked
    /// up while the game runs: close and reopen the board page to see a new build.
    /// </summary>
    public interface IBoardPage
    {
        ModuleList List { get; }
        void AddLabel(string text);
        void AddInfo(string text);
        SelectElement AddSelect<T>(Option<T> option);
        ButtonElement AddButton(string label, Action onClick, float scale = 1f, float padding = 0.2f);
        TElement New<TElement>(bool addToList) where TElement : Element;
        string BackLabel { get; }
        void Back();
        void Reopen();

        /// <summary>
        /// Opens the game's text box (the one used for naming profiles). onDone gets the text,
        /// or null if cancelled; the board reopens afterwards. Returns false if there's no text box here.
        /// </summary>
        bool RequestTextInput(string title, string current, int maxLength, Action<string> onDone);
    }

    /// <summary>
    /// "Menu Prices Board" page. Its contents come from BoardLayout.live; see <see cref="BoardHost"/>.
    /// </summary>
    public class PriceBoardMenu : Menu<MenuAction>, IBoardPage
    {
        /// <summary>Item IDs on the current run's menu; filled by <see cref="TrackTodaysMenu"/>.</summary>
        public static readonly HashSet<int> TodaysMenu = new HashSet<int>();

        public PriceBoardMenu(Transform container, ModuleList module_list) : base(container, module_list) { }

        public override void Setup(int player_id)
        {
            if (Session.HostIdentifier != 0)
            {
                base.AddLabel("Menu Prices Board");
                base.AddInfo("Only the host can change prices. The host's prices apply to everyone.");
                AddButton(BackLabel, Back);
                return;
            }

            string error = BoardHost.Build(this);
            if (error != null)
            {
                base.AddLabel("Menu Prices Board");
                base.AddInfo(error);
                AddButton(BackLabel, Back);
            }
        }

        // IBoardPage: thin wrappers over the game's own (protected) menu helpers.
        public ModuleList List => ModuleList;
        void IBoardPage.AddLabel(string text) => base.AddLabel(text);
        void IBoardPage.AddInfo(string text) => base.AddInfo(text);
        SelectElement IBoardPage.AddSelect<T>(Option<T> option) => base.AddSelect(option);
        public ButtonElement AddButton(string label, Action onClick, float scale = 1f, float padding = 0.2f) =>
            base.AddButton(label, _ => onClick(), 0, scale, padding);
        TElement IBoardPage.New<TElement>(bool addToList) => base.New<TElement>(addToList);
        public string BackLabel => Localisation["MENU_BACK_SETTINGS"];
        public void Back() => RequestPreviousMenu();
        public void Reopen() => RequestSubMenu(typeof(PriceBoardMenu), skip_stack: true);

        public bool RequestTextInput(string title, string current, int maxLength, Action<string> onDone)
        {
            if (TextInputView.Main == null) return false;
            // Same pattern the game uses for naming profiles: an empty holder menu while the box is open.
            RequestSubMenu(typeof(TextEntryMainMenu), skip_stack: true);
            TextInputView.RequestTextInput(title, current ?? "", maxLength, (result, text) =>
            {
                try { onDone?.Invoke(result == TextInputView.TextInputState.TextEntryComplete ? text : null); }
                catch (Exception e) { Debug.LogWarning($"[MenuPrices] Search box: {e.Message}"); }
                Reopen();
            });
            return true;
        }
    }

    /// <summary>
    /// Loads BoardLayout.live (next to MenuPrices.dll) and calls
    /// MenuPrices.Live.BoardLayout.Build(IBoardPage). The file is re-read whenever it changes,
    /// from bytes, so a new build replaces the old one without restarting the game.
    /// </summary>
    public static class BoardHost
    {
        public const string FileName = "BoardLayout.live";

        private static DateTime _stamp;
        private static MethodInfo _build;
        private static int _loads;

        /// <summary>Builds the page; returns an error message to show, or null when it worked.</summary>
        public static string Build(IBoardPage page)
        {
            string path = FindFile();
            if (path == null)
                return $"{FileName} is missing from the Mods\\MenuPrices folder. Reinstall the mods.";

            try
            {
                DateTime stamp = File.GetLastWriteTimeUtc(path);
                if (_build == null || stamp != _stamp)
                {
                    Assembly asm = Assembly.Load(File.ReadAllBytes(path));
                    Type type = asm.GetType("MenuPrices.Live.BoardLayout", true);
                    _build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static);
                    if (_build == null) return "BoardLayout.Build not found.";
                    _stamp = stamp;
                    _loads++;
                    Debug.Log($"[MenuPrices] Loaded board layout #{_loads} ({asm.GetName().Version}) from {path}");
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[MenuPrices] Could not load {FileName}: {e}");
                return $"Could not load the board layout: {e.GetType().Name}";
            }

            try
            {
                _build.Invoke(null, new object[] { page });
                return null;
            }
            catch (Exception e)
            {
                Exception inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                Debug.LogError($"[MenuPrices] Board layout failed: {inner}");
                return $"Board layout error: {inner.GetType().Name}: {inner.Message}";
            }
        }

        private static string FindFile()
        {
            var dirs = new List<string>();
            try
            {
                string loc = typeof(BoardHost).Assembly.Location;
                if (!string.IsNullOrEmpty(loc)) dirs.Add(Path.GetDirectoryName(loc));
            }
            catch { }
            dirs.Add(Path.Combine(Application.dataPath, "..", "Mods", "MenuPrices"));
            return dirs.Select(d => Path.Combine(d, FileName)).FirstOrDefault(File.Exists);
        }
    }

    /// <summary>Keeps <see cref="PriceBoardMenu.TodaysMenu"/> in step with the run's menu items.</summary>
    public class TrackTodaysMenu : GenericSystemBase, KitchenMods.IModSystem
    {
        private Unity.Entities.EntityQuery _menuItems;
        private float _next;

        protected override void Initialise()
        {
            base.Initialise();
            _menuItems = GetEntityQuery(typeof(CMenuItem));
        }

        protected override void OnUpdate()
        {
            if (UnityEngine.Time.realtimeSinceStartup < _next) return;
            _next = UnityEngine.Time.realtimeSinceStartup + 1f;

            PriceBoardMenu.TodaysMenu.Clear();
            using (var items = _menuItems.ToComponentDataArray<CMenuItem>(Unity.Collections.Allocator.Temp))
            {
                foreach (CMenuItem item in items)
                    PriceBoardMenu.TodaysMenu.Add(item.Item);
            }
        }
    }
}
