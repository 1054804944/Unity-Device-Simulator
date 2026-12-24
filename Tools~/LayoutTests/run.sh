#!/bin/bash
set -eu
package="$(cd "$(dirname "$0")/../.." && pwd)"
editor="${1:?Pass the path to the Unity or Tuanjie editor executable}"
contents="$(cd "$(dirname "$editor")/.." && pwd)"
mono="$contents/MonoBleedingEdge"
dag="$(cd "${2:?Pass the WeChat editor build directory under Library/Bee/artifacts}" && pwd)"
# Unity records assembly references relative to the project root or as absolute paths.
cd "$dag/../../../.."
cecil="$(sed -n 's|^-r:"\(.*\)/Mono.Cecil.dll".*|\1|p' "$dag/Unity.Dartou.DeviceSimulator.CodeGen.rsp" | head -1)"
test -f "$cecil/Mono.Cecil.dll"
cecil="$(cd "$cecil" && pwd)"
temp="$(mktemp -d "${TMPDIR:-/tmp}/DartouLayout.XXXXXXXX")"
"$mono/bin/mono" "$mono/lib/mono/4.5/csc.exe" -nologo -target:exe -out:"$temp/WeixinProcessorProbe.exe" \
    -r:"$mono/lib/mono/4.5/Facades/netstandard.dll" -r:"$contents/Managed/Unity.CompilationPipeline.Common.dll" \
    -r:"$cecil/Mono.Cecil.dll" -r:"$cecil/Mono.Cecil.Rocks.dll" \
    "$package"/Editor/DartouCodeGen/*.cs "$package/Tools~/LayoutTests/WeixinProcessorProbe.cs"
MONO_PATH="$contents/Managed:$cecil" "$mono/bin/mono" "$temp/WeixinProcessorProbe.exe" "$dag"
