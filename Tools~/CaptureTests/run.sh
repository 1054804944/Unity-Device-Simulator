#!/bin/bash
set -eu
cd "$(dirname "$0")/../.."
editor="${1:?Pass the path to the Unity or Tuanjie editor executable}"
contents="$(dirname "$editor")/.."
managed="$contents/Managed/UnityEngine"
mono="$contents/MonoBleedingEdge"
temp="$(mktemp -d "${TMPDIR:-/tmp}/DartouCapture.XXXXXXXX")"
node --test Tools~/CaptureTests/wechat.test.cjs
"$mono/bin/mono" "$mono/lib/mono/4.5/csc.exe" -nologo -target:exe -out:"$temp/GestureProbe.exe" \
    -r:"$mono/lib/mono/4.5/Facades/netstandard.dll" -r:"$managed/UnityEngine.CoreModule.dll" \
    -r:"$managed/UnityEngine.InputLegacyModule.dll" -r:"$managed/UnityEngine.JSONSerializeModule.dll" \
    Runtime/WeChatScreenCapture.cs Tools~/CaptureTests/GestureProbe.cs
MONO_PATH="$managed" "$mono/bin/mono" "$temp/GestureProbe.exe"
