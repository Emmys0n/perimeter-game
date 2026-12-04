#!/usr/bin/env bash
set -euo pipefail

project_root=$(cd "$(dirname "$0")/.." && pwd)
dotnet_cli=${PERIMETER_DOTNET:-dotnet}
if [[ -z ${PERIMETER_DOTNET:-} && -x "$project_root/.local/dotnet/dotnet" ]]; then
    dotnet_cli="$project_root/.local/dotnet/dotnet"
fi

build_dir=${PERIMETER_WEB_BUILD:-"$project_root/Build/Web"}
[[ "$build_dir" == /* ]] || build_dir="$project_root/$build_dir"
port=${PERIMETER_PORT:-5080}
if [[ ! -f "$build_dir/index.html" ]]; then
    printf 'Build the Web player first with bash scripts/build-web.sh.\n' >&2
    exit 1
fi

export DOTNET_CLI_HOME=${DOTNET_CLI_HOME:-"$project_root/.local/dotnet-home"}
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
exec "$dotnet_cli" run --project "$project_root/Server/Perimeter.Server.csproj" \
    --no-launch-profile -- --urls "http://127.0.0.1:$port" --WebBuild "$build_dir"
