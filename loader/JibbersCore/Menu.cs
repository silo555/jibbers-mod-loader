using System;
using System.Linq;
using UnityEngine;

namespace JibbersCore
{
    /// <summary>The in-game mod menu (F1) and the "Mods off: online" badge.</summary>
    internal static class Menu
    {
        public static bool Open;
        private static string _selected;
        private static string _status = "";
        private static float _height = 400;
        private const float W = 460;

        private static readonly System.Collections.Generic.HashSet<KeyCode> PendingKeys = new();

        public static bool TakeKey(KeyCode key) => PendingKeys.Remove(key);

        public static void Draw()
        {
            // Scale everything to a 1080p-tall virtual screen so the menu is readable on Retina displays
            float scale = Mathf.Max(1f, Screen.height / 1080f) * 1.25f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float sw = Screen.width / scale, sh = Screen.height / scale;

            var ev = Event.current;
            if (ev != null && ev.type == EventType.KeyDown && ev.keyCode != KeyCode.None)
                PendingKeys.Add(ev.keyCode);

            if (OnlineGuard.IsOnline && ModRegistry.Mods.Any(m => m.State == ModState.SuspendedOnline))
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 0.75f, 0.2f);
                GUI.Box(new Rect(sw - 230, 10, 220, 28), "Mods off: online");
                GUI.color = old;
            }

            if (!Open)
            {
                GUI.Label(new Rect(8, sh - 24, 420, 22), $"JibbersCore {Core.VersionText} · {ModRegistry.Mods.Count(m => m.State == ModState.Active)} mod(s) active · F1 menu");
                return;
            }

            const float x = 20, y = 20;
            GUI.Box(new Rect(x, y, W, _height), $"Jibbers Mods  (JibbersCore {Core.VersionText})");
            var gui = new ModGui(x + 12, y + 28, W - 24);

            if (ModRegistry.Mods.Count == 0)
                gui.Label("No mods installed. Use Jibbers Mod Manager to add some.");

            foreach (var m in ModRegistry.Mods)
            {
                string state = m.State switch
                {
                    ModState.Active => "on",
                    ModState.Disabled => "off",
                    ModState.SuspendedOnline => "paused (online)",
                    _ => "FAILED",
                };
                GUI.Label(new Rect(gui.X, gui.Y, W * 0.62f, ModGui.Row), $"{m.Manifest.Name} {m.Manifest.Version} [{m.Manifest.Type}] - {state}");
                if (m.State != ModState.Failed && GUI.Button(new Rect(gui.X + W * 0.63f, gui.Y, 70, ModGui.Row - 2), m.EnabledByUser ? "Disable" : "Enable"))
                    ModRegistry.SetEnabled(m, !m.EnabledByUser);
                if (m.Instance != null && GUI.Button(new Rect(gui.X + W * 0.63f + 74, gui.Y, 76, ModGui.Row - 2), _selected == m.Id ? "Hide" : "Settings"))
                    _selected = _selected == m.Id ? null : m.Id;
                gui.Y += ModGui.Row;

                if (m.Error != null)
                    gui.Label("   " + m.Error);
                if (_selected == m.Id && m.Instance != null)
                {
                    gui.X += 14; gui.Width -= 14;
                    ModRegistry.Safe(m, () => m.Instance.DrawSettings(gui), "DrawSettings");
                    gui.X -= 14; gui.Width += 14;
                    gui.Space(4);
                }
            }

            if (Maps.Found.Count > 0)
            {
                gui.Space();
                gui.Label($"Maps found: {string.Join(", ", Maps.Found.Select(f => f.Name))}");
                gui.Label(Maps.Status);
            }

            gui.Space();
            gui.Label($"Online guard: {(OnlineGuard.IsOnline ? "ONLINE - " + OnlineGuard.Reason : "offline")} · leaderboard uploads blocked: {OnlineGuard.BlockedLeaderboardUploads}");
            if (gui.Button(OnlineGuard.IsOnline ? "Stop simulated online session" : "Test: simulate online session"))
                OnlineGuard.SetSimulated(!OnlineGuard.IsOnline);
            if (gui.Button("Dump asset names to JibbersMods/asset-names.txt"))
            {
                try { _status = "Wrote " + AssetOverrides.DumpNames(); }
                catch (Exception e) { _status = "Dump failed: " + e.Message; }
                Core.Log.Msg(_status);
            }
            if (_status.Length > 0) gui.Label(_status);
            _height = gui.Y - y + 8;
        }
    }
}
