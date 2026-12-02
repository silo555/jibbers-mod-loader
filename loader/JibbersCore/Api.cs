using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace JibbersCore
{
    /// <summary>mod.json in JibbersMods/&lt;id&gt;/</summary>
    public sealed class ModManifest
    {
        [JsonPropertyName("id")] public string Id { get; set; }
        [JsonPropertyName("name")] public string Name { get; set; }
        [JsonPropertyName("version")] public string Version { get; set; } = "0.0.0";
        [JsonPropertyName("author")] public string Author { get; set; } = "";
        [JsonPropertyName("description")] public string Description { get; set; } = "";
        [JsonPropertyName("gameVersion")] public string GameVersion { get; set; } = "";
        [JsonPropertyName("dependencies")] public List<string> Dependencies { get; set; } = new();
        /// <summary>code | assets | map</summary>
        [JsonPropertyName("type")] public string Type { get; set; } = "code";
        /// <summary>Gameplay mods must be false. Only purely cosmetic mods may say true.</summary>
        [JsonPropertyName("onlineSafe")] public bool OnlineSafe { get; set; }
        /// <summary>For code mods: the dll inside the mod folder (defaults to &lt;id&gt;.dll).</summary>
        [JsonPropertyName("entry")] public string Entry { get; set; }
    }

    public enum ModState { Disabled, Active, SuspendedOnline, Failed }

    /// <summary>Base class for code mods. One public non-abstract subclass per mod dll.</summary>
    public abstract class JibbersMod
    {
        public ModManifest Manifest { get; internal set; }
        public string Folder { get; internal set; }
        public MelonLoader.MelonLogger.Instance Log { get; internal set; }
        public bool IsActive => Entry?.State == ModState.Active;
        internal LoadedMod Entry;

        /// <summary>Called once after the dll is loaded (even if the mod starts disabled).</summary>
        public virtual void OnLoad() { }
        /// <summary>Called when the mod becomes active: on start, when toggled on, or when an online session ends.</summary>
        public virtual void OnEnabled() { }
        /// <summary>Called when the mod is toggled off or suspended because the game went online. Undo every change here.</summary>
        public virtual void OnDisabled() { }
        /// <summary>Every frame while active.</summary>
        public virtual void OnUpdate() { }
        public virtual void OnSceneLoaded(string sceneName) { }
        /// <summary>Draw this mod's settings in the F1 menu.</summary>
        public virtual void DrawSettings(ModGui gui) { }
    }

    /// <summary>Everything the loader knows about one mod folder.</summary>
    public sealed class LoadedMod
    {
        public ModManifest Manifest { get; internal set; }
        public string Folder { get; internal set; }
        public ModState State { get; internal set; } = ModState.Disabled;
        public bool EnabledByUser { get; internal set; }
        public string Error { get; internal set; }
        public JibbersMod Instance { get; internal set; }
        public bool IsGameplay => !Manifest.OnlineSafe;
        public string Id => Manifest.Id;
    }
}
