# Phase 3: manager GUI click-through (2026-12-01, 19:10–19:16)

Done by clicking the buttons in `dist/Jibbers Mod Manager.app`, not through `--cli`.

| Step | Button | Result | Evidence |
|---|---|---|---|
| Repair loader | Setup > Repair loader > Continue | Log: "Copying MelonLoader, bootstrap, launcher and JibbersCore…", "Ad-hoc re-signing", "Loader installed."; `Mods/JibbersCore.dll` mtime changed to 19:11 | 1-repair-loader-done.jpg |
| List mods | Installed tab | Candy Snow, Hello Jibbers, Low Gravity listed with versions, type and online-safety | 2-installed-toggle-lowgravity.jpg |
| Toggle a mod | Low Gravity switch | Log "Low Gravity: enabled (mods.lock.json updated)"; lock file shows `"lowgravity": true` | 2-installed-toggle-lowgravity.jpg |
| Play modded | Play > Play modded | Log "Started Jibbers with mods - pid 26209"; Latest.log streams into the pane; game shows "JibbersCore 0.1.0 · 2 mod(s) active"; Latest.log has "Support Module Loaded" and "lowgravity: loaded, state=Active" (the toggle took effect) | 3-play-modded-log.jpg, 4-game-launched-from-manager.jpg, play-modded-Latest.log |
| Toggle back | Low Gravity switch (rebuilt app) | "Low Gravity: disabled"; lock file `"lowgravity": false` | 5-installed-on-off-labels-lowgravity-off.jpg |
| Browse | Browse tab | Index read from inside the app bundle; all three mods show Installed | 6-browse-bundled-index.jpg |

Bugs found and fixed during the click-through:
- The switch label "Enabled" sat on every row, even for mods that were off, so it read like a status. It now shows On/Off next to a label-less switch.
- After a rebuild the app froze at launch with no window: `loadIndex()` read `~/Documents/.../index/mods.json` on the main thread, and the newly re-signed app was waiting on the macOS Documents-access prompt. The index and packages are now bundled in the app, and the index loads off the main thread.
