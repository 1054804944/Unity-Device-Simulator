#!/bin/bash
# Runs a real, windowed editor, leaving logs and the blank test project in a temp directory.
set -eu
package="$(cd "$(dirname "$0")/.." && pwd)"
editor="${1:?Pass the path to the Unity or Tuanjie editor executable}"
test -x "$editor"
project="$(mktemp -d "${TMPDIR:-/tmp}/DartouM0.XXXXXXXX")"
echo "M0 test project: $project"
mkdir -p "$project/Assets" "$project/Packages" "$project/ProjectSettings"
version="$(basename "${editor%/*.app/Contents/MacOS/*}")"
if [[ "$version" =~ ^[0-9]+\.[0-9]+\. ]]; then
    echo "m_EditorVersion: $version" > "$project/ProjectSettings/ProjectVersion.txt"
fi
cp -R "$package/Tools~/Probe/." "$project/Assets/"
touch "$project/ProbeOnly.txt"
# Exercise the real clipboard payload without touching the user's clipboard.
if command -v node >/dev/null && node -e "require('node:test')" >/dev/null 2>&1; then
    node "$package/Tools~/CaptureTests/wechat.test.cjs" --write-fixture "$project/Capture.json"
fi
# Optional read-only fixture set for the M1 importer, outside the Unity asset database.
if [[ -n "${2:-}" ]]; then
    mkdir "$project/DeviceFiles"
    cp "$2"/*.device "$project/DeviceFiles/"
fi
cat > "$project/Packages/manifest.json" <<MANIFEST
{
  "dependencies": {
    "com.dartou.device-simulator": "file:$package",
    "com.unity.modules.uielements": "1.0.0"
  }
}
MANIFEST
"$editor" -projectPath "$project" -executeMethod M0Probe.Run -logFile "$project/editor.log" || {
    if [ -f "$project/M0-results.txt" ]; then
        tail -n 10 "$project/M0-results.txt"
    fi
    echo "See $project/editor.log for editor diagnostics." >&2
    exit 1
}
cat "$project/M0-results.txt"
grep -qx PASS "$project/M0-results.txt"
