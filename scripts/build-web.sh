#!/usr/bin/env bash
set -euo pipefail

project_root=$(cd "$(dirname "$0")/.." && pwd)
editor_version=$(awk '/^m_EditorVersion:/ { print $2; exit }' "$project_root/UnityClient/ProjectSettings/ProjectVersion.txt")
unity_editor=${UNITY_EDITOR:-"/Applications/Unity/Hub/Editor/$editor_version/Unity.app/Contents/MacOS/Unity"}
build_dir=${PERIMETER_WEB_BUILD:-"$project_root/Build/Web"}
[[ "$build_dir" == /* ]] || build_dir="$project_root/$build_dir"
log_dir="$project_root/Build"
mkdir -p "$log_dir"

if [[ ! -x "$unity_editor" ]]; then
    printf 'Set UNITY_EDITOR to the Unity %s executable with Web Build Support.\n' "$editor_version" >&2
    exit 1
fi

cd "$project_root"
printf 'Building Unity Web. Log: %s\n' "$log_dir/unity-web.log"
if ! PERIMETER_WEB_BUILD="$build_dir" "$unity_editor" -batchmode -nographics -quit \
    -projectPath "$project_root/UnityClient" -buildTarget WebGL \
    -executeMethod Perimeter.BuildPrototype.BuildWeb -logFile "$log_dir/unity-web.log"; then
    tail -n 50 "$log_dir/unity-web.log" >&2
    exit 1
fi
printf 'Web build: %s\n' "$build_dir"
