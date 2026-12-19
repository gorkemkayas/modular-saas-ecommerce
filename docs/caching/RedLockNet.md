# Experimental RedLock.net provider

Issue [#37](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/37) adds a development option for best-effort coordination. Production adoption remains open. No business handler or database schema changes are required.

## Run the isolated checks

From the repository root with Docker Compose, Bash, Python 3 and the .NET 10 SDK, run

```bash
bash scripts/RedLockNet/verify.sh
```

The script builds the probe, generates a temporary password, starts a uniquely named project and runs two independent clients. It deliberately changes test tokens, pauses writes and stops participants. It removes the isolated project on exit. Use only the disposable environment created by the script.

## Configure development clients

The existing Redis Cluster remains responsible for L2 caching and the backplane. Keep its configuration and credentials separate. With Redis caching enabled, start the additional development network from the repository root.

```bash
export REDLOCK_PASSWORD="$(python3 -c 'import secrets; print(secrets.token_hex(24))')"
docker compose -f infra/docker/compose/redlock.yml --profile redlock up -d --wait
```

All five participants use temporary storage. No Redis ports are published. Attach the test client container to the Compose network `ecommerce-redlock-dev_default` in addition to its existing networks. Supply the same password through the client's `DistributedLocking__RedLockNet__Password` environment variable. Keep credentials out of tracked configuration. The internal network uses plaintext Redis and is for isolated development only.

Example API configuration overlay

```json
{
  "DistributedLocking": {
    "Provider": "RedLockNet",
    "LeaseDuration": "00:00:30",
    "AcquisitionTimeout": "00:00:02",
    "InitialRetryDelay": "00:00:00.025",
    "MaxRetryDelay": "00:00:00.250",
    "RedLockNet": {
      "Endpoints": [
        "redlock-1:6379",
        "redlock-2:6379",
        "redlock-3:6379",
        "redlock-4:6379",
        "redlock-5:6379"
      ],
      "TimeoutMilliseconds": 1000,
      "Ssl": false
    }
  }
}
```

Use five distinct DNS or IPv4 host and port pairs. Validation rejects direct duplicates and explicit cache endpoint matches. DNS aliases, replicas and shared physical failure domains require operator verification. Five containers on one host share power, clock and scheduling risks. The existing Redis health check only probes the cache cluster.

**Switching and rollback.** Drain all clients for the affected keys and let outstanding work and leases finish before switching the entire group. The providers cannot see each other's locks. Restart clients with the same provider setting. To roll back, restore `RedisCluster`, remove the optional configuration and detach clients from the experimental network. With the password still exported, run

```bash
docker compose -f infra/docker/compose/redlock.yml --profile redlock down
unset REDLOCK_PASSWORD
```

## Caller contract

Use `await using` for every acquired handle. A null result means the caller has no usable lease. Caller cancellation propagates. Stop relying on the handle on observed ownership loss or an uncertain renewal result. A false loss flag only means no loss has been observed.

Manual renewal moved from `IDistributedLockHandle` to `IManuallyRenewableDistributedLockHandle`. Recompile existing callers and require that capability before starting work that needs manual extension. The Cluster handle supports it. The RedLock.net handle exposes only the common contract. Do not simulate a successful renewal.

| Behavior | RedisCluster (default) | RedLockNet (experimental) |
| --- | --- | --- |
| Connections | Shared cache multiplexer | Five dedicated multiplexers and one shared factory |
| Acquisition | One primary for the key | Parallel requests, at least three grants with positive validity |
| Renewal | Caller requests token-checked extension | Library timer runs at half the TTL |
| Failure exposure | Asynchronous replication can lose an acknowledged write | A majority can lose state or report success after an ownership gap |
| Cost | One target per operation | Fan-out, background renewal and status sampling per active lease |

## Timing and failure boundaries

[RedLock.net 2.3.2](https://www.nuget.org/packages/RedLock.net/2.3.2) targets .NET Standard 2.0. The latest release observed during review was from April 2022. Recheck maintenance and run the probes before changing the package or StackExchange.Redis version.

- The [library](https://github.com/samcook/RedLock.net/blob/release-2.3.2/RedLockNet.SERedis/RedLock.cs) creates a GUID per attempt, measures elapsed time with Stopwatch and deducts 1% of the TTL plus 2 ms. The adapter also checks the window after awaiting the result. Clock jumps on Redis hosts can violate drift assumptions.
- Each retry uses one library round and a new token. The adapter doubles the delay ceiling up to MaxRetryDelay and samples the upper half with a 1 ms minimum. The acquisition budget includes waiting for connection initialization, retries and responses. The participant timeout covers connection and Redis operations. A slow participant can consume the budget even when three grants exist.
- The library attempts ownership-checked cleanup after a failed round. Cancellation stops waiting but cannot recall a submitted write. The adapter disposes a late result asynchronously. Fail-fast backlog policy reduces disconnected queuing. A delayed command, process crash or unreachable participant can still leave a key until expiry.
- The adapter samples status at the smaller of one quarter TTL and 250 ms and checks it on reads. Observed loss is terminal and triggers disposal. The [extension script](https://github.com/samcook/RedLock.net/blob/release-2.3.2/RedLockNet.SERedis/Lua/Extend.lua) can recreate missing keys. Sampling can miss transient loss. Timer delays, thread pool starvation or a paused process can leave an old owner executing after expiration.
- A partition can prevent renewal while another client reaches a majority. A restart can erase a grant before expiry. A recovered quorum cannot prove continuous ownership. The probe tests unavailable nodes and controlled token replacement. It does not simulate arbitrary partitions, server clock changes or process suspension.
- For critical writes, retain PostgreSQL constraints, transactions and concurrency checks. A fencing scheme would require monotonically increasing epochs from an authoritative allocator and atomic rejection of stale epochs at every protected write. Random ownership tokens cannot provide this ordering.
