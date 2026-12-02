#!/bin/bash
# Packages each mod in mods/ into index/packages/<id>-<version>.zip and writes index/mods.json with sha256s.
set -euo pipefail
P="$(cd "$(dirname "$0")/.." && pwd)"
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1
mkdir -p "$P/index/packages"; rm -f "$P/index/packages/"*.zip
STAGE="$(mktemp -d)"
entries=()
for dir in "$P"/mods/*/; do
  [ -f "$dir/mod.json" ] || continue
  id=$(python3 -I -c 'import json,sys;print(json.load(open(sys.argv[1]))["id"])' "$dir/mod.json")
  ver=$(python3 -I -c 'import json,sys;print(json.load(open(sys.argv[1]))["version"])' "$dir/mod.json")
  out="$STAGE/$id"; mkdir -p "$out"; cp "$dir/mod.json" "$out/"
  if ls "$dir"/*.csproj >/dev/null 2>&1; then
    dotnet build "$dir" -c Release -v q -nologo >/dev/null
    cp "$dir/bin/Release/net6.0/$id.dll" "$out/"
  fi
  [ -d "$dir/assets" ] && cp -R "$dir/assets" "$out/"
  [ -d "$dir/maps" ] && cp -R "$dir/maps" "$out/"
  [ -d "$dir/overlay" ] && cp -R "$dir/overlay" "$out/"
  zip="$P/index/packages/$id-$ver.zip"
  (cd "$STAGE" && /usr/bin/zip -qr -X "$zip" "$id")
  sha=$(shasum -a 256 "$zip" | cut -d' ' -f1)
  entries+=("$(python3 -I - "$dir/mod.json" "packages/$id-$ver.zip" "$sha" <<'PY'
import json, sys
m = json.load(open(sys.argv[1]))
print(json.dumps({"id": m["id"], "name": m["name"], "version": m["version"], "author": m.get("author", ""),
                  "description": m.get("description", ""), "type": m.get("type", "code"),
                  "download": sys.argv[2], "sha256": sys.argv[3]}))
PY
)")
  echo "packaged $id $ver  sha256=${sha:0:16}…"
done
printf '%s\n' "${entries[@]}" | python3 -I -c 'import json,sys; print(json.dumps({"mods":[json.loads(l) for l in sys.stdin if l.strip()]}, indent=2))' > "$P/index/mods.json"
rm -rf "$STAGE"
echo "wrote $P/index/mods.json"
