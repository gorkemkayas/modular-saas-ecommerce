# Redis Cluster reliability verification

[Issue #33](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/33) exercises Redis Cluster topology changes and failure behavior through the real ECommerce.API and a long-lived StackExchange.Redis connection.

## Reproduce

From the repository root, use Python 3 on Linux, the .NET 10 SDK, Docker Engine, and Docker Compose with support for `!override`.

```sh
dotnet build src/Host/ECommerce.API -c Release
dotnet build scripts/RedisClusterReliability -c Release
python3 scripts/RedisClusterReliability/run.py
```

The runner creates a uniquely named project from the repository's Compose definition and temporary Redis override. It uses Redis 8.2.11, PostgreSQL 16, and a containerized Release build of ECommerce.API. The Catalog fixture uses the existing EF model, tenant-ID conversion, and cache key builder to seed one category per test tenant. The runner creates a signing key for the disposable API and uses the normal JWT middleware and category-tree route (`GET /api/stores/me/categories/tree`). The API publishes an ephemeral HTTP port on loopback. Redis and PostgreSQL run on the isolated bridge with temporary data directories.

The lab configures a 250 ms local category-tree TTL, disables TTL jitter, and sets the Redis operation timeout to 1.5 s. It checks tenant authorization, category IDs, HTTP responses, Redis roles, and slot coverage. Any assertion failure exits nonzero. Ordinary success or failure tears down the disposable resources. On success the runner recreates the reference six-node topology, verifies complete slot coverage, and removes it.

## Scenarios

1. **Primary failure and replication.** Prime a category-tree cache entry and an independent Redis marker on the target shard. Wait for its replica offset to catch up, pause the replica, and close its replication connection before writing another marker. The primary acknowledges that marker while disconnected from its replica. Pause the primary and resume the replica. Poll the surviving cluster for automatic promotion and check that the replicated marker survived while the deliberately unreplicated marker disappeared. Observe the first sampled Redis-backed HTTP response after local expiry using a distinct value in PostgreSQL. Resume the former primary and check that it joins as a replica.
2. **Slot migration and rebalancing.** Join a new primary and its replica to the running cluster. With authenticated requests in flight, mark a populated slot as importing/migrating and transfer its category-tree entry and a marker from the original primary. Observe `ASK` before finalizing ownership and `MOVED` afterward by sending commands directly to the old owner. The persistent .NET client must return the marker across both transitions. Rebalance to four primaries and verify that each owns 4,096 slots and that all 16,384 are covered.
3. **Network partition and quorum loss.** Disconnect two of the four primaries and their replicas from the test bridge. These disconnected containers cannot communicate with the remaining cluster or with one another. Check for `CLUSTERDOWN`, verify the existing primary identities, and issue a cold authenticated category read. Reattach the containers with the original addresses and aliases, then verify complete slot coverage.
4. **Complete Redis outage.** Pause every Redis process and issue a cold category request for a tenant that the API has never queried. Check that PostgreSQL supplies the correct response and that API liveness and Redis dependency health report their respective states. Resume the nodes and verify Redis health, successful L2 population, and the same API process start time.

The healthy status of `/health/redis` indicates that the client can reach a Redis server for `PING`. Keyed cluster commands and the cluster's own health provide the evidence about slot availability and quorum.

## Observed results

The 2026-12-14 development runs used Redis 8.2.11 and StackExchange.Redis 3.4.35.

| Scenario | Observation |
| --- | --- |
| Primary failure | Redis 7005 took over from Redis 7001 within 9.645 s. The API returned a confirmed L2 hit within 10.551 s. All sampled category requests during failover returned HTTP 200. |
| Replication loss | The replica lagged by 158 bytes at fault injection. The replicated marker survived. The primary had acknowledged the intentionally unreplicated marker, which was absent on the promoted node. |
| Live resharding | Redis emitted `ASK` and `MOVED` for slot 6317. The persistent .NET client followed `ASK` within 0.508 s and reported a slot-moved event. All 141 sampled category requests returned HTTP 200. Rebalancing took 12.115 s and left four primaries with 4,096 slots each. |
| Primary quorum loss | The surviving nodes returned `CLUSTERDOWN` within 7.703 s after isolating two of four primaries. No replica took over during the partition. A cold category request returned HTTP 200 in 1.522 s, while the Redis `PING` health route still reported Healthy. |
| Complete Redis outage | A cold category request returned HTTP 200 in 1.839 s. API liveness stayed Healthy and Redis dependency health reported Degraded in 1.514 s. The same API process resumed populating Redis L2 after the nodes recovered. |

## Interpretation

Failover measurements are elapsed times from fault injection to the first successful samples. Polling, command execution, and deliberate L1 expiration are included. The Redis replication offset gap is measured in bytes. Losing the unreplicated marker establishes a possible loss mode for acknowledged cache writes. PostgreSQL supplies the authoritative category data.

These measurements cover one API instance, a category read workload, the lab timeouts, and one Docker host. Database capacity under sustained Redis loss, write-side invalidation, cross-instance L1 consistency, and independent-host failures require separate verification.
