using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;

namespace JibbersCore
{
    /// <summary>
    /// Assets mods: JibbersMods/&lt;id&gt;/assets/textures/&lt;textureName&gt;.png replaces that texture on every
    /// material using it, and assets/colors.json ({"materialName": "#RRGGBB"}) tints materials. Originals are
    /// remembered and put back when the mod is turned off. Use "Dump asset names" in the F1 menu to find names.
    /// Audio (FMOD banks) is swapped as files by the manager, because FMOD reads banks straight from disk.
    /// </summary>
    public static class AssetOverrides
    {
        private sealed class Pack
        {
            public LoadedMod Mod;
            public Dictionary<string, string> Textures = new(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, Color> Colors = new(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly List<Pack> Packs = new();
        private static readonly Dictionary<string, Texture2D> Loaded = new();
        // (material, property) -> original texture / color, for restoring
        private static readonly Dictionary<(IntPtr, string), Texture> OriginalTextures = new();
        private static readonly Dictionary<(IntPtr, string), Color> OriginalColors = new();
        private static readonly string[] ColorProps = { "_BaseColor", "_Color" };
        public static int LastTexturesReplaced { get; private set; }
        public static int LastColorsChanged { get; private set; }

        internal static void Register(LoadedMod mod)
        {
            var pack = new Pack { Mod = mod };
            string texDir = Path.Combine(mod.Folder, "assets", "textures");
            if (Directory.Exists(texDir))
                foreach (var f in Directory.GetFiles(texDir, "*.png"))
                    pack.Textures[Path.GetFileNameWithoutExtension(f)] = f;

            string colors = Path.Combine(mod.Folder, "assets", "colors.json");
            if (File.Exists(colors))
                foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(colors)))
                    if (ColorUtility.TryParseHtmlString(v, out var c)) pack.Colors[k] = c;
                    else Core.Log.Warning($"{mod.Id}: bad color '{v}' for '{k}'");

            Packs.Add(pack);
            Core.Log.Msg($"{mod.Id}: {pack.Textures.Count} texture override(s), {pack.Colors.Count} color override(s)");
        }

        /// <summary>Re-applies every active pack (later packs win) and restores what inactive packs changed.</summary>
        internal static void ApplyAll()
        {
            var textures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Packs.Where(p => p.Mod.State == ModState.Active))
            {
                foreach (var (k, v) in p.Textures) textures[k] = v;
                foreach (var (k, v) in p.Colors) colors[k] = v;
            }

            int tex = 0, col = 0;
            foreach (var mat in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (mat == null) continue;
                IntPtr mp = mat.Pointer;

                foreach (string prop in mat.GetTexturePropertyNames())
                {
                    var key = (mp, prop);
                    Texture current = mat.GetTexture(prop);
                    Texture original = OriginalTextures.TryGetValue(key, out var o) ? o : current;
                    if (original == null) continue;

                    if (textures.TryGetValue(original.name, out string file))
                    {
                        OriginalTextures[key] = original;
                        var replacement = LoadPng(file, original.name);
                        if (replacement != null && current?.Pointer != replacement.Pointer)
                        {
                            mat.SetTexture(prop, replacement);
                            tex++;
                        }
                    }
                    else if (OriginalTextures.Remove(key))
                        mat.SetTexture(prop, original);
                }

                bool want = colors.TryGetValue(mat.name.Replace(" (Instance)", ""), out var color);
                foreach (string prop in ColorProps)
                {
                    if (!mat.HasProperty(prop)) continue;
                    var key = (mp, prop);
                    if (want)
                    {
                        if (!OriginalColors.ContainsKey(key)) OriginalColors[key] = mat.GetColor(prop);
                        mat.SetColor(prop, color);
                        col++;
                    }
                    else if (OriginalColors.Remove(key, out var orig))
                        mat.SetColor(prop, orig);
                }
            }
            LastTexturesReplaced = tex;
            LastColorsChanged = col;
            if (Packs.Count > 0)
                Core.Log.Msg($"Asset overrides applied: {tex} texture slot(s) replaced, {col} color(s) set");
        }

        private static Texture2D LoadPng(string path, string name)
        {
            if (Loaded.TryGetValue(path, out var t) && t != null) return t;
            t = new Texture2D(2, 2);
            if (!ImageConversion.LoadImage(t, File.ReadAllBytes(path)))
            {
                Core.Log.Error($"Could not decode {path}");
                return null;
            }
            t.name = name + " (modded)";
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Loaded[path] = t;
            return t;
        }

        /// <summary>Writes every texture and material name in memory to JibbersMods/asset-names.txt.</summary>
        public static string DumpNames()
        {
            string path = Path.Combine(ModRegistry.ModsDir, "asset-names.txt");
            using var w = new StreamWriter(path);
            w.WriteLine("# Materials (name -> texture properties)");
            foreach (var mat in Resources.FindObjectsOfTypeAll<Material>().Where(m => m != null).OrderBy(m => m.name))
            {
                var texs = mat.GetTexturePropertyNames().Select(p => (p, t: mat.GetTexture(p))).Where(x => x.t != null)
                    .Select(x => $"{x.p}={x.t.name}");
                w.WriteLine($"{mat.name}\t{string.Join(", ", texs)}");
            }
            w.WriteLine("# Textures");
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => t != null).Select(t => $"{t.name}\t{t.width}x{t.height}").Distinct().OrderBy(s => s))
                w.WriteLine(t);
            return path;
        }
    }
}
