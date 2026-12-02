#!/bin/bash
# Dev loop: close Jibbers, install the latest JibbersCore build, relaunch with MelonLoader, wait for startup.
# Usage: tools/relaunch.sh [vanilla]
G="$HOME/Library/Application Support/Steam/steamapps/common/Jibbers Demo"
P="$(cd "$(dirname "$0")/.." && pwd)"
pkill -INT -f "Jibbers.app/Contents/MacOS/Jibbers" && sleep 3
pkill -9 -f "Jibbers.app/Contents/MacOS/Jibbers" 2>/dev/null
cp "$P/loader/JibbersCore/bin/Release/net6.0/JibbersCore.dll" "$G/Mods/"
LOG="$G/MelonLoader/Latest.log"; rm -f "$LOG"
cd "$G"
if [ "$1" = "vanilla" ]; then
  SteamAppId=5430710 SteamGameId=5430710 "$G/Jibbers.app/Contents/MacOS/Jibbers" > "$P/last-run.out" 2>&1 &
  sleep 15; echo "launched vanilla"; exit 0
fi
SteamAppId=5430710 SteamGameId=5430710 MELONLOADER_NO_TERMINAL=1 ./melonloader-launch.sh "$G/Jibbers.app/Contents/MacOS/Jibbers" > "$P/last-run.out" 2>&1 &
for i in $(seq 1 180); do
  [ -f "$LOG" ] && grep -q "Scene loaded" "$LOG" && break
  pgrep -qf "Jibbers.app/Contents/MacOS/Jibbers" || { echo "GAME EXITED"; break; }
  sleep 1
done
sleep 3
grep -E "\[JibbersCore\]|\[ERROR\]|Support Module|^\[[0-9:.]*\] \[[A-Z][A-Za-z_ ]+\] " "$LOG" | grep -v EndOfStream | sed 's/^\[[0-9:.]*\] //'
