using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JibbersCore
{
    /// <summary>
    /// Map mods: JibbersMods/&lt;id&gt;/maps/*.json, files exported with the game's own map tools (Jibbers.MapTools.MapData).
    /// The demo build contains the MapData format and MapLoadEvent but no code that loads a map from disk (custom
    /// maps are a full-game feature), so for now map mods are discovered, validated and listed only.
    /// </summary>
    public static class Maps
    {
        public sealed class MapFile { public string ModId, Path, Name; public long Bytes; }
        public static readonly List<MapFile> Found = new();
        public const string Status = "Map loading needs the full game: the demo has no custom-map loader.";

        internal static void Register(LoadedMod mod)
        {
            string dir = Path.Combine(mod.Folder, "maps");
            var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json") : new string[0];
            foreach (var f in files)
                Found.Add(new MapFile { ModId = mod.Id, Path = f, Name = Path.GetFileNameWithoutExtension(f), Bytes = new FileInfo(f).Length });
            Core.Log.Msg($"{mod.Id}: {files.Length} map file(s). {Status}");
        }
    }
}
