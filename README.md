# Jibbers Mod Loader + Mod Manager

Mods for the **Jibbers Demo** (Steam app 5430710, Unity 6000.3.12f1 IL2CPP) on Apple Silicon Macs.

- **Loader:** [MelonLoader-AppleSilicon](https://github.com/Igorchk/MelonLoader-AppleSilicon) v0.7.4-hotfix5 with our patch, which makes it work on stripped game binaries like Jibbers'.
- **JibbersCore:** a MelonLoader mod that loads Jibbers mods from `JibbersMods/<id>/`. It provides:
  - the F1 mod menu;
  - the offline guard;
  - physics, asset and rider APIs for mods.
- **Jibbers Mod Manager:** a Mac app (SwiftUI) to install the loader and to install, update, enable and launch mods. It plays the same role Balatro Mod Manager does for Balatro.

## Requirements

- **A Mac with Apple Silicon** (M1 or newer). Intel Macs and Windows aren't supported yet; see [Windows](#windows) below.
- **The Jibbers Demo from Steam**, installed and launched at least once.
- **macOS 14 or newer.**

## Install

1. **Download** `Jibbers-Mod-Manager-mac-arm64.zip` from the [latest release](../../releases/latest), unzip it, and move **Jibbers Mod Manager.app** to Applications.
2. **Allow it to open.** The app isn't notarized by Apple, so macOS blocks it the first time. Pick one:
   - Open it, click **Done**, then go to **System Settings > Privacy & Security** and click **Open Anyway**.
   - Or, in Terminal, run:
     ```
     xattr -dr com.apple.quarantine "/Applications/Jibbers Mod Manager.app"
     ```
3. **Setup tab:**
   - Check that it found your game folder.
   - Click **Make backup now**. This keeps a copy of the original `Jibbers.app`, which **Remove loader** restores.
   - Click **Install loader**. It copies MelonLoader and JibbersCore next to the game, thins the game to arm64 and re-signs it locally.
4. **Browse tab:** install mods. Each download is checked against its sha256 before it's installed.
5. **Installed tab:** turn mods on and off, or delete them.
6. **Play tab:**
   - **Play modded** launches with mods, and the MelonLoader log appears below. The first modded launch takes a minute or two while MelonLoader generates its assemblies.
   - **Play vanilla** launches the untouched game, with no injection.
7. **In game:** press **F1** for the mod menu. It has toggles, per-mod settings (gravity and jump sliders, moon jump), the online-guard test switch and the asset-name dump.

**Optional:** to make Steam's own Play button load mods, copy the launch option from the Setup tab into **Steam > Jibbers Demo > Properties > Launch Options**:
```
"<game folder>/melonloader-launch.sh" %command%
```

A Steam update or **Verify files** restores the original game. The manager then shows a banner with **Re-apply loader**.

**Uninstall:** Setup > **Remove loader (restore original)**, or use Steam > **Verify files**.

## Windows

**Not supported yet.**
- The Mod Manager is a Mac (SwiftUI) app.
- The loader patch fixes a problem in the macOS Apple Silicon build of MelonLoader.

JibbersCore and the mods are ordinary .NET MelonLoader mods, so they *may* work on Windows with stock [MelonLoader](https://github.com/LavaGang/MelonLoader) 0.7.x. This is **untested**, and the game's obfuscated names may differ between the Windows and Mac builds. To try it:
1. Install MelonLoader on the Jibbers Demo with its official installer, then launch the game once and close it.
2. Copy `JibbersCore.dll` from the release into `<game>\Mods\`.
3. Unzip each mod zip from the release into `<game>\JibbersMods\<mod id>\`. For example, `lowgravity-1.2.1.zip` goes into `JibbersMods\lowgravity\`.
4. Launch the game and press F1. If something breaks, please open an issue with `MelonLoader\Latest.log` attached.

The manager also runs from the command line, using the same code as the buttons:
```
"/Applications/Jibbers Mod Manager.app/Contents/MacOS/JibbersModManager" --cli status|backup|install-loader|remove-loader|list|enable <id>|disable <id>|delete <id>|index|install <id>|play-modded|play-vanilla|launch-option
```

## Mods in this repo

| Mod | Type | What it does |
|---|---|---|
| `mods/LowGravity` | code, offline only | Gravity, jump and walk-speed multipliers, plus a moon-jump switch, set in F1 and saved in MelonPreferences. Logs each jump's airtime and height. |
| `mods/CandySnow` | assets, online-safe | Replaces the `snow` texture with pink candy stripes. |
| `mods/HelloJibbers` | code | The smallest possible mod: a template that logs its lifecycle. |

## Making a mod

- **Folder:** a mod is a folder `JibbersMods/<id>/` containing `mod.json`:
  ```json
  {"id": "mymod", "name": "My Mod", "version": "1.0.0", "author": "you", "description": "…",
   "gameVersion": "0.5.2", "dependencies": [], "type": "code", "onlineSafe": false}
  ```
- **`code` mods:** `<id>.dll` with one public subclass of `JibbersCore.JibbersMod`. Override:
  - `OnLoad`, `OnEnabled`, `OnDisabled` (undo everything here), `OnUpdate`, `OnSceneLoaded`;
  - `DrawSettings(ModGui)` for the F1 menu.

  Copy `mods/HelloJibbers` to start. Build with .NET (`~/.dotnet/dotnet build -c Release`), which references the game's generated assemblies through `mods/Directory.Build.props`.
  - APIs:
    - `JibbersPhysics.SetScale(id, Knob.Gravity|JumpStrength|MoveSpeed, x)`
    - `JibbersRider.Current()`
    - `ModRegistry`
    - `OnlineGuard`
  - Code mods are never online-safe.
- **`assets` mods:**
  - `assets/textures/<textureName>.png` replaces textures.
  - `assets/colors.json` (`{"materialName":"#RRGGBB"}`) tints materials.
  - `overlay/<game-relative path>` replaces files, for example FMOD `.bank` files. The manager copies overlay files in, backs up the originals, and puts them back when the mod is turned off.
  - Use F1 > **Dump asset names** to get texture and material names.
- **`map` mods:** `maps/*.json` exported with the game's map tools. They are discovered and listed only, because the demo has no custom-map loader.
- **Publishing:** `build/make-index.sh` zips every mod in `mods/` and writes `index/mods.json` with sha256s. Point the manager's Browse tab at any copy of that index (a local path or an https URL).

## Building

```
build/package-manager.sh   # builds JibbersCore + the manager, packages dist/Jibbers Mod Manager.app with the loader payload
build/make-index.sh        # packages mods into index/
tools/relaunch.sh          # dev loop: reinstall JibbersCore and relaunch the game with MelonLoader
```

The loader fix is `loader/patches/0001-*.patch`, applied to `Igorchk/MelonLoader` branch `macos-arm64-support`. Clone it into `loader/MelonLoader` and build with `dotnet build MelonLoader.sln -c Release -p:Platform=arm64 -p:ForceRID=osx-arm64`.

## Online play

Mods are for offline and single-player play. Gameplay mods switch themselves off when you join a lobby, and leaderboard uploads are blocked while one is active. Don't use mods to get an edge on other players.

## Known limits

- Hooks on game functions smaller than 16 bytes are refused (arm64 detour size), and there's no xref scanning.
- The **demo has no multiplayer, leaderboards or map loader**. The offline guard hooks Steamworks' lobby and leaderboard calls, so it will work in the full game, but in the demo it can only be tested with the F1 "simulate online session" switch.
- The gravity knob scales MuJoCo's gravity, which is what the rider's physics uses. The game's `Tweak.general.gravity` only exists in the menu scenes.
- `Steam > Verify files` undoes the loader install; use **Re-apply loader**.

## License

MIT for this repo's code (see `LICENSE`). The bundled MelonLoader and its dependencies keep their own licenses (see `THIRD_PARTY.md`). Not affiliated with GWorks.
