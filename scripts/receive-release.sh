#!/usr/bin/env bash
set -euo pipefail
umask 077
export PATH=/usr/bin:/bin
export LC_ALL=C

inbox=/var/lib/perimeter-deploy/inbox
installer=/usr/local/libexec/perimeter/deploy-release.sh
max_archive_bytes=$((1024 * 1024 * 1024))

fail() {
    printf '%s\n' "$1" >&2
    exit 1
}

request_pattern='^perimeter-release ([0-9a-f]{40}) ([0-9a-f]{64})$'
[[ ${SSH_ORIGINAL_COMMAND:-} =~ $request_pattern ]] || fail 'Invalid release request.'
release_id=${BASH_REMATCH[1]}
expected_digest=${BASH_REMATCH[2]}
(( EUID != 0 )) || fail 'Run the release receiver as the dedicated deployment user.'
[[ -d "$inbox" && -r "$installer" ]] || fail 'The release receiver is not configured.'

exec 9>"$inbox/.receive.lock"
flock -n 9 || fail 'Another release is being received or installed.'

stage=$(mktemp -d "$inbox/.incoming.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 143' TERM
archive="$stage/perimeter-$release_id.tar.gz"
timeout --kill-after=5s 10m head -c "$((max_archive_bytes + 1))" > "$archive" ||
    fail 'Release upload failed or timed out.'

size=$(stat -c '%s' -- "$archive")
(( size > 0 && size <= max_archive_bytes )) || fail 'Release archive is empty or exceeds 1 GiB.'
digest=$(sha256sum < "$archive")
[[ ${digest%% *} == "$expected_digest" ]] || fail 'Release archive checksum mismatch.'

bash "$installer" install "$archive" < /dev/null
