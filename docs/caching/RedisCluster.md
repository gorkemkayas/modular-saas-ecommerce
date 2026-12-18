# Redis Cluster development setup

This setup belongs to Issue #30. It runs six Redis 8.2.11 containers: three primaries and one replica per primary. Application caching and Redis dependency injection are planned for Issue #31.

## Start the cluster

From the repository root:

```powershell
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml up -d
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml ps -a
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml logs redis-cluster-init
```

The one-shot `redis-cluster-init` service waits for all six nodes to pass their local health checks. It creates a cluster only when every node is fresh and empty. Repeated startup verifies an existing healthy cluster and skips creation. For an incomplete, empty cluster, it reconnects nodes and assigns replicas when the replica candidates own no slots. If an incomplete cluster contains keys or has an unexpected topology, initialization fails without resetting persistent state. Inspect the nodes before intervening.

The development password defaults to the value in `infra/docker/compose/redis-cluster.yml`. Set `REDIS_PASSWORD` in the environment before starting Compose to override it. Do not use the development default for a deployed environment.

## Inspect the cluster

```powershell
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml exec -T redis-7000 redis-cli -p 7000 CLUSTER INFO
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml exec -T redis-7000 redis-cli -p 7000 CLUSTER NODES
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml exec -T redis-7000 redis-cli -p 7000 CLUSTER SLOTS
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml exec -T redis-7000 redis-cli --cluster check redis-7000:7000
```

Expect `cluster_state:ok`, six known nodes, three primaries, one replica per primary, and all 16,384 slots assigned. Each node stores its cluster identity and AOF under its `/data` volume. Do not remove volumes during ordinary startup or troubleshooting.

Redis announces `redis-7000` through `redis-7005` to clients. These names resolve on the Redis Compose network. Client ports and cluster bus ports remain inside that network; no Redis ports are published to the host.

## Connect a .NET container from another Compose project

Start the Redis Compose project first. It creates the network `ecommerce-redis-cluster-dev_redis-cluster`. Include `infra/docker/compose/redis-app-network.yml` as an override for the application Compose project so `ecommerce-api` joins that external network while retaining its default network for PostgreSQL and RabbitMQ:

```powershell
docker compose --project-directory . --env-file .env.production -f infra/docker/compose/production.yml -f infra/docker/compose/redis-app-network.yml config --quiet
```

Run the application Compose command with both `-f` arguments when application Redis registration is introduced in Issue #31. The network override only provides connectivity; it does not register a Redis client in the API.

To verify cluster-aware StackExchange.Redis connectivity today, run the standalone smoke project from an SDK container on the Redis network:

```powershell
docker run --rm --network ecommerce-redis-cluster-dev_redis-cluster -e REDIS_PASSWORD -v "${PWD}/scripts/RedisClusterSmoke:/source:ro" mcr.microsoft.com/dotnet/sdk:10.0 sh -c "mkdir -p /work && cp /source/Program.cs /source/RedisClusterSmoke.csproj /work/ && dotnet run --project /work/RedisClusterSmoke.csproj"
```

The smoke project starts from `redis-7000:7000`, reads a key owned by another primary, and reports discovered server connections. It uses database 0. The source is copied to the SDK container's temporary filesystem so Linux build artifacts do not overwrite Windows `obj` files. The SDK image may need an initial download and NuGet restore.

## Hash slot check

Keys with the same hash tag can be used in one multi-key command. These read-only commands demonstrate accepted same-slot access and rejected cross-slot access:

```powershell
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml exec -T redis-7000 redis-cli -c -p 7000 MGET 'issue30:{same}:a' 'issue30:{same}:b'
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml exec -T redis-7000 redis-cli -c -p 7000 MGET 'issue30:{left}:a' 'issue30:{right}:b'
```

The first command returns two missing values if the keys do not exist. The second returns `CROSSSLOT`.

## Isolated initialization check

`infra/docker/compose/redis-cluster.test.yml` creates a separate project whose six nodes use temporary `/data` filesystems. It is suitable for testing clean initialization without touching the persistent development volumes:

```powershell
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml -f infra/docker/compose/redis-cluster.test.yml up -d
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml -f infra/docker/compose/redis-cluster.test.yml ps -a redis-cluster-init
docker compose --project-directory . -f infra/docker/compose/redis-cluster.yml -f infra/docker/compose/redis-cluster.test.yml down
```

The temporary cluster loses its state when its containers are removed. The main development cluster keeps its named volumes.

For the automated failure, application recovery, and live resharding scenarios, see [Redis Cluster reliability verification](RedisClusterReliability.md).

## Distributed lock lifecycle check

The Issue #36 probe uses two independent service providers with separate Redis connections and different seed nodes. It exercises concurrent acquisition, renewal, release, and reacquisition on a key routed to each of the three primaries. A separate scenario checks that an expired handle cannot renew or remove the next owner's lease.

The probe also starts two application processes with different Redis seed nodes and signals both to acquire the same key once they are ready. It expects one winner and one busy client while the winning lease is still active, then checks that the key can be acquired after release. For the crash scenario, the probe abruptly terminates its own lock owner child process and verifies that the lease remains until expiry and that another client can acquire the same key afterward.

Run from the repository root in Bash with the .NET 10 SDK and Docker available:

```bash
(
  set -euo pipefail
  project_name="ecommerce-issue36-$(python3 -c 'import secrets; print(secrets.token_hex(5))')"
  export REDIS_PASSWORD
  REDIS_PASSWORD=$(python3 -c 'import secrets; print(secrets.token_hex(16))')
  compose=(docker compose --project-directory . -p "$project_name"
    -f infra/docker/compose/redis-cluster.yml
    -f infra/docker/compose/redis-cluster.test.yml)

  dotnet build scripts/RedisClusterLocking/RedisClusterLocking.csproj
  trap '"${compose[@]}" down' EXIT
  "${compose[@]}" up -d
  initializer=$("${compose[@]}" ps -aq redis-cluster-init)
  test "$(docker wait "$initializer")" = 0

  docker run --rm --network "${project_name}_redis-cluster" -e REDIS_PASSWORD \
    -v "${PWD}/scripts/RedisClusterLocking/bin/Debug/net10.0:/probe:ro" \
    mcr.microsoft.com/dotnet/sdk:10.0 dotnet /probe/RedisClusterLocking.dll
)
```

The probe also checks retry after release, the total acquisition timeout, and caller cancellation. For late success, it performs a real Redis write and withholds the response in a test-only wrapper until the acquisition budget expires. It checks that the caller receives no handle, no retry write is sent, and cleanup removes the lease before its TTL expires.

A separate late-renewal check delays a successful renewal response until the renewed lease expires and a different client acquires the same key. The old handle must report a timeout, and subsequent operations with its token must leave the new lease intact. Callers should stop relying on the lease when renewal times out. `IsOwnershipLost` reports detected ownership loss, so a timeout alone does not set it.

This check covers normal Cluster operation, lease expiry, and abrupt client termination. The late responses are simulated at the client boundary. The probe does not inject network faults.

## Distributed lock primary failover check

From the repository root, build the probe and run the failover script with Python 3 and Docker:

```bash
dotnet build scripts/RedisClusterLocking/RedisClusterLocking.csproj
python3 scripts/RedisClusterLocking/failover.py
```

The script creates and removes a uniquely named Compose project using the temporary-data override. It keeps two lock owners alive on the same primary. The first lease reaches the replica before the script pauses it and disconnects its replication stream. The primary acknowledges the second lease while the replica is disconnected. The script then pauses the primary and resumes the replica, allowing automatic promotion.

The promoted node must retain the first token and its original expiry and reject a competing acquisition. The second lease must be missing before its original deadline, and a competing client must be able to acquire the same key while the original owner is still alive. This scenario demonstrates why a Redis Cluster lease can allow overlapping work after failover. Correctness-critical writes still need authoritative concurrency checks.

## Boundaries

This is a local development topology. Running all six Redis containers on one Docker host does not provide host-level availability. Redis replication is asynchronous, and failover can lose recently acknowledged writes. Production deployment and application-level cache integration have separate issue scopes.
