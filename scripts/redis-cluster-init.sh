#!/bin/sh
set -eu

ports="7000 7001 7002 7003 7004 7005"

redis_cli() (
    port="$1"
    shift
    exec redis-cli -h "redis-$port" -p "$port" --raw "$@"
)

info_value() {
    printf '%s\n' "$1" | sed -n "s/^$2://p" | tr -d '\r'
}

cluster_ready() {
    info="$(redis_cli 7000 CLUSTER INFO)" || return 1
    [ "$(info_value "$info" cluster_state)" = ok ] || return 1
    [ "$(info_value "$info" cluster_slots_assigned)" = 16384 ] || return 1
    [ "$(info_value "$info" cluster_known_nodes)" = 6 ] || return 1
    [ "$(info_value "$info" cluster_size)" = 3 ] || return 1

    nodes="$(redis_cli 7000 CLUSTER NODES)" || return 1
    printf '%s\n' "$nodes" | awk '
        $3 ~ /master/ { masters++; master[$1] = 1; if (NF < 9) invalid = 1 }
        $3 ~ /slave/ { replicas++; replica_of[$4]++ }
        END {
            if (NR != 6 || masters != 3 || replicas != 3 || invalid) exit 1
            for (id in master) if (replica_of[id] != 1) exit 1
        }
    ' || return 1

    redis-cli --cluster check redis-7000:7000 >/dev/null 2>&1
}

cluster_fresh() {
    for port in $ports; do
        info="$(redis_cli "$port" CLUSTER INFO)" || return 1
        [ "$(info_value "$info" cluster_known_nodes)" = 1 ] || return 1
        [ "$(info_value "$info" cluster_slots_assigned)" = 0 ] || return 1
        [ "$(redis_cli "$port" DBSIZE)" = 0 ] || return 1
    done
}

cluster_empty() {
    for port in $ports; do
        [ "$(redis_cli "$port" DBSIZE)" = 0 ] || return 1
    done
}

wait_for_cluster() {
    attempt=0
    while [ "$attempt" -lt 60 ]; do
        if cluster_ready; then
            echo "Redis Cluster is healthy: three primaries, three replicas, 16384 slots."
            return 0
        fi
        attempt=$((attempt + 1))
        sleep 1
    done
    echo "Redis Cluster did not become healthy; persistent node state was preserved." >&2
    return 1
}

if cluster_ready; then
    echo "Existing Redis Cluster is healthy; initialization skipped."
    exit 0
fi

if cluster_fresh; then
    echo "Creating a new Redis Cluster."
    redis-cli --cluster create \
        redis-7000:7000 redis-7001:7001 redis-7002:7002 \
        redis-7003:7003 redis-7004:7004 redis-7005:7005 \
        --cluster-replicas 1 --cluster-yes
    wait_for_cluster
    exit $?
fi

if ! cluster_empty; then
    echo "Cluster is incomplete and contains keys; refusing automatic topology changes." >&2
    exit 1
fi

echo "Reconnecting an incomplete empty cluster without resetting node state."
for port in 7001 7002 7003 7004 7005; do
    peer_ip="$(getent hosts "redis-$port" | awk 'NR == 1 { print $1 }')"
    if [ -z "$peer_ip" ]; then
        echo "Could not resolve redis-$port on the cluster network." >&2
        exit 1
    fi
    response="$(redis_cli 7000 CLUSTER MEET "$peer_ip" "$port")"
    if [ "$response" != OK ]; then
        echo "CLUSTER MEET failed for redis-$port: $response" >&2
        exit 1
    fi
done

attempt=0
all_nodes_known=false
while [ "$attempt" -lt 30 ]; do
    all_nodes_known=true
    for port in $ports; do
        info="$(redis_cli "$port" CLUSTER INFO)"
        if [ "$(info_value "$info" cluster_known_nodes)" != 6 ]; then
            all_nodes_known=false
            break
        fi
    done
    [ "$all_nodes_known" = true ] && break
    attempt=$((attempt + 1))
    sleep 1
done

if [ "$all_nodes_known" != true ]; then
    echo "Cluster peers did not join; persistent node state was preserved." >&2
    exit 1
fi

for pair in 7003:7000 7004:7001 7005:7002; do
    replica_port="${pair%%:*}"
    primary_port="${pair#*:}"
    self="$(redis_cli "$replica_port" CLUSTER NODES | awk '$3 ~ /myself/ { print }')"
    if printf '%s\n' "$self" | awk '$3 ~ /slave/ { found = 1 } END { exit !found }'; then
        continue
    fi
    if ! printf '%s\n' "$self" | awk '$3 ~ /master/ && NF == 8 { found = 1 } END { exit !found }'; then
        echo "Node redis-$replica_port has an unexpected role or owns slots; refusing to change it." >&2
        exit 1
    fi
    primary_id="$(redis_cli "$primary_port" CLUSTER MYID)"
    response="$(redis_cli "$replica_port" CLUSTER REPLICATE "$primary_id")"
    if [ "$response" != OK ]; then
        echo "CLUSTER REPLICATE failed for redis-$replica_port: $response" >&2
        exit 1
    fi
done

wait_for_cluster
