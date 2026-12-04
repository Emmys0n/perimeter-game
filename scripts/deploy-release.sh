#!/usr/bin/env bash
set -euo pipefail
umask 022

if [[ $# != 2 || ( $1 != install && $1 != activate ) ]]; then
    printf 'Usage: %s install <archive> | activate <release ID>\n' "$0" >&2
    exit 1
fi

root=${PERIMETER_RELEASE_ROOT:-/srv/perimeter}
url="http://127.0.0.1:${PERIMETER_PORT:-5080}"
service=perimeter.service

fail() {
    printf '%s\n' "$1" >&2
    exit 1
}

check_release() {
    local version=$1 loader
    loader=$(find "$root/releases/$version/web/Build" -maxdepth 1 -name '*.loader.js' -printf '%f\n' -quit)
    [[ -n "$loader" ]] || return 1
    for ((attempt = 0; attempt < 20; attempt++)); do
        if curl -fsS --max-time 2 "$url/health" > /dev/null 2>&1 &&
            [[ $(curl -fsS --max-time 2 "$url/version") == "$version" ]] &&
            curl -fsS --max-time 2 "$url/" | grep -F 'name="perimeter-release"' | grep -Fq "content=\"$version\"" &&
            curl -fsS --max-time 2 "$url/releases/$version/Build/$loader" > /dev/null; then
            return 0
        fi
        sleep 1
    done
    return 1
}

set_current() {
    local target=$1
    if [[ -n "$target" ]]; then
        ln -sfn -- "$target" "$root/.next"
        mv -Tf -- "$root/.next" "$root/current"
    else
        rm -f -- "$root/current"
    fi
}

stage=
switched=0
previous=
cleanup() {
    local result=$?
    trap - EXIT
    if (( switched )); then
        printf 'Health checks failed or deployment was interrupted. Restoring previous release.\n' >&2
        if ! set_current "$previous"; then
            printf 'Could not restore the current release link.\n' >&2
        elif [[ -n "$previous" ]]; then
            if ! systemctl restart "$service" || ! check_release "${previous##*/}"; then
                printf 'Previous release failed verification.\n' >&2
            fi
        elif ! systemctl stop "$service"; then
            printf 'Could not stop the failed first release.\n' >&2
        fi
    fi
    if [[ -n "$stage" ]]; then
        rm -rf -- "$stage"
    fi
    exit "$result"
}

mkdir -p -- "$root/releases" "$root/web"
exec 9>"$root/.deploy.lock"
flock -n 9 || fail 'Another deployment is in progress.'
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

if [[ -L "$root/current" ]]; then
    previous=$(readlink "$root/current")
    [[ "$previous" =~ ^releases/[0-9a-f]{40}$ && -d "$root/$previous" ]] ||
        fail 'The current link does not point to a managed release.'
elif [[ -e "$root/current" ]] || systemctl is-active --quiet "$service"; then
    fail 'Migrate the existing service and data before the first managed deployment.'
fi

if [[ $1 == install ]]; then
    archive=$2
    [[ ${archive##*/} =~ ^perimeter-([0-9a-f]{40})\.tar\.gz$ ]] || fail 'Invalid release archive name.'
    version=${BASH_REMATCH[1]}
    digest=$(sha256sum < "$archive")
    if [[ -d "$root/releases/$version" ]]; then
        [[ $(cat "$root/releases/$version/archive.sha256") == "$digest" ]] ||
            fail 'This release ID is already installed with a different archive.'
    else
        stage=$(mktemp -d "$root/releases/.incoming.XXXXXXXX")
        tar -xzf "$archive" --no-same-owner --no-same-permissions -C "$stage"
        [[ $(cat "$stage/server/release-id.txt") == "$version" &&
            -f "$stage/server/Perimeter.Server.dll" && -d "$stage/web/Build" ]] ||
            fail 'Incomplete release package.'
        grep -Fq "name=\"perimeter-release\" content=\"$version\"" "$stage/web/index.html" ||
            fail 'The Web build does not match the release ID.'
        printf '%s\n' "$digest" > "$stage/archive.sha256"
        chmod 755 "$stage"
        mv -T -- "$stage" "$root/releases/$version"
        stage=
    fi
else
    version=$2
    [[ "$version" =~ ^[0-9a-f]{40}$ && -d "$root/releases/$version" ]] ||
        fail 'Release ID is invalid or is not installed.'
fi

web_target="../releases/$version/web"
if [[ -L "$root/web/$version" ]]; then
    [[ $(readlink "$root/web/$version") == "$web_target" ]] || fail 'Unexpected Web release link.'
else
    ln -sT -- "$web_target" "$root/web/$version"
fi

if [[ "$previous" == "releases/$version" ]] && check_release "$version"; then
    printf 'Release %s is already active.\n' "$version"
    exit 0
fi

switched=1
set_current "releases/$version"
systemctl restart "$service"
check_release "$version" || fail "Release $version failed verification."
switched=0
printf 'Release %s is active.\n' "$version"
