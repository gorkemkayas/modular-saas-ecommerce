#!/usr/bin/env bash
set -eu

cd -- "$(dirname -- "$0")/.."
settings=${ECOMMERCE_WORKSPACE_ENV:-${XDG_CONFIG_HOME:-$HOME/.config}/ECommerceDev/workspace.env}
if [[ $# -eq 0 ]]; then
    set -- up --build --watch
fi
exec docker compose --project-directory . --env-file "$settings" -f infra/docker/compose/workspace.yml "$@"
