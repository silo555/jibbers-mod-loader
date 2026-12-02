# Why the real lobby test can't run in the Jibbers Demo (checked 2026-12-01)
1. The game's own welcome screen lists Multiplayer under 'Not included in the demo' (demo-welcome-no-multiplayer.jpg).
2. The demo's game code (Assembly-CSharp, 41,621 dumped lines) has no lobby/leaderboard/multiplayer/matchmaking references:
   grep -ciE 'lobby|leaderboard|multiplayer|matchmak|UploadLeaderboard' Assembly-CSharp.dump.txt -> 0
3. The main menu has no multiplayer entry: Play, Get Full Game, Options, Controls, About, Quit (candysnow-main-menu.jpg).
4. So the guard was tested with the F1 simulated session, which runs the same suspend/resume code as the Steam lobby hooks (guard-online-lowgravity-paused-candysnow-on.jpg, Latest-airtime-and-guard.log). The Steamworks hooks themselves are installed at startup: see 'Online guard hooked SteamMatchmaking.CreateLobby/JoinLobby/LeaveLobby' and 'SteamUserStats.UploadLeaderboardScore' in the logs.
