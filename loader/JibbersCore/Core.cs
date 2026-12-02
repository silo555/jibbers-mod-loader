using System;
using System.Linq;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

[assembly: MelonInfo(typeof(JibbersCore.Core), "JibbersCore", "0.1.0", "silas")]
[assembly: MelonGame("GWorks", "Jibbers")]

namespace JibbersCore
{
    /// <summary>MelonLoader entry point. Loads Jibbers mods from JibbersMods/ and drives their lifecycle.</summary>
    public sealed class Core : MelonMod
    {
        internal static MelonLogger.Instance Log;
        public const string VersionText = "0.1.0";
        private static bool _legacyInputWorks = true;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            ModRegistry.Init(MelonEnvironment.GameRootDirectory);
            Log.Msg($"JibbersCore {VersionText} starting, mods folder: {ModRegistry.ModsDir}");
            OnlineGuard.Install(HarmonyInstance);
            ModRegistry.Discover();
            ModRegistry.LoadAll();
            Log.Msg($"{ModRegistry.Mods.Count} mod(s) found, {ModRegistry.Mods.Count(m => m.State == ModState.Active)} active, {ModRegistry.Mods.Count(m => m.State == ModState.Failed)} failed");
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            Log.Msg($"Scene loaded: {sceneName} ({buildIndex})");
            AssetOverrides.ApplyAll();
            JibbersPhysics.Apply(force: true);
            foreach (var m in ModRegistry.Mods.Where(m => m.State == ModState.Active && m.Instance != null))
                ModRegistry.Safe(m, () => m.Instance.OnSceneLoaded(sceneName), "OnSceneLoaded");
        }

        public override void OnUpdate()
        {
            if (KeyDown(KeyCode.F1))
            {
                Menu.Open = !Menu.Open;
                Log.Msg($"Mod menu {(Menu.Open ? "opened" : "closed")}");
            }

            JibbersPhysics.Tick();
            foreach (var m in ModRegistry.Mods)
                if (m.State == ModState.Active && m.Instance != null)
                    ModRegistry.Safe(m, m.Instance.OnUpdate, "OnUpdate");
        }

        public override void OnGUI() => Menu.Draw();

        /// <summary>Legacy input if the build enables it, otherwise IMGUI key events.</summary>
        public static bool KeyDown(KeyCode key)
        {
            if (_legacyInputWorks)
            {
                try { return Input.GetKeyDown(key); }
                catch (Exception e)
                {
                    _legacyInputWorks = false;
                    Log.Warning($"Legacy Input unavailable ({e.GetType().Name}); using GUI key events for the F1 menu");
                }
            }
            return Menu.TakeKey(key);
        }
    }
}
