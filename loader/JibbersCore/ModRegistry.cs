using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using MelonLoader;

namespace JibbersCore
{
    /// <summary>Finds mod folders, reads manifests and the lock file, orders by dependencies and loads enabled mods.</summary>
    public static class ModRegistry
    {
        public static string ModsDir { get; private set; }
        public static string LockPath => Path.Combine(ModsDir, "mods.lock.json");
        public static IReadOnlyList<LoadedMod> Mods => _mods;
        private static readonly List<LoadedMod> _mods = new();
        private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

        public static bool AnyGameplayModActive => _mods.Any(m => m.IsGameplay && m.State == ModState.Active);

        internal static void Init(string gameRoot)
        {
            ModsDir = Path.Combine(gameRoot, "JibbersMods");
            Directory.CreateDirectory(ModsDir);
        }

        internal static void Discover()
        {
            _mods.Clear();
            var enabled = ReadLock();
            foreach (var dir in Directory.GetDirectories(ModsDir).OrderBy(d => d))
            {
                string manifestPath = Path.Combine(dir, "mod.json");
                if (!File.Exists(manifestPath))
                    continue;

                var entry = new LoadedMod { Folder = dir };
                try
                {
                    entry.Manifest = JsonSerializer.Deserialize<ModManifest>(File.ReadAllText(manifestPath), Json);
                    if (string.IsNullOrWhiteSpace(entry.Manifest?.Id))
                        throw new Exception("mod.json has no id");
                    entry.Manifest.Name ??= entry.Manifest.Id;
                    entry.Manifest.Type = (entry.Manifest.Type ?? "code").ToLowerInvariant();
                    // Gameplay is the safe default: only assets mods may declare themselves online-safe
                    if (entry.Manifest.Type == "code" && entry.Manifest.OnlineSafe)
                    {
                        Core.Log.Warning($"{entry.Manifest.Id}: code mods are never online-safe, treating onlineSafe as false");
                        entry.Manifest.OnlineSafe = false;
                    }
                }
                catch (Exception e)
                {
                    entry.Manifest ??= new ModManifest { Id = Path.GetFileName(dir), Name = Path.GetFileName(dir) };
                    entry.State = ModState.Failed;
                    entry.Error = "Bad mod.json: " + e.Message;
                }

                // Mods missing from the lock file start enabled, so a freshly installed mod works
                entry.EnabledByUser = !enabled.TryGetValue(entry.Manifest.Id, out bool on) || on;
                _mods.Add(entry);
                Core.Log.Msg($"Found mod {entry.Manifest.Id} v{entry.Manifest.Version} ({entry.Manifest.Type}, {(entry.IsGameplay ? "gameplay" : "online-safe")}) enabled={entry.EnabledByUser}{(entry.Error != null ? " ERROR: " + entry.Error : "")}");
            }
            SortByDependencies();
        }

        private static void SortByDependencies()
        {
            var byId = _mods.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
            var ordered = new List<LoadedMod>();
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Visit(LoadedMod m)
            {
                if (done.Contains(m.Id)) return;
                if (!visiting.Add(m.Id)) { Fail(m, "dependency cycle"); return; }
                foreach (var dep in m.Manifest.Dependencies ?? new List<string>())
                {
                    if (!byId.TryGetValue(dep, out var d)) { Fail(m, $"missing dependency '{dep}'"); continue; }
                    if (!d.EnabledByUser) { Fail(m, $"dependency '{dep}' is disabled"); continue; }
                    Visit(d);
                    if (d.State == ModState.Failed) Fail(m, $"dependency '{dep}' failed");
                }
                visiting.Remove(m.Id);
                done.Add(m.Id);
                ordered.Add(m);
            }

            foreach (var m in _mods) Visit(m);
            _mods.Clear();
            _mods.AddRange(ordered);
        }

        private static void Fail(LoadedMod m, string why)
        {
            m.State = ModState.Failed;
            m.Error ??= why;
        }

        /// <summary>Loads every mod's code/assets. One broken mod never stops the others.</summary>
        internal static void LoadAll()
        {
            foreach (var m in _mods)
            {
                if (m.State == ModState.Failed)
                {
                    Core.Log.Error($"{m.Id}: not loaded: {m.Error}");
                    continue;
                }
                try
                {
                    switch (m.Manifest.Type)
                    {
                        case "code": LoadCode(m); break;
                        case "assets": AssetOverrides.Register(m); break;
                        case "map": Maps.Register(m); break;
                        default: throw new Exception($"unknown type '{m.Manifest.Type}'");
                    }
                    if (m.EnabledByUser && !OnlineGuard.IsOnline)
                        Activate(m);
                    else if (m.EnabledByUser)
                        m.State = m.IsGameplay ? ModState.SuspendedOnline : ModState.Active;
                    Core.Log.Msg($"{m.Id}: loaded, state={m.State}");
                }
                catch (Exception e)
                {
                    Fail(m, e.Message);
                    Core.Log.Error($"{m.Id}: failed to load: {e}");
                }
            }
        }

        private static void LoadCode(LoadedMod m)
        {
            string dll = Path.Combine(m.Folder, m.Manifest.Entry ?? m.Manifest.Id + ".dll");
            if (!File.Exists(dll))
                throw new FileNotFoundException("mod dll not found", dll);
            var asm = Assembly.LoadFrom(dll);
            var type = asm.GetTypes().FirstOrDefault(t => typeof(JibbersMod).IsAssignableFrom(t) && !t.IsAbstract && t.IsPublic)
                ?? throw new Exception($"{Path.GetFileName(dll)} has no public JibbersMod subclass");
            var mod = (JibbersMod)Activator.CreateInstance(type);
            mod.Manifest = m.Manifest;
            mod.Folder = m.Folder;
            mod.Log = new MelonLogger.Instance(m.Manifest.Name);
            mod.Entry = m;
            m.Instance = mod;
            mod.OnLoad();
        }

        internal static void Activate(LoadedMod m)
        {
            if (m.State == ModState.Active || m.State == ModState.Failed) return;
            m.State = ModState.Active;
            Safe(m, () => m.Instance?.OnEnabled(), "OnEnabled");
            if (m.Manifest.Type == "assets") AssetOverrides.ApplyAll();
        }

        internal static void Deactivate(LoadedMod m, ModState newState)
        {
            if (m.State != ModState.Active) { if (m.State != ModState.Failed) m.State = newState; return; }
            m.State = newState;
            Safe(m, () => m.Instance?.OnDisabled(), "OnDisabled");
            if (m.Manifest.Type == "assets") AssetOverrides.ApplyAll();
        }

        /// <summary>Toggle from the F1 menu. Persists to mods.lock.json, the same file the manager writes.</summary>
        public static void SetEnabled(LoadedMod m, bool on)
        {
            m.EnabledByUser = on;
            if (on && !(OnlineGuard.IsOnline && m.IsGameplay)) Activate(m);
            else if (on) m.State = ModState.SuspendedOnline;
            else Deactivate(m, ModState.Disabled);
            WriteLock();
            Core.Log.Msg($"{m.Id}: {(on ? "enabled" : "disabled")} from menu, state={m.State}");
        }

        internal static void Safe(LoadedMod m, Action a, string what)
        {
            try { a(); }
            catch (Exception e)
            {
                Core.Log.Error($"{m.Id}.{what} threw: {e}");
                m.Error = $"{what}: {e.Message}";
            }
        }

        private static Dictionary<string, bool> ReadLock()
        {
            try
            {
                if (File.Exists(LockPath))
                {
                    var doc = JsonSerializer.Deserialize<LockFile>(File.ReadAllText(LockPath), Json);
                    return new Dictionary<string, bool>(doc?.Enabled ?? new(), StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception e) { Core.Log.Warning($"Could not read {LockPath}: {e.Message}"); }
            return new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        }

        private static void WriteLock()
        {
            var doc = new LockFile { Enabled = _mods.ToDictionary(m => m.Id, m => m.EnabledByUser) };
            File.WriteAllText(LockPath, JsonSerializer.Serialize(doc, Json));
        }

        public sealed class LockFile
        {
            [System.Text.Json.Serialization.JsonPropertyName("enabled")]
            public Dictionary<string, bool> Enabled { get; set; } = new();
        }
    }
}
