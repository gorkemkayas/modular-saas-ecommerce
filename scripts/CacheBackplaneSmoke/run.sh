#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."
work_dir=$(mktemp -d)
project="ecommerce-issue34-$(openssl rand -hex 5)"
export ISSUE34_REDIS_PASSWORD
ISSUE34_REDIS_PASSWORD=$(openssl rand -hex 24)
cluster_started=false

redis_compose() {
  REDIS_PASSWORD="$ISSUE34_REDIS_PASSWORD" docker compose --project-directory . --project-name "$project" \
    --file infra/docker/compose/redis-cluster.yml --file infra/docker/compose/redis-cluster.test.yml "$@"
}

cleanup() {
  local status=$?
  if [[ "$status" != 0 && "$cluster_started" == true ]]; then
    redis_compose logs --tail=20 redis-cluster-init >&2 || true
    docker logs "$project-b" >&2 || true
    docker logs "$project-c" >&2 || true
  fi
  if [[ "$cluster_started" == true ]]; then
    docker rm --force "$project-b" "$project-c" >/dev/null 2>&1 || true
    redis_compose down --timeout 3 >/dev/null || status=1
  fi
  rm -r "$work_dir"
  exit "$status"
}
trap cleanup EXIT

start_probe() {
  local role=$1
  shift
  docker run --network "${project}_redis-cluster" \
    --env ISSUE34_REDIS_PASSWORD --volume "$work_dir:/probe:ro" "$@" \
    mcr.microsoft.com/dotnet/sdk:10.0 dotnet /probe/CacheBackplaneSmoke.dll "$role"
}

wait_for_listener() {
  local container=$1
  local deadline=$((SECONDS + 25))
  while (( SECONDS < deadline )); do
    if docker logs "$container" 2>&1 | grep -q '^READY '; then
      return
    fi
    sleep 0.3
  done
  echo "Timed out waiting for subscriber $container." >&2
  return 1
}

dotnet build scripts/CacheBackplaneSmoke/CacheBackplaneSmoke.csproj -c Release -o "$work_dir"
echo "Disposable Compose project: $project"
cluster_started=true
redis_compose up -d
init_container=$(redis_compose ps --all --quiet redis-cluster-init)
[[ -n "$init_container" && "$(timeout 90s docker wait "$init_container")" == 0 ]]

start_probe listen --detach --name "$project-b" >/dev/null
start_probe listen --detach --name "$project-c" >/dev/null
wait_for_listener "$project-b"
wait_for_listener "$project-c"

start_probe publish --rm | tee "$work_dir/publisher.log"
origin=$(awk '/^PUBLISHER / { print $2 }' "$work_dir/publisher.log")
[[ -n "$origin" ]]

for receiver in b c; do
  [[ "$(timeout 55s docker wait "$project-$receiver")" == 0 ]]
  docker logs "$project-$receiver" >"$work_dir/$receiver.log"
  receiver_id=$(awk '/^READY / { print $2 }' "$work_dir/$receiver.log")
  [[ -n "$receiver_id" && "$receiver_id" != "$origin" ]]
  grep '^{' "$work_dir/$receiver.log" >"$work_dir/$receiver.jsonl"
  [[ "$(grep -Fc "\"originInstanceId\":\"$origin\"" "$work_dir/$receiver.jsonl")" == 2 ]]
  cat "$work_dir/$receiver.log"
done

[[ "$(awk '/^READY / { print $2 }' "$work_dir/b.log")" != "$(awk '/^READY / { print $2 }' "$work_dir/c.log")" ]]
diff -u "$work_dir/b.jsonl" "$work_dir/c.jsonl"
echo "Both independent subscribers received the same key and tag notifications from the publisher."
