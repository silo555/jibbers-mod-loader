using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppSteamworks;

namespace JibbersCore
{
    /// <summary>
    /// Keeps gameplay mods out of anything other players can see.
    /// - Entering a Steam lobby (create or join) suspends every gameplay mod until the lobby is left.
    /// - A leaderboard score upload is blocked while any gameplay mod is active.
    /// The Jibbers demo ships without multiplayer and its game code never calls these, but the full game uses the
    /// same Steamworks.NET entry points, so the guard hooks the library rather than game classes (whose names are
    /// obfuscated and change between builds).
    /// </summary>
    public static class OnlineGuard
    {
        public static bool IsOnline => _reasons > 0 || _simulated;
        public static string Reason { get; private set; } = "";
        public static int BlockedLeaderboardUploads { get; private set; }
        private static int _reasons;
        private static bool _simulated;

        internal static void Install(HarmonyLib.Harmony harmony)
        {
            Patch(harmony, typeof(SteamMatchmaking), nameof(SteamMatchmaking.CreateLobby), nameof(EnterLobby_Prefix));
            Patch(harmony, typeof(SteamMatchmaking), nameof(SteamMatchmaking.JoinLobby), nameof(EnterLobby_Prefix));
            Patch(harmony, typeof(SteamMatchmaking), nameof(SteamMatchmaking.LeaveLobby), nameof(LeaveLobby_Prefix));
            Patch(harmony, typeof(SteamUserStats), nameof(SteamUserStats.UploadLeaderboardScore), nameof(UploadScore_Prefix));
        }

        private static void Patch(HarmonyLib.Harmony harmony, Type type, string method, string prefix)
        {
            try
            {
                var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(OnlineGuard).GetMethod(prefix, BindingFlags.NonPublic | BindingFlags.Static)));
                Core.Log.Msg($"Online guard hooked {type.Name}.{method}");
            }
            catch (Exception e)
            {
                Core.Log.Error($"Online guard could not hook {type.Name}.{method}: {e.Message}");
            }
        }

        private static void EnterLobby_Prefix() => Enter("Steam lobby");
        private static void LeaveLobby_Prefix() => Leave("left Steam lobby");

        // Returning false skips the real upload; __result stays default (an invalid SteamAPICall_t), which callers
        // already have to handle because Steam returns it when the call fails
        private static bool UploadScore_Prefix()
        {
            if (!ModRegistry.AnyGameplayModActive)
                return true;
            BlockedLeaderboardUploads++;
            Core.Log.Warning($"Blocked a leaderboard score upload because gameplay mods are active ({BlockedLeaderboardUploads} blocked this session)");
            return false;
        }

        /// <summary>F1 menu test switch: behaves exactly like joining a lobby, without contacting Steam.</summary>
        public static void SetSimulated(bool on)
        {
            if (on == _simulated) return;
            _simulated = on;
            if (on) Suspend("simulated online session");
            else if (_reasons == 0) Resume("simulated online session ended");
        }

        private static void Enter(string why)
        {
            _reasons++;
            Suspend(why);
        }

        private static void Leave(string why)
        {
            if (_reasons > 0) _reasons--;
            if (!IsOnline) Resume(why);
        }

        private static void Suspend(string why)
        {
            Reason = why;
            int n = 0;
            foreach (var m in ModRegistry.Mods.Where(m => m.IsGameplay && m.State == ModState.Active))
            {
                ModRegistry.Deactivate(m, ModState.SuspendedOnline);
                n++;
            }
            Core.Log.Warning($"Online ({why}): suspended {n} gameplay mod(s)");
        }

        private static void Resume(string why)
        {
            Reason = "";
            int n = 0;
            foreach (var m in ModRegistry.Mods.Where(m => m.State == ModState.SuspendedOnline && m.EnabledByUser))
            {
                m.State = ModState.Disabled;
                ModRegistry.Activate(m);
                n++;
            }
            Core.Log.Msg($"Offline ({why}): resumed {n} mod(s)");
        }
    }
}
