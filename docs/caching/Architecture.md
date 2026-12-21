# Distributed Caching Architecture

## 1. Document Status

| Property | Value |
| --- | --- |
| Status | Proposed — Implementation Pending |
| Project | Modular SaaS E-Commerce |
| Architecture | Multi-Tenant Modular Monolith |
| Runtime | ASP.NET Core / .NET 10 |
| Distributed Cache | Redis Cluster |
| Caching Library | Microsoft.Extensions.Caching.Hybrid |
| Redis Client | StackExchange.Redis |
| Messaging | RabbitMQ |
| Source of Truth | PostgreSQL |

This document defines the target architecture, technical principles, implementation constraints, and reliability expectations for the distributed caching infrastructure.

It describes the intended architecture, not the current implementation.

Implementation progress and verification results must be tracked separately in:

- [Implementation Plan](ImplementationPlan.md)
- [Progress](Progress.md)

Existing repository architecture and development rules remain applicable.

---

## 2. Scope and Objectives

The objective is to introduce a scalable, reliable, observable, and maintainable distributed caching infrastructure into the existing modular monolith.

The caching infrastructure should support the current single-instance deployment while preparing the application for horizontal scaling and a potential future evolution toward microservices.

### 2.1. Objectives

- Reduce unnecessary database queries.
- Improve read performance and response latency.
- Support multiple API instances.
- Maintain tenant and store isolation.
- Reduce cache stampede effects.
- Support distributed cache invalidation.
- Provide distributed coordination primitives.
- Support event-driven cache invalidation.
- Introduce distributed rate limiting.
- Provide operational visibility into caching behavior.
- Handle Redis connectivity and availability failures gracefully.

### 2.2. Scope

The planned infrastructure includes:

- Redis Cluster
- Multi-Level Caching
- Cache-Aside Pattern
- HybridCache
- Redis Pub/Sub Backplane
- Key-Based and Tag-Based Invalidation
- Cache Stampede Protection
- Request Coalescing
- Coordinated Cache Population
- Early Refresh (proposed; requires separate issue scope approval)
- Distributed Locking
- Distributed Rate Limiting
- Event-Driven Cache Invalidation
- Resilience and Failure Handling
- Security
- Observability

### 2.3. Non-Goals

The following are outside the scope of this initiative:

- Migrating the modular monolith to microservices.
- Replacing PostgreSQL with Redis.
- Replacing RabbitMQ with Redis Pub/Sub.
- Redesigning existing business workflows.
- Replacing existing PostgreSQL concurrency mechanisms.
- Caching every query or database operation.
- Introducing unnecessary infrastructure or abstraction layers.
- Guaranteeing strong consistency through caching alone.
- Introducing Kubernetes solely for Redis deployment.

---

## 3. Architectural Principles

### 3.1. Source of Truth

PostgreSQL remains the authoritative source of business data.

Redis is a supporting infrastructure component and must not become the authoritative source of:

- Product information
- Order state
- Payment state
- Inventory reservations
- Subscription entitlements
- Tenant ownership
- Authorization decisions

Cache loss must not result in permanent business data loss.

### 3.2. Module Ownership

Each module remains responsible for its own business data.

The module that owns a cached representation is responsible for:

- Cache key definitions
- Cache policies
- Cache expiration
- Cache population
- Invalidation rules
- Relevant integration events

Shared infrastructure provides reusable mechanisms, not centralized business ownership.

Modules must not directly modify another module's cache entries through raw Redis operations.

Cross-module invalidation must follow explicit contracts and existing integration patterns.

### 3.3. Layer Boundaries

The caching implementation must respect the existing Clean Architecture boundaries.

| Layer | Responsibility |
| --- | --- |
| Domain | Business rules, invariants, aggregates and domain events |
| Application | Use cases, cache-related abstractions where necessary, orchestration |
| Infrastructure | Redis, HybridCache, serialization, backplane and distributed coordination |
| API / Host | Dependency injection, configuration, middleware and composition root |

The Domain layer must remain independent of Redis, HybridCache, RabbitMQ clients, and caching frameworks.

### 3.4. Explicit Caching

Caching must be introduced intentionally for identified use cases.

Do not automatically cache every MediatR query through a global pipeline behavior.

Each cached use case must have a documented:

- Ownership boundary
- Cache identity
- Expiration policy
- Invalidation strategy
- Consistency requirement
- Failure policy

Prefer the existing query and read service boundaries over introducing a new generic query infrastructure.

---

## 4. Target System Architecture

The following diagram represents the intended architecture after the planned implementation.

```mermaid
flowchart TB
    CLIENT[Client Requests]
    ENTRY[HTTP Entry Point / Load Balancer]

    subgraph API1[API Instance A]
        APP1[Application Modules]
        L1A[L1 Local Cache]
    end

    subgraph API2[API Instance B]
        APP2[Application Modules]
        L1B[L1 Local Cache]
    end

    subgraph API3[API Instance C]
        APP3[Application Modules]
        L1C[L1 Local Cache]
    end

    REDIS[(Redis Cluster - L2)]
    BACKPLANE[Redis Pub/Sub Backplane]
    DB[(PostgreSQL Module Databases)]
    OUTBOX[Transactional Outbox Workers]
    MQ[RabbitMQ]
    INVALIDATOR[Cache Invalidation Processor]

    CLIENT --> ENTRY
    ENTRY --> APP1
    ENTRY --> APP2
    ENTRY --> APP3

    APP1 --> L1A
    APP2 --> L1B
    APP3 --> L1C

    L1A --> REDIS
    L1B --> REDIS
    L1C --> REDIS

    APP1 -->|Cache miss| DB
    APP2 -->|Cache miss| DB
    APP3 -->|Cache miss| DB

    DB --> OUTBOX
    OUTBOX --> MQ
    MQ --> INVALIDATOR

    INVALIDATOR --> REDIS
    INVALIDATOR --> BACKPLANE

    BACKPLANE -.-> L1A
    BACKPLANE -.-> L1B
    BACKPLANE -.-> L1C
```

Multiple API instances are part of the target architecture and integration testing strategy. They are not assumed to be currently deployed.

Production use of multi-instance application caching requires verified cross-instance invalidation and missed-notification recovery behavior. Until that behavior is verified under Issue #35, initial application caching must remain single-instance or use an explicitly documented stale-data policy appropriate to each cached response.

---

## 5. Technology Stack

| Responsibility | Technology |
| --- | --- |
| Local caching | HybridCache in-process storage |
| Distributed caching | Redis Cluster |
| Unified caching API | Microsoft.Extensions.Caching.Hybrid |
| Distributed cache provider | Microsoft.Extensions.Caching.StackExchangeRedis |
| Redis client | StackExchange.Redis |
| Cache backplane | Redis Pub/Sub |
| Distributed locking | StackExchange.Redis and atomic Redis operations |
| Rate limiting | Redis and Lua |
| Durable integration events | RabbitMQ |
| Reliable event publication | Transactional Outbox |
| Structured logging | Serilog |
| Metrics | .NET Metrics / Prometheus |
| Visualization | Grafana |
| Container orchestration | Docker Compose |
| Automated testing | MSTest and Testcontainers |

Reuse existing technologies and project conventions whenever possible.

Additional dependencies must have a concrete implementation requirement.

---

## 6. Repository Organization

Shared caching mechanisms should be placed within the existing BuildingBlocks architecture.

The following structure represents a proposed logical organization:

```text
src/
├── BuildingBlocks/
│   ├── BuildingBlocks.Application/
│   │   └── Abstractions/
│   │       └── Caching/
│   │
│   └── BuildingBlocks.Infrastructure/
│       └── Caching/
│           ├── Configuration/
│           ├── Connection/
│           ├── Hybrid/
│           ├── Keys/
│           ├── Backplane/
│           ├── Invalidation/
│           ├── Locking/
│           ├── RateLimiting/
│           └── Observability/
│
├── Modules/
│   ├── Catalog/
│   ├── Store/
│   └── ...
│
└── Host/
    └── ECommerce.API/

docs/
└── caching/
    ├── Architecture.md
    ├── ImplementationPlan.md
    └── Progress.md
```

This structure is not a requirement to create every directory immediately.

Directories and abstractions should be introduced incrementally when required by an implementation task.

Module-specific cache keys, policies, and invalidation handlers should remain within their owning modules.

Before creating new projects or interfaces, inspect the existing repository structure and reuse established conventions.

---

## 7. Redis Cluster Architecture

Redis Cluster is the selected target distributed cache topology.

### 7.1. Proposed Cluster Topology

The initial reference topology consists of three primary nodes and three replica nodes.

```mermaid
flowchart TD
    API[ASP.NET Core API Instances]
    CLIENT[StackExchange.Redis]

    API --> CLIENT

    subgraph CLUSTER[Redis Cluster]
        P1[Primary 1]
        P2[Primary 2]
        P3[Primary 3]

        R1[Replica 1]
        R2[Replica 2]
        R3[Replica 3]

        P1 -->|Replication| R1
        P2 -->|Replication| R2
        P3 -->|Replication| R3

        P1 <-.-> P2
        P2 <-.-> P3
        P3 <-.-> P1
    end

    CLIENT --> P1
    CLIENT --> P2
    CLIENT --> P3
```

### 7.2. Requirements

- Support automatic cluster topology discovery.
- Support Redis Cluster hash-slot routing.
- Handle MOVED and ASK redirections through the client library.
- Support primary failover.
- Configure authentication and network isolation.
- Configure appropriate memory limits and eviction behavior.
- Ensure announced node addresses are reachable by application clients.
- Provide repeatable cluster initialization.
- Avoid manual initialization steps where practical.
- Use Redis database index 0.

### 7.3. Cluster Constraints

Redis Cluster distributes keys across 16,384 hash slots.

Multi-key operations and Lua scripts involving multiple keys must respect same-slot requirements.

Use hash tags only when related keys must be processed atomically.

Do not assign every key belonging to a tenant to the same hash slot without a concrete requirement. This could create uneven data distribution and hot shards.

Redis Cluster uses asynchronous replication. Failover can therefore result in acknowledged Redis writes being lost.

Redis Cluster does not provide strong consistency or guaranteed distributed mutual exclusion across all failure scenarios.

### 7.4. Development and Production Distinction

Running six Redis containers on one development machine is acceptable for learning and integration testing.

However, deploying every Redis node on the same physical server does not provide host-level high availability.

Production topology must consider:

- Independent failure domains
- Available memory
- Network latency
- Operational complexity
- Replica placement
- Recovery requirements

The final production topology must be validated before deployment.

---

## 8. Redis Connection Management

StackExchange.Redis is the low-level Redis client.

### 8.1. Connection Lifecycle

- Reuse long-lived ConnectionMultiplexer instances.
- Register shared connection infrastructure through dependency injection.
- Do not create a ConnectionMultiplexer per request.
- Do not create a connection per cache operation.
- Reuse the shared multiplexer for HybridCache's Redis provider and direct Redis operations where supported.
- Dispose connections through application lifecycle management.
- Keep connection configuration centralized.

Additional multiplexers should only be introduced for demonstrated workload isolation requirements.

### 8.2. Configuration

Redis configuration must support:

- Cluster endpoints
- Authentication credentials
- TLS
- Connection timeout
- Operation timeout
- Connection retry configuration
- Reconnection policy
- Client identification

Configuration must follow existing Options binding and validation conventions.

Secrets must not be committed to source control.

### 8.3. Failure Handling

Redis connection failures must not cause unbounded request retries.

Use bounded timeouts and classify failures before retrying operations.

A timed-out Redis operation may have executed successfully on the server.

Do not blindly retry operations that can produce additional side effects, including:

- Rate limiter token consumption
- Lock acquisition
- Counter increments

---

## 9. Multi-Level Caching

The application will use a two-level caching architecture.

| Level | Storage | Scope |
| --- | --- | --- |
| L1 | In-process memory | Individual API instance |
| L2 | Redis Cluster | Shared across API instances |

HybridCache provides the primary API for cacheable application reads.

### 9.1. Read Flow

```mermaid
flowchart TD
    REQUEST[Read Request]
    L1{L1 Cache Hit?}
    L2{L2 Cache Hit?}
    DB[(Authoritative Database)]
    POPULATE[Populate Cache]
    RESULT[Return Result]

    REQUEST --> L1
    L1 -->|Yes| RESULT
    L1 -->|No| L2
    L2 -->|Yes| RESULT
    L2 -->|No| DB
    DB --> POPULATE
    POPULATE --> RESULT
```

On an L2 hit, HybridCache may also populate the local cache.

### 9.2. Cache-Aside Pattern

Cache-aside is the default caching strategy.

1. Attempt to retrieve a cached representation.
2. On a cache miss, invoke the authoritative read operation.
3. Store the successful result according to the cache policy.
4. Return the result.

Database writes remain independent of cache population.

### 9.3. Cacheable Objects

Prefer caching:

- Read models
- Immutable DTOs
- Query responses
- Public product information
- Category representations
- Store branding information
- Other explicitly approved read projections

Avoid caching:

- EF Core tracked entities
- DbContext instances
- Mutable domain aggregates
- IQueryable instances
- Authentication credentials
- Access or refresh tokens
- Payment provider secrets
- Sensitive customer information without an explicit requirement

Cached objects must not be mutated after retrieval.

---

## 10. Cache Abstraction

Introduce a minimal application-facing cache abstraction where it improves architectural boundaries.

A proposed abstraction name is `ICacheService`.

The abstraction may support:

- Get-or-create operations
- Key-based invalidation
- Tag-based invalidation
- Per-operation cache policies

Each get-or-create operation takes a CachePolicy containing local and distributed expiration durations. Both durations must be positive, and the local duration must be at most the distributed duration. Modules own the policies for their read models and bind their durations at startup when introducing a cached use case. BuildingBlocks.Infrastructure maps the policy to HybridCache entry options.

The Infrastructure implementation should delegate supported operations to HybridCache.

Do not recreate HybridCache functionality unnecessarily.

Do not expose the following types through application-facing abstractions:

- RedisKey
- RedisValue
- IDatabase
- ISubscriber
- ConnectionMultiplexer
- Redis-specific exceptions

Distributed locking and rate limiting have different semantics from application caching and should use focused abstractions.

Potential abstractions include:

- ICacheService
- ICacheBackplane
- IDistributedLock
- IDistributedRateLimiter

These names are proposals. Final interfaces and signatures must follow actual implementation requirements and repository conventions.

---

## 11. Multi-Tenancy and Cache Key Design

Tenant isolation is a mandatory correctness requirement.

### 11.1. Identity Verification

The current application distinguishes between:

- Authenticated tenant identity
- Tenant GUID representation
- Commerce StoreId
- Store aggregate identity
- Public store slug

These identifiers must not be assumed to be interchangeable.

Before implementing cache keys, inspect the actual identity resolution and ownership behavior of the relevant use case.

Pay particular attention to existing commerce StoreId arguments that may represent a tenant GUID rather than the Store aggregate identifier.

### 11.2. Key Naming Convention

Use explicit, deterministic, versioned cache keys.

Proposed format:

```text
ecommerce:<environment>:<module>:v<schema-version>:<scope>:<scope-id>:<resource>:<identifier>
```

Examples:

```text
ecommerce:prod:catalog:v1:store:42:product:100

ecommerce:prod:catalog:v1:store:42:category:20

ecommerce:prod:catalog:v1:store:42:categories

ecommerce:prod:store:v1:tenant:15:branding
```

These identifiers are illustrative examples, not assumptions about actual identifier types.

### 11.3. Key Rules

- Include the correct tenant or store scope.
- Include module ownership.
- Include a representation or schema version.
- Include all query parameters that affect the cached result.
- Normalize identifiers and query parameters consistently.
- Avoid embedding sensitive personal information.
- Do not trust a tenant identifier supplied directly by an unvalidated client.
- Avoid uncontrolled key cardinality.
- Bound key length.
- Centralize key generation where meaningful.

Authorization and ownership checks must occur independently of cache hits.

### 11.4. Query-Based Keys

Different query parameters must produce different cache identities.

Relevant parameters may include:

- Page number
- Page size
- Sorting
- Filters
- Language
- Currency
- Visibility scope

Normalize and hash complex query parameters when appropriate.

Do not cache unrestricted user-generated query combinations without considering cardinality and memory consumption.

### 11.5. Redis Hash Tags

Use Redis hash tags when a multi-key atomic operation requires related keys to share a slot.

Example:

```text
ecommerce:prod:lock:{catalog:store42:product100}

ecommerce:prod:coordination:{catalog:store42:product100}:state
```

Hash tags are a cluster-routing mechanism, not a substitute for tenant isolation.

---

## 12. Initial Cache Candidates

Initial caching should focus on selected Catalog and Store read operations.

| Data | Initial Direction |
| --- | --- |
| Product details | Cache candidate |
| Category details | Cache candidate |
| Category hierarchy | Cache candidate |
| Brands | Cache candidate |
| Product attributes | Cache candidate |
| Store branding | Cache candidate |
| Public product listings | Conditional candidate |
| Storefront price display | Conditional candidate |
| Checkout price resolution | Authoritative read |
| Inventory reservation | Authoritative operation |
| Payment state | Out of initial scope |
| Order state | Out of initial scope |
| Subscription entitlement | Authoritative check |
| Authorization and ownership | Authoritative check |

Caching must not weaken existing business correctness guarantees.

Public storefront product projections must be inspected for embedded Pricing or Inventory data before caching.

If a cached representation contains data owned by multiple modules, its owner must define invalidation requirements for all contributing dependencies.

### 12.1. Storefront Publication

The repository analysis identified a potential discrepancy between the documented published-store lookup and the current general store-by-slug endpoint.

Verify and resolve this behavior before caching the affected storefront response.

A cached storefront response must not allow a suspended, unpublished, or unauthorized store to bypass required access checks.

### 12.2. Performance Baseline

Before introducing caching to a use case, identify:

- Existing query latency
- Database query count
- Expected read frequency
- Data change frequency
- Acceptable freshness window

Caching decisions should be supported by measurements where possible.

---

## 13. Cache Expiration Policies

Expiration policies must reflect the consistency requirements of each use case.

The following values are proposed starting points for development and measurement, not fixed production requirements.

| Cache Category | L1 TTL | L2 TTL |
| --- | --- | --- |
| Product details | 30 seconds | 5 minutes |
| Categories | 1 minute | 15 minutes |
| Brands | 1 minute | 15 minutes |
| Store branding | 30 seconds | 5 minutes |
| Product listings | 15 seconds | 2 minutes |
| Negative cache entries | Disabled by default | Disabled by default |

### 13.1. Rules

- Every application cache entry must have an explicit expiration policy.
- L1 expiration should generally be shorter than L2 expiration.
- Prefer absolute expiration initially.
- Do not use indefinite cache expiration for business representations.
- Set `Caching:JitterPercentage` to an integer from 0 to 20. The default is 10 and 0 disables jitter.
- The shared cache samples one reduction per lookup and applies it to both configured TTLs when preparing entry options. The configured durations remain upper bounds and L1 stays at or below L2. Cache hits do not renew existing absolute expirations.
- TTL does not replace invalidation.
- Avoid extending stale data indefinitely.
- Tune expiration values using observed behavior.

Negative caching remains disabled. The team deferred it for Issue #32 because no measured workload currently justifies caching missing resources. Before enabling it for a future use case, verify ownership, short expiration, invalidation on creation, and cache penetration risks.

Errors, timeouts, and unsuccessful database operations must not be cached as successful results.

---

## 14. Cache Invalidation

Invalidation is preferred over directly updating cached representations after business writes.

### 14.1. Write Flow

```mermaid
flowchart TD
    CMD[Command]
    DOMAIN[Execute Business Operation]
    DB[Commit Database Transaction]
    INVALIDATE[Invalidate Affected Cache Entries]
    BACKPLANE[Notify Other API Instances]

    CMD --> DOMAIN
    DOMAIN --> DB
    DB --> INVALIDATE
    INVALIDATE --> BACKPLANE
```

The database transaction must commit before invalidating affected cached data.

If the transaction rolls back, invalidation must not be treated as a committed business change.

A failed cache invalidation must not falsely report that an already committed database transaction failed or was rolled back.

### 14.2. Key-Based Invalidation

Use key-based invalidation when the affected cache identities are known.

Examples:

- Product detail changed
- Category detail changed
- Store branding changed

### 14.3. Tag-Based Invalidation

Use tags to associate related cached representations.

Example tags:

```text
catalog:store:42:products

catalog:store:42:product:100

catalog:store:42:categories

store:tenant:15:branding
```

Tags must include appropriate ownership and tenant/store scope.

HybridCache tag invalidation is logical invalidation rather than immediate physical deletion of every matching entry.

Do not depend on tag invalidation metadata alone for strict authorization or business consistency guarantees.

### 14.4. Dependency Invalidation

A product update may affect:

- Product detail cache
- Product listing cache
- Category-specific product listings
- Brand-specific product listings

The owning module must define which representations depend on each mutation.

Avoid broad invalidation when targeted invalidation is sufficient.

### 14.5. Concurrent Cache Population

Cache invalidation and cache population can race.

Example:

1. A reader starts loading an old database value.
2. A writer commits an updated value.
3. The writer invalidates the cache.
4. The original reader completes and repopulates the cache with the old value.

This race must be considered explicitly.

For use cases requiring stronger freshness guarantees, evaluate generation-based keys, version-aware population, or another justified coordination mechanism.

The initial architecture provides bounded eventual consistency, not linearizable cache reads.

---

## 15. Distributed Cache Invalidation Backplane

Each API instance maintains an independent L1 cache.

HybridCache invalidation affects the current instance and shared secondary storage, but does not automatically invalidate in-memory entries on other API instances.

A Redis Pub/Sub backplane will propagate invalidation notifications.

### 15.1. Backplane Flow

```mermaid
sequenceDiagram
    participant A as API Instance A
    participant DB as PostgreSQL
    participant R as Redis L2
    participant P as Redis Pub/Sub
    participant B as API Instance B
    participant C as API Instance C

    A->>DB: Commit business change
    A->>R: Invalidate affected entries
    A->>A: Invalidate local entries
    A->>P: Publish invalidation message
    P-->>B: Invalidation notification
    P-->>C: Invalidation notification
    B->>B: Handle local invalidation
    C->>C: Handle local invalidation
```

### 15.2. Proposed Channel Convention

```text
ecommerce:<environment>:cache:invalidation:v1
```

### 15.3. Message Contract

A backplane message should contain only the metadata required for invalidation.

The version 1 notification carries a single target.

| Field | Purpose |
| --- | --- |
| MessageId | Message identity |
| SchemaVersion | Contract compatibility |
| OriginInstanceId | Publishing application instance |
| Kind | Serialized as `key` or `tag` |
| Target | The full cache key or tag, including the scope encoded by its owning module |

Backplane messages must not contain cached business payloads or sensitive information.

The API publishes after HybridCache invalidation succeeds. Publication failures are logged separately because the originating business write may already be committed. The publisher does not retry an uncertain publication.

### 15.4. Subscriber Implementation

Use a hosted background service or another lifecycle-managed subscriber.

The subscriber must:

- Establish subscriptions during application startup.
- Handle reconnections.
- Validate incoming messages.
- Respect cancellation and application shutdown.
- Use bounded processing resources.
- Ignore irrelevant messages.
- Handle duplicate notifications safely.
- Avoid publishing another notification while processing a received notification.

The exact local invalidation mechanism must be validated against the selected HybridCache version.

Do not assume that HybridCache exposes a public local-only removal API.

If the implementation initially uses standard HybridCache removal operations on receiving instances, document and test the resulting repeated L2 invalidations. Prevent notification loops.

---

## 16. Backplane Reliability

Redis Pub/Sub provides at-most-once delivery.

A disconnected subscriber may permanently miss invalidation notifications.

The backplane is therefore a low-latency invalidation mechanism, not a durable event transport.

### 16.1. Reliability Requirements

- Detect connection and subscription failures.
- Restore subscriptions after connectivity recovery.
- Use bounded recovery attempts and backoff where appropriate.
- Avoid duplicate subscriptions.
- Handle duplicate invalidations safely.
- Record connection and subscription state.
- Record publication and processing failures.
- Bound stale L1 data through expiration policies.

### 16.2. Recovery Strategy

When backplane connectivity is lost, the application must not assume that its local cache is fully synchronized.

Evaluate the following recovery mechanisms:

- Temporarily bypassing L1 reads and writes.
- Invalidating affected local entries through supported mechanisms.
- Allowing previous L1 entries to expire before restoring normal reads.
- Generation-based invalidation where justified.

Any L1 bypass recovery strategy must also account for in-flight cache population.

The selected recovery policy must be implemented and verified during the Backplane Reliability phase.

### 16.3. Delivery Guarantees

Do not claim:

- Exactly-once delivery
- Durable Pub/Sub delivery
- Guaranteed global ordering
- Immediate consistency across disconnected instances

Durable invalidation intent belongs to the transactional messaging infrastructure.

---

## 17. Cache Stampede Protection

Cache stampede occurs when concurrent requests attempt to regenerate the same expired or missing cache entry.

### 17.1. Local Request Coalescing

HybridCache's built-in stampede protection should be used for concurrent cache population within the same application instance.

Do not introduce an additional local locking mechanism unless a demonstrated requirement exists.

### 17.2. Distributed Coordination

HybridCache's in-process coordination does not prevent different API instances from concurrently executing the same cache factory.

Distributed cache population coordination may be introduced for expensive or highly requested reads.

```mermaid
flowchart TD
    MISS[Cache Miss]
    LOCK{Acquire Distributed Lock}
    CHECK[Recheck Shared Cache]
    EXISTS{Entry Exists?}
    DB[Load Authoritative Data]
    POPULATE[Populate Cache]
    RELEASE[Release Lock]
    WAIT[Bounded Wait with Jitter]
    RESULT[Return Result]

    MISS --> LOCK
    LOCK -->|Acquired| CHECK
    CHECK --> EXISTS
    EXISTS -->|Yes| RELEASE
    EXISTS -->|No| DB
    DB --> POPULATE
    POPULATE --> RELEASE
    RELEASE --> RESULT

    LOCK -->|Not acquired| WAIT
    WAIT --> MISS
```

### 17.3. Requirements

- Recheck shared cache after acquiring the lock.
- Ensure the recheck does not accidentally return an obsolete L1 value.
- Bound lock acquisition attempts.
- Bound total request waiting time.
- Respect cancellation tokens.
- Use jitter to avoid synchronized retries.
- Release the lock safely.
- Handle lock expiry.
- Define behavior when the lock or Redis is unavailable.
- Avoid distributed locking for inexpensive queries where coordination costs exceed the benefit.

A distributed lock used for cache population is a performance optimization. It is not an authoritative business consistency mechanism.

---

## 18. Early Refresh

Early refresh is a proposed capability, not an assigned implementation task in Issues #30–#42. It requires a separately approved issue or scope extension before implementation.

Early refresh aims to regenerate frequently accessed entries before their expiration.

It should be introduced after basic caching and distributed stampede protection are verified.

### 18.1. Proposed Behavior

A cache policy may distinguish between:

- Refresh threshold
- Hard expiration

Before the refresh threshold, return the existing valid cached value.

After the refresh threshold, an eligible request may initiate coordinated refresh while the existing value remains valid.

After hard expiration, follow the normal cache-miss flow.

### 18.2. Requirements

- Prevent uncontrolled parallel refresh operations.
- Coordinate refresh across API instances where necessary.
- Keep refresh operations cancellable.
- Avoid unbounded background tasks.
- Preserve existing DI scope requirements.
- Prevent refresh operations from overwriting explicitly invalidated data with obsolete results.
- Bound maximum data staleness.
- Record refresh attempts, failures, and duration.

Do not assume HybridCache provides a native early-refresh feature suitable for this design.

Evaluate the selected library's capabilities before introducing a custom mechanism.

---

## 19. Distributed Locking

Redis-based distributed locking will be introduced as a reusable coordination mechanism.

### 19.1. Initial Lock Strategy

Use an atomic Redis operation equivalent to:

```text
SET lock-key unique-owner-token NX PX lease-duration
```

Every successful acquisition must have a unique ownership token.

Lock release must atomically verify ownership before deleting the key.

A Lua script or a supported equivalent atomic Redis command may be used.

### 19.2. Lock Lifecycle

A distributed lock operation should support:

- Acquisition
- Ownership identification
- Lease expiration
- Bounded acquisition timeout
- Cancellation
- Ownership-checked release
- Ownership-checked renewal when required

### 19.3. Reliability Constraints

A lock lease may expire while its original owner is still executing.

Redis failover may also result in loss of a lock key.

A successful acquisition therefore does not guarantee that overlapping execution is impossible under every failure scenario.

For correctness-critical resources, evaluate fencing tokens and authoritative concurrency checks enforced by the resource being protected.

### 19.4. RedLock.net

Issue #37 uses [RedLock.net](https://github.com/samcook/RedLock.net) for experimental quorum-based locking. Infrastructure owns the factory, connections, configuration and adapter. Use five independent Redis instances outside the caching cluster. Five containers on one host share a failure domain.

RedisCluster is the default. RedLockNet requires explicit selection. Keep every client for a resource on the same provider. The adapter delegates acquisition, automatic extension and release to RedLock.net 2.3.2. Acquisition requires at least three grants and positive validity after elapsed time and drift. Quorum acquisition does not establish consensus.

All handles support asynchronous disposal and observed ownership loss. The Cluster handle implements the optional `IManuallyRenewableDistributedLockHandle` capability. RedLock.net automatically extends the lease and exposes no manual renewal operation.

The adapter stops automatic extension on observed loss and never clears that observation. The library can recreate missing keys during extension. Sampling may miss a transient loss, especially across process pauses. Retain authoritative resource checks.

See [RedLock.net operations and limitations](RedLockNet.md) for configuration, verification, migration and rollback. Production adoption requires a separate architectural decision.

### 19.5. Initial Use Cases

The initial use case is distributed cache population coordination.

Do not replace existing PostgreSQL advisory locks or business concurrency controls for:

- Payment refunds
- Order operations
- Inventory reservations
- Payment admission
- Other correctness-critical workflows

---

## 20. Distributed Rate Limiting

A Redis-backed Token Bucket algorithm will provide rate limiting across multiple API instances.

### 20.1. Architecture

```mermaid
flowchart TD
    REQUEST[HTTP Request]
    POLICY[Resolve Rate Limit Policy]
    LUA[Execute Atomic Lua Script]
    REDIS[(Redis Cluster)]
    ALLOW{Allowed?}
    NEXT[Continue Request]
    REJECT[HTTP 429 Too Many Requests]

    REQUEST --> POLICY
    POLICY --> LUA
    LUA --> REDIS
    REDIS --> ALLOW
    ALLOW -->|Yes| NEXT
    ALLOW -->|No| REJECT
```

### 20.2. Token Bucket State

Each bucket should maintain the state required to calculate:

- Available tokens
- Last refill timestamp
- Refill rate
- Bucket capacity
- Requested token cost

Policy configuration should remain explicit.

### 20.3. Requirements

- Execute token refill and consumption atomically.
- Use a consistent time source, preferably Redis server time.
- Handle backward clock movement defensively.
- Use cluster-compatible key design.
- Set expiration for inactive buckets.
- Avoid unbounded key cardinality.
- Support configurable capacity and refill rates.
- Return retry information when possible.
- Return HTTP 429 when the configured limit is exceeded.
- Handle script cache misses and primary failover.
- Avoid blindly retrying uncertain token consumption operations.

### 20.4. Rate Limit Scope

Rate limiting may be applied by:

- IP address
- Authenticated user
- Tenant
- Store
- Endpoint policy

Identity resolution must follow existing authentication and tenancy rules.

Forwarded IP information must only be trusted through properly configured trusted proxies.

The API uses endpoint metadata to select an explicit policy. For controller
actions without a policy attribute, authenticated requests with a tenant and
user use `TenantApi`. Other authenticated requests use `TenantlessApi` by IP,
and anonymous requests use `PublicApi` by IP. Health checks, development API
documentation, and unmatched routes are outside the controller defaults.
Authorization runs before the limiter. Rejected authorization requests keep
their existing responses and do not consume a token.

| Policy | Target | Capacity | Tokens per second | Redis failure |
| --- | --- | ---: | ---: | --- |
| `TenantApi` | Default per tenant user | 120 | 10 | Fail open |
| `TenantlessApi` | Default per IP for authenticated requests without a tenant and user pair | 120 | 10 | Fail open |
| `PublicApi` | Default per IP for anonymous requests | 120 | 10 | Fail open |
| `InventoryRead` | Inventory search per tenant user | 20 | 2 | Fail open |
| `AuthEntry` | Login and registration per IP | 10 | 0.2 | Fail closed |
| `AuthSession` | Session, refresh, and logout per IP | 60 | 5 | Fail open |
| `PaymentWebhook` | Payment webhooks per IP | 300 | 30 | Fail open |
| `NotificationWebhook` | Notification webhooks per IP | 300 | 30 | Fail open |
| `CheckoutCallback` | Payment and subscription callbacks per IP | 120 | 10 | Fail open |
| `InternalIntegration` | Customer sync and store provisioning per IP | 300 | 30 | Fail open |

These are configurable starting values. Endpoints sharing a policy also share
its bucket for the same tenant user or IP. An explicit policy replaces the
default for the action. Startup validation requires each API policy to declare
its expected scope when rate limiting is enabled.

The API accepts one forwarded IP hop from exact addresses configured in
`ReverseProxy:KnownProxies`. The production compose file exposes the directly
connected proxy through `API_TRUSTED_PROXY_IP`. Set it to the proxy's
address as seen by the API. A multi-hop topology needs its own trust
configuration. With direct access the connection's remote address is used.
Clients sharing a NAT or an intermediary that does not forward its client
address share an IP bucket. Provider webhook limits should account for traffic
aggregated behind provider addresses.

The Redis-backed development workspace enables rate limiting by default.
`DEV_RATE_LIMITING_ENABLED=false` disables it there. Base configuration keeps
the feature off. To activate it in a shared environment, configure Redis
through `Caching:Redis`, configure trusted proxies for proxied traffic, and set
`RateLimiting:Enabled=true`. Disabling that setting and restarting the API
removes rate limiting from its request pipeline.

### 20.5. Failure Policy

Rate limiter failure behavior must be defined per policy.

Public, low-risk endpoints may use an explicitly configured fail-open or local fallback policy.

Security-sensitive endpoints should use a conservative failure policy.

Redis unavailability must not be misrepresented as an actual rate-limit rejection.

Rate limiting is not a substitute for strict business quota enforcement.

---

## 21. Event-Driven Cache Invalidation

The existing RabbitMQ and transactional Outbox infrastructure will be reused for durable invalidation intent.

Do not introduce a second generic message broker or duplicate the existing Outbox engine.

### 21.1. Target Flow

```mermaid
flowchart TD
    CMD[Module Command]
    DOMAIN[Business State Change]

    subgraph TX[Module Database Transaction]
        DATA[(Business Data)]
        OUTBOX[(Outbox Message)]
    end

    WORKER[Existing Outbox Processor]
    MQ[RabbitMQ]
    CONSUMER[Cache Invalidation Consumer]
    PROCESSOR[Invalidation Processing]
    REDIS[(Redis L2)]
    BACKPLANE[Redis Pub/Sub]
    L1A[API Instance A L1]
    L1B[API Instance B L1]
    L1C[API Instance C L1]

    CMD --> DOMAIN
    DOMAIN --> DATA
    DOMAIN --> OUTBOX
    OUTBOX --> WORKER
    WORKER --> MQ
    MQ --> CONSUMER
    CONSUMER --> PROCESSOR
    PROCESSOR --> REDIS
    PROCESSOR --> BACKPLANE

    BACKPLANE --> L1A
    BACKPLANE --> L1B
    BACKPLANE --> L1C
```

### 21.2. Existing Infrastructure

Reuse existing patterns where appropriate:

- Module-owned Outbox persistence
- Shared PostgreSQL Outbox processing
- Publisher confirmations
- Typed publisher identities
- Claim-based workers
- Lease management
- Bounded retries
- Exponential backoff and jitter
- RabbitMQ retry queues
- Dead-letter queues
- Existing Inbox infrastructure where a durable processing boundary is required

CatalogDbContext and StoreDbContext inherit DomainEventOutboxDbContext. Product, Category and Store record module-owned domain facts. Each context maps its facts to integration events before the same EF Core SaveChangesAsync call persists business changes and Outbox rows. A rollback leaves neither change committed. A pending store deletion records both identifiers before removal. The context rejects a deletion fact without a matching deleted entity.

Catalog coalesces repeated changes of the same kind on one aggregate before a save. Notifications identify representations to refresh and do not provide a history of every intermediate value. No response currently uses tags. The direct receivers rebuild exact keys from validated identifiers. Catalog uses the same commerce StoreId as its queries. Store admin information uses TenantId, independently of the store aggregate ID.

### 21.3. Integration Events

Prefer business-oriented integration events where they represent meaningful committed facts.

Catalog and Store use three versioned notification contracts. Each carries an event ID, UTC occurrence time, aggregate identifiers and a numeric change kind. Consumers derive the key locally and never apply state from the event. Preserve existing enum numbers. Deploy receiver support for new kinds before publishing them because unknown kinds are treated as invalid data.

| Routing key | Consumer queue | Key inputs |
| --- | --- | --- |
| catalog.product-changed.v1 | ecommerce.catalog.cache-invalidation | Catalog StoreId and ProductId |
| catalog.category-changed.v1 | ecommerce.catalog.cache-invalidation | Catalog StoreId for the tree, with CategoryId identifying the changed category |
| store.store-changed.v1 | ecommerce.store.cache-invalidation | TenantId for admin information, with StoreId identifying the Store aggregate |

The Host registers separate consumer identities under Modules:Catalog:CacheInvalidationConsumer and Modules:Store:CacheInvalidationConsumer. Both default to disabled and require Redis when enabled. Keep queue names distinct. Bindings come from contract constants. Ensure the durable queues and bindings exist before enabling producers. Disabling a consumer stops delivery to that process but leaves its durable queue intact.

Do not create events for every database mutation without identifying an actual invalidation requirement.

Cache invalidation mapping should remain the responsibility of the owning cache representation.

### 21.4. Durable Processing

Issue #39 uses direct processing. The receiver must await key removal and backplane publication before returning success. The shared RabbitMQ consumer routes failures through confirmed retry or dead-letter publication before settling the original delivery. A Redis publish result does not confirm eviction by every subscriber. The Inbox alternative below is outside this flow.

If processing directly:

- Perform required invalidation operations.
- Publish the necessary backplane notification.
- Acknowledge only after successful processing.
- Route failures through the established retry mechanism.

If durable Inbox processing is selected:

- Persist receipt before acknowledging RabbitMQ.
- Perform invalidation through a retryable worker.
- Mark the message as processed only after required invalidation operations succeed.

Redis operations and PostgreSQL Inbox state cannot be assumed to share an atomic transaction.

A crash after invalidation but before marking a message as processed may result in repeated invalidation.

Repeated invalidation must be safe.

### 21.5. Local and Distributed Invalidation

Keep immediate post-commit invalidation for the existing Catalog and Store writes. Stage the corresponding business event in the same transaction as the change, even when immediate removal is expected to succeed.

Durable Outbox processing provides recovery when the immediate invalidation fails or the application crashes.

The fast path logs expected Redis removal and publication failures after commit. The durable receiver propagates failures to RabbitMQ. Both paths use the same key builders. Repeated removal may evict a fresh value and increase database reads. A delayed message cannot restore historical state because the payload contains no cached value.

A factory that captured old state can still repopulate the cache after both paths finish. A subsequent invalidation can evict the refill, but a subsequent event is not guaranteed. Expiration remains a fallback. Redis Pub/Sub can also miss disconnected subscribers. Neither the polling interval nor L1 TTL bounds total staleness across outages, backlog and late fills.

### 21.6. Ordering

RabbitMQ consumers and independent module workers do not guarantee global event ordering.

Invalidation must not depend on events arriving in exact chronological order.

If future operations update cached data directly, explicit version or revision handling will be required to prevent stale events from overwriting newer values.

### 21.7. Deployment and recovery

1. Apply the additive migrations to separate module databases before deploying writers. Catalog uses `20261220104408_AddCatalogOutbox` and Store uses `20261220104410_AddStoreOutbox`. Both create a local `OutboxMessages` table and three indexes. Configure each module's database connection using the deployment environment. Never point the two workers at the same Outbox table.
2. Configure Redis, the backplane environment and RabbitMQ. Use an isolated RabbitMQ virtual host per environment. Enable the Catalog and Store consumers first. Check the expected exchange bindings, consumers, retry queues and dead-letter queues before enabling publication. A publisher confirmation cannot prove that every intended queue was bound.
3. Enable the two Outbox workers. The flags below control hosted processing. **Writes always stage durable rows**, even when workers are disabled. The base configuration disables all four flags. Pending rows will accumulate until workers are started. Plan storage and retention for published rows.
4. Check pending age, expired claims, failed Outbox rows and both `.dead-letter.queue` queues. The default worker polls every five seconds, with twenty rows per batch and a ten-attempt budget. The configured consumer retry delays are 5, 30, 120 and 600 seconds. Invalid payloads go directly to dead-letter routing. Investigate terminal failures and replay only validated events with their original ID, routing key and UTC timestamp after correcting the cause.
5. To stop delivery, disable publishers first and drain the queues before disabling consumers. For application rollback, preserve the additive tables and queued work. Downgrading these migrations drops the Outbox tables and can destroy pending messages. Only consider schema rollback after reconciliation and backup.

Example environment overrides for a fully enabled deployment, after topology verification

```text
Caching__Redis__Enabled=true
Modules__Catalog__CacheInvalidationConsumer__Enabled=true
Modules__Store__CacheInvalidationConsumer__Enabled=true
Modules__Catalog__Outbox__Enabled=true
Modules__Store__Outbox__Enabled=true
```

Run the isolated PostgreSQL, RabbitMQ and Redis test with Docker available

```sh
dotnet test src/Host/tests/ECommerce.API.IntegrationTests
```

---

## 22. Consistency Model

The caching architecture provides eventual consistency for approved cached read representations.

It does not provide strong consistency across PostgreSQL, Redis, RabbitMQ, and all API instances.

| Operation | Consistency Requirement |
| --- | --- |
| Public catalog browsing | Bounded eventual consistency |
| Category and brand browsing | Bounded eventual consistency |
| Store branding | Bounded eventual consistency |
| Checkout price resolution | Authoritative read |
| Inventory reservation | Authoritative transactional operation |
| Payment operations | Existing authoritative workflow |
| Tenant authorization | Authoritative validation |
| Subscription entitlement | Authoritative validation |
| Store publication and suspension | Authoritative checks where required |

A cached value must never be used to bypass a required business validation.

Expiration, invalidation, event delivery, and coordination mechanisms reduce stale-data windows but do not eliminate every distributed failure scenario.

---

## 23. Resilience and Failure Handling

The system must degrade predictably when caching infrastructure becomes unavailable.

| Failure | Expected Direction |
| --- | --- |
| L1 cache miss | Attempt L2 |
| L2 cache miss | Load authoritative data |
| Redis timeout during ordinary reads | Bounded fallback where safe |
| Redis connection failure | Continue approved uncached reads |
| Cache population failure | Return authoritative result when safe |
| Invalidation failure | Record failure and use durable retry where configured |
| Backplane disconnection | Apply degraded L1 recovery policy |
| RabbitMQ unavailable | Retain pending invalidation events in Outbox |
| Lock acquisition failure | Apply bounded waiting or documented fallback |
| Rate limiter unavailable | Apply endpoint-specific failure policy |

### 23.1. Database Protection

Falling back to PostgreSQL for every request during a Redis outage can overload the database.

Failure handling must consider:

- Bounded concurrency
- Request coalescing
- Request timeouts
- Load shedding where necessary
- Rate limiting
- Database capacity

Cache resilience must not create a cascading failure.

### 23.2. Retry Policy

- Retry only appropriate transient failures.
- Use bounded retry attempts.
- Apply exponential backoff and jitter where appropriate.
- Avoid retry storms.
- Avoid redundant retry layers.
- Preserve cancellation behavior.
- Do not swallow unexpected programming errors.

Reuse existing reliability conventions before introducing another resilience library.

---

## 24. Redis Memory and Persistence

Redis memory and persistence configuration must reflect the workload.

### 24.1. Workload Categories

Redis may hold:

- Disposable application cache entries
- Invalidation metadata
- Distributed lock keys
- Rate limiter state
- Coordination metadata

These categories have different failure and eviction characteristics.

### 24.2. Eviction

An eviction policy suitable for disposable cache entries may be unsafe for coordination metadata.

Premature eviction of lock keys may permit overlapping execution.

Eviction of rate limiter state may restore a client's request allowance unexpectedly.

Eviction of invalidation metadata may weaken freshness guarantees.

Redis logical key prefixes do not provide memory or eviction isolation.

### 24.3. Initial Development Policy

A shared Redis Cluster may be used initially for development and testing.

A conservative memory policy, explicit expiration, appropriate capacity limits, and monitoring should be considered.

If workload requirements conflict, separate caching and coordination workloads into independent Redis deployments.

Production eviction policy must be explicitly selected after evaluating all enabled workloads.

### 24.4. Persistence

Evaluate RDB and AOF according to recovery requirements.

Redis persistence must not be treated as a guarantee of strong consistency.

Redis remains a non-authoritative infrastructure dependency.

Application correctness must not require permanent retention of ordinary cached values.

---

## 25. Security

Redis must be treated as an internal infrastructure service.

### 25.1. Network Security

- Do not expose Redis directly to the public internet.
- Restrict access to authorized application components.
- Use private networks and firewall rules.
- Use TLS when required by the deployment environment.
- Configure cluster communication securely.

### 25.2. Authentication and Authorization

- Use Redis ACLs where supported by the deployment.
- Restrict application permissions to required commands and resources.
- Keep credentials outside source control.
- Follow existing secret management conventions.
- Separate development and production credentials.

### 25.3. Application Security

- Validate tenant and store identity.
- Prevent cross-tenant cache access.
- Prevent unbounded key creation from untrusted inputs.
- Avoid caching unnecessary sensitive information.
- Validate backplane and integration message contracts.
- Do not expose Redis internals through public endpoints.

### 25.4. Operational Commands

Do not use the following commands in normal application request paths:

- KEYS
- FLUSHALL
- FLUSHDB

Use targeted invalidation rather than keyspace-wide deletion.

Operational scanning and maintenance must be explicitly authorized, bounded, and cluster-aware.

---

## 26. Observability

Caching infrastructure must be observable at both application and Redis levels.

Reuse the existing Serilog infrastructure and introduce metrics through established .NET instrumentation mechanisms.

### 26.1. Application Metrics

| Area | Metrics |
| --- | --- |
| Caching | Hits, misses, operation duration |
| Cache factories | Execution count, duration, failures |
| Invalidation | Attempts, successes, failures |
| Backplane | Published and received messages, processing failures |
| Connectivity | Connection failures, recovery events, subscription state |
| Distributed locks | Acquisitions, contention, timeouts, hold duration |
| Rate limiting | Allowed requests, rejected requests, evaluation failures |
| Early refresh | Attempts, successes, failures, duration |
| Fallback | Database fallback count and duration |

L1 and L2 hit metrics should be distinguished only when supported by reliable instrumentation.

Do not fabricate cache-layer statistics from ambiguous signals.

### 26.2. Redis Metrics

Monitor relevant cluster and node metrics:

- Memory usage
- Connected clients
- Commands per second
- Evicted keys
- Expired keys
- Keyspace hits and misses
- Command latency
- Replication lag
- Cluster state
- Slot availability
- Failover events
- Connection failures

Redis keyspace hit ratios must not be confused with application-level cache hit ratios.

### 26.3. Structured Logging

Log meaningful operational events.

Useful properties may include:

- Module
- Operation
- Cache category
- Instance identity
- Message identity
- Duration
- Outcome
- Error category
- Correlation identity

Do not log credentials, cached business payloads, or unnecessary sensitive identifiers.

### 26.4. Metric Cardinality

Do not use unbounded values as metric labels.

Avoid:

- Product IDs
- User IDs
- Tenant IDs
- Store IDs
- Full cache keys
- Request IDs

Prefer bounded dimensions such as module, operation, cache category, and result.

### 26.5. Monitoring Stack

The target monitoring architecture includes:

- .NET application metrics
- OpenTelemetry instrumentation
- Redis Exporter
- Prometheus
- Grafana
- Existing Serilog logging infrastructure

Monitoring components must be introduced incrementally.

---

## 27. Health Checks

Provide appropriate health indicators for the caching infrastructure.

### 27.1. Liveness

Application liveness should indicate whether the application process is functioning.

A temporary Redis failure should not automatically trigger repeated application restarts.

### 27.2. Readiness and Dependency Health

Readiness must reflect whether the application can safely serve its configured workload.

Redis health evaluation should consider:

- Connectivity
- Representative operation success
- Cluster availability
- Backplane subscription state

If Redis is an optional optimization for a workload, its failure may represent a degraded dependency rather than complete application unavailability.

Security-sensitive or Redis-dependent workloads require an explicit readiness and failure policy.

Do not expose sensitive infrastructure details through public health endpoints.

---

## 28. Testing Strategy

Follow the existing MSTest and Testcontainers testing conventions.

### 28.1. Unit Tests

Cover:

- Cache key generation
- Tenant and store isolation
- Cache policy validation
- Query parameter normalization
- Invalidation mapping
- Backplane message validation
- Lock ownership rules
- Rate limiting calculations where applicable

### 28.2. Redis Integration Tests

Use real Redis infrastructure for Redis-specific behavior.

Cover:

- Cache population and retrieval
- Serialization
- Expiration
- Key-based invalidation
- Tag-based invalidation
- Lua script execution
- Atomic lock acquisition and release
- Concurrent rate limiter operations
- Connection failure handling
- Cluster-compatible multi-key operations
- Script recovery after failover

Single-node tests are not sufficient to establish Redis Cluster correctness.

### 28.3. Multi-Instance Tests

Run multiple independent API instances or isolated application service providers with separate L1 caches and shared Redis infrastructure.

Verify:

- Shared L2 cache behavior
- Independent L1 cache behavior
- Backplane invalidation
- Local request coalescing
- Distributed cache population coordination
- Subscriber disconnection
- Missed invalidation recovery
- Duplicate invalidation handling
- Concurrent cache population and invalidation
- Shared distributed rate limits

### 28.4. Event-Driven Integration Tests

Cover:

- Business state and Outbox atomicity
- Transaction rollback
- RabbitMQ delivery
- Redis invalidation
- Backplane propagation
- Duplicate event delivery
- Out-of-order invalidation events
- Consumer retry
- Redis unavailability
- Dead-letter handling
- Recovery after process failure

### 28.5. Tenant Isolation Tests

Tenant isolation tests are mandatory.

Verify that:

- Different tenants cannot retrieve each other's cached data.
- Equivalent resource identifiers in different stores remain isolated.
- Invalidation in one tenant does not affect unrelated tenants unintentionally.
- Authorization checks remain effective on cache hits.
- Slug changes do not expose incorrect storefront data.
- Store publication and suspension requirements remain enforced.

### 28.6. Performance Tests

Compare relevant uncached and cached read scenarios.

Measure:

- Response latency
- Throughput
- Database query count
- Cache hit ratio
- Cache factory execution count
- Redis resource consumption
- Behavior under concurrent requests

Performance claims must be based on recorded measurements.

Issue #42 owns the reproducible reliability experiments and k6 benchmarks. Results must distinguish development-environment observations from production guarantees.

---

## 29. Deployment Strategy

Caching infrastructure must integrate with the existing Docker-based development and production deployment.

### 29.1. Development

The development environment should support:

- Redis Cluster initialization
- Existing PostgreSQL databases
- Existing RabbitMQ infrastructure
- One API instance for normal development
- Multiple API instances for distributed behavior verification
- Optional monitoring services as the observability phase is implemented

Do not replace unrelated development infrastructure.

### 29.2. Production

Production configuration should include:

- Redis cluster endpoints
- Authentication
- Network isolation
- Resource limits
- Appropriate persistence and eviction policy
- Health checks
- Monitoring
- Recovery procedures

Update the production environment template when new configuration is introduced.

### 29.3. Existing Deployment Documents

Review and update relevant sections of:

- [Docker Production Guide](../DockerProductionGuide.md)
- [Production Deployment Runbook](../ProductionDeploymentRunbook.md)

Some deployment documentation predates the existing messaging infrastructure.

The current Compose files and source configuration must be inspected before making deployment changes.

Do not assume that historical documentation fully represents the deployed environment.

### 29.4. Rollback

The deployment must provide a practical way to disable or roll back application caching.

Disabling application caching must preserve authoritative business behavior.

Distributed rate limiting and other coordination features must have separate, explicitly documented rollback and failure policies.

Do not disable security-sensitive protections implicitly when disabling ordinary application caching.

---

## 30. Development Roadmap

The authoritative implementation sequence is the thirteen-phase roadmap for GitHub Issues #30–#42 in [ImplementationPlan.md](ImplementationPlan.md). That plan defines dependencies, tasks, and verification expectations; the issues remain authoritative for assigned scope and acceptance criteria.

Do not treat this architecture document as authorization to implement every phase at once.

---

## 31. Architectural Constraints

All implementations must follow these constraints:

- Respect existing module boundaries.
- Preserve Domain purity.
- Preserve tenant and store isolation.
- Keep PostgreSQL authoritative.
- Keep RabbitMQ as the durable integration-event transport.
- Reuse existing messaging and reliability infrastructure.
- Use HybridCache functionality before recreating it.
- Keep Redis operations asynchronous where appropriate.
- Respect cancellation and bounded timeouts.
- Avoid unnecessary abstractions.
- Avoid unrelated refactoring.
- Avoid speculative infrastructure.
- Do not weaken existing business consistency guarantees.
- Do not introduce dependencies without a concrete requirement.
- Do not claim reliability guarantees that have not been established.
- Do not expose production secrets.
- Do not deploy unverified infrastructure.

When an architectural conflict is discovered, report it before introducing a breaking change.

---

## 32. Architectural Decisions and Open Questions

### 32.1. Selected Direction

The following decisions define the current target architecture:

| Decision | Direction |
| --- | --- |
| Distributed cache | Redis Cluster |
| Application caching | HybridCache |
| Redis connectivity | StackExchange.Redis |
| Cache hierarchy | L1 and L2 |
| Cache pattern | Cache-aside |
| Initial cache candidates | Catalog and Store reads |
| Distributed invalidation | Redis Pub/Sub backplane |
| Durable invalidation | RabbitMQ and transactional Outbox |
| Distributed rate limiting | Token Bucket and Lua |
| Observability | .NET Metrics, OpenTelemetry, Redis Exporter, Prometheus, Grafana and Serilog |
| Source of truth | PostgreSQL |

### 32.2. Open Decisions

The following decisions require source inspection, implementation experiments, or production measurements:

- Exact cache abstraction signatures.
- Exact tenant/store identity mapping for each cached representation.
- Initial cached query and read service selection.
- Final L1 and L2 expiration policies.
- HybridCache local invalidation mechanism.
- Backplane disconnection recovery strategy.
- Concurrent cache population consistency strategy.
- Early refresh implementation.
- Distributed lock lease and renewal policies.
- Whether the experimental RedLock.net provider should be adopted in production.
- Whether caching and coordination workloads require separate Redis deployments.
- Redis memory and eviction configuration.
- Redis persistence requirements.
- Production cluster topology.
- Rate limiter endpoint policies and thresholds.
- Durable invalidation consumer ownership and processing boundary.
- Final event contracts.
- Operational alert thresholds.

These decisions must not be silently finalized by an implementation agent.

Record consequential decisions in this document or a dedicated architectural decision record when appropriate.

---

## 33. Definition of Done

A caching implementation task is complete only when:

- The requested scope has been implemented.
- Existing architecture boundaries remain intact.
- Tenant isolation requirements are satisfied.
- Relevant configuration is validated.
- Failure behavior is considered.
- Relevant tests have been added or updated.
- Relevant builds succeed.
- Relevant tests pass.
- Documentation reflects actual implemented behavior.
- Implementation assumptions are recorded.
- Known limitations are reported.
- Progress.md reflects the verified implementation state.

A task must not be marked complete solely because code was generated.

If verification cannot be performed, record the reason and mark the result as unverified.

---

## 34. Related Repository Documentation

Existing documentation remains applicable:

- [Repository README](../../README.md)
- [Repository Development Rules](../../AGENTS.md)
- [Catalog Development Rules](../../src/Modules/Catalog/AGENTS.md)
- [Notification Messaging Architecture](../NotificationMessagingArchitecture.md)
- [Commerce Messaging Rollout](../CommerceMessagingRollout.md)
- [Module Event Communication Assessment](../ModuleEventCommunicationAssessment.md)
- [Docker Production Guide](../DockerProductionGuide.md)
- [Production Deployment Runbook](../ProductionDeploymentRunbook.md)
- [Caching Implementation Plan](ImplementationPlan.md)
- [Caching Progress](Progress.md)

Historical design documents must be interpreted alongside the current implementation.

If documentation conflicts with current source behavior, report the discrepancy rather than silently assuming either is correct.

---

## 35. Technical References

- Microsoft — HybridCache in ASP.NET Core  
  https://learn.microsoft.com/en-us/aspnet/core/performance/caching/hybrid?view=aspnetcore-10.0

- Redis Cluster Specification  
  https://redis.io/docs/latest/operate/oss_and_stack/reference/cluster-spec/

- Redis Pub/Sub  
  https://redis.io/docs/latest/develop/pubsub/

- Redis Distributed Locks  
  https://redis.io/docs/latest/develop/clients/patterns/distributed-locks/

- Redis Rate Limiting  
  https://redis.io/docs/latest/develop/use-cases/rate-limiter/

- StackExchange.Redis Documentation  
  https://stackexchange.github.io/StackExchange.Redis/

- RabbitMQ Documentation  
  https://www.rabbitmq.com/docs/

---

This document is a living architectural specification.

Update it when verified implementation results or approved architectural decisions change the intended design.
