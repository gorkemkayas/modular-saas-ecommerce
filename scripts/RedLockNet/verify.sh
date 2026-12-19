#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."

project="ecommerce-redlock-$(python3 -c 'import secrets; print(secrets.token_hex(6))')"
export REDLOCK_PASSWORD
REDLOCK_PASSWORD=$(python3 -c 'import secrets; print(secrets.token_hex(24))')
compose=(docker compose -p "$project" -f infra/docker/compose/redlock.yml --profile redlock)

run_probe() {
    docker run --rm --network "${project}_default" -e REDLOCK_PASSWORD \
        -v "$PWD/scripts/RedLockNet/bin/Debug/net10.0:/probe:ro" \
        mcr.microsoft.com/dotnet/sdk:10.0 dotnet /probe/RedLockNetProbe.dll "$1"
}

dotnet build scripts/RedLockNet
trap '"${compose[@]}" down' EXIT
"${compose[@]}" up -d --wait --wait-timeout 40
run_probe 5
"${compose[@]}" stop redlock-4 redlock-5
run_probe 3
"${compose[@]}" stop redlock-3
run_probe 2
