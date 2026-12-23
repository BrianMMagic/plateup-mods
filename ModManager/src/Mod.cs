using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Kitchen;
using KitchenMods;
using PreferenceSystem;
using UnityEngine;

namespace ModManager
{
    /// <summary>
    /// Mod Manager: Options ==> PreferenceSystem ==> Mod Manager lists every folder in the game's
    /// Mods folder with an On/Off switch.
    ///
    /// The game loads every .dll in Mods when it starts and has no on/off list of its own, and a
    /// loaded mod can't be unloaded. So "Off" renames the mod's files from X.dll to X.dll.off
    /// (the game only loads .dll files), "On" renames them back, and either takes effect the next
    /// time PlateUp starts. The files on disk are the only record; nothing else is stored.
    ///
    /// Always on, not listed as switchable: this mod (switching it off would remove the switch to
    /// turn it back on) and PreferenceSystem (the menu itself, and the Harmony copy other mods use).
    /// </summary>
    public class Mod : IModInitializer
    {
        public const string Guid = "brian.modmanager";
        public const string Name = "Mod Manager";
        public const string Version = "1.0.0";

        public void PostActivate(KitchenMods.Mod mod) => Debug.Log($"[{Name}] v{Version} loaded.");
        public void PreInject() { }
        public void PostInject() { }
    }

    /// <summary>
    /// Registers the menu on the first frame, once every mod (including PreferenceSystem, which
    /// loads after this one alphabetically) has finished starting up.
    /// </summary>
    public class RegisterModManagerMenu : GenericSystemBase, IModSystem
    {
        private static bool _done;

        protected override void OnUpdate()
        {
            if (_done) return;
            _done = true;
            try
            {
                ModMenu.Register();
            }
            catch (Exception e)
            {
                Debug.LogError($"[{Mod.Name}] Couldn't add the menu (is PreferenceSystem installed?): {e}");
            }
        }
    }

    internal static class ModFolders
    {
        public const string OffSuffix = ".off";

        /// <summary>Folders that stay on and can't be switched from the menu.</summary>
        public static readonly string[] AlwaysOn = { "ModManager", "PreferenceSystem", "Harmony" };

        /// <summary>Same folder the game reads: &lt;PlateUp&gt;\Mods (next to PlateUp_Data).</summary>
        public static string ModsPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Mods"));

        public static List<string> List()
        {
            if (!Directory.Exists(ModsPath)) return new List<string>();
            return Directory.GetDirectories(ModsPath)
                .Select(Path.GetFileName)
                .Where(n => !n.StartsWith("."))
                .Where(n => HasDll(n, ".dll") || HasDll(n, ".dll" + OffSuffix))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static bool IsAlwaysOn(string folder) =>
            AlwaysOn.Any(a => string.Equals(a, folder, StringComparison.OrdinalIgnoreCase));

        /// <summary>On if the folder has at least one loadable .dll.</summary>
        public static bool IsOn(string folder) => HasDll(folder, ".dll");

        /// <summary>Renames every X.dll to X.dll.off (off) or back (on). Returns files renamed.</summary>
        public static int SetOn(string folder, bool on)
        {
            string dir = Path.Combine(ModsPath, folder);
            string from = on ? "*.dll" + OffSuffix : "*.dll";
            int count = 0;
            foreach (string file in Directory.GetFiles(dir, from, SearchOption.AllDirectories))
            {
                string target = on ? file.Substring(0, file.Length - OffSuffix.Length) : file + OffSuffix;
                if (File.Exists(target)) File.Delete(target); // leftover copy from an earlier switch
                File.Move(file, target);
                count++;
            }
            return count;
        }

        /// <summary>"MenuPrices" ==> "Menu Prices".</summary>
        public static string Pretty(string folder) => Regex.Replace(folder, "(?<=[a-z])(?=[A-Z])", " ");

        private static bool HasDll(string folder, string extension)
        {
            string dir = Path.Combine(ModsPath, folder);
            return Directory.Exists(dir)
                && Directory.GetFiles(dir, "*" + extension, SearchOption.AllDirectories)
                    .Any(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal static class ModMenu
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Register()
        {
            var m = new PreferenceSystemManager(Mod.Guid, Mod.Name);
            List<string> folders = ModFolders.List();

            m.AddLabel("Mod Manager")
             .AddInfo("Turn mods on or off. Changes apply the next time you start PlateUp.");

            var keys = new Dictionary<string, string>();
            foreach (string folder in folders)
            {
                if (ModFolders.IsAlwaysOn(folder)) continue;
                string key = $"mod_{folder}";
                keys[folder] = key;
                string name = ModFolders.Pretty(folder);
                m.AddLabel(name)
                 .AddOption<bool>(key, true, new[] { true, false }, new[] { "On", "Off" },
                     on => Switch(folder, on));
            }

            if (keys.Count == 0)
            {
                m.AddInfo("No other mods found in the Mods folder.");
            }

            m.AddSpacer()
             .AddInfo("Always on: " + string.Join(", ", ModFolders.AlwaysOn.Select(ModFolders.Pretty)) +
                      " (the menu needs them; Restart Day and Theme Bonuses need Harmony, which PreferenceSystem or the Harmony folder provides).");

            m.RegisterMenu(PreferenceSystemManager.MenuType.MainMenu);
            m.RegisterMenu(PreferenceSystemManager.MenuType.PauseMenu);

            // The files decide; overwrite whatever PreferenceSystem had saved.
            foreach (var kv in keys) m.Set<bool>(kv.Value, ModFolders.IsOn(kv.Key));

            Debug.Log($"[{Mod.Name}] Menu added: " +
                string.Join(", ", keys.Keys.Select(f => $"{f}={(ModFolders.IsOn(f) ? "on" : "off")}")));
        }

        private static void Switch(string folder, bool on)
        {
            if (ModFolders.IsOn(folder) == on) return; // nothing to do (e.g. menu set from files)
            try
            {
                int n = ModFolders.SetOn(folder, on);
                Debug.Log($"[{Mod.Name}] {folder} turned {(on ? "on" : "off")} ({n} file(s) renamed). Restart PlateUp to apply.");
            }
            catch (Exception e)
            {
                Debug.LogError($"[{Mod.Name}] Couldn't turn {folder} {(on ? "on" : "off")}: {e.Message}");
            }
        }
    }
}
