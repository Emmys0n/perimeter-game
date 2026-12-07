#!/usr/bin/env bash
set -euo pipefail

root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"
if [[ -n $(git status --porcelain) ]]; then
    printf 'Commit the changes before packaging a release.\n' >&2
    exit 1
fi

version=$(git rev-parse HEAD)
output="$root/Build/Releases"
archive="perimeter-$version.tar.gz"
mkdir -p "$output"
if [[ -e "$output/$archive" ]]; then
    printf 'A package already exists at %s. Use that package for this commit.\n' "$output/$archive" >&2
    exit 1
fi
stage=$(mktemp -d "$output/.package.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT

PERIMETER_WEB_BUILD="$stage/web" bash scripts/build-web.sh
for extension in loader.js framework.js data wasm; do
    if ! compgen -G "$stage/web/Build/*.$extension" > /dev/null; then
        printf 'The Unity build is missing a .%s file.\n' "$extension" >&2
        exit 1
    fi
done
grep -Fq '<meta name="perimeter-release" content="">' "$stage/web/index.html"
sed "s/<meta name=\"perimeter-release\" content=\"\">/<meta name=\"perimeter-release\" content=\"$version\">/" \
    "$stage/web/index.html" > "$stage/index.html"
mv "$stage/index.html" "$stage/web/index.html"

"${PERIMETER_DOTNET:-dotnet}" publish Server/Perimeter.Server.csproj --configuration Release \
    -p:RestoreLockedMode=true -p:UseAppHost=false --output "$stage/server"
printf '%s\n' "$version" > "$stage/server/release-id.txt"
COPYFILE_DISABLE=1 tar -czf "$stage/$archive" -C "$stage" server web
ln "$stage/$archive" "$output/$archive"
printf 'Release package: %s\n' "$output/$archive"
