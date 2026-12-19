# Distributed Caching — Implementation Plan

## 1. Document Status

| Property | Value |
| --- | --- |
| Project | Modular SaaS E-Commerce |
| Initiative | Distributed Caching Infrastructure |
| Status | Planned |
| Total Phases | 13 |
| GitHub Issues | #30–#42 |
| Architecture | [Architecture.md](Architecture.md) |
| Implementation Progress | [Progress.md](Progress.md) |

This document defines the implementation order, dependencies, technical requirements, verification expectations, and completion criteria for the distributed caching initiative.

GitHub Issues remain the authoritative source of task scope and acceptance criteria.

This document complements those issues by providing architectural context and implementation guidance for developers and AI coding agents.

Do not interpret this document as authorization to implement all phases simultaneously.

---

## 2. Sources of Truth

The following resources serve different purposes:

| Resource | Responsibility |
| --- | --- |
| Root AGENTS.md | Repository-wide development rules |
| Module AGENTS.md | Module-specific development rules |
| Architecture.md | Approved architectural direction and technical constraints |
| ImplementationPlan.md | Implementation sequence, dependencies and guidance |
| GitHub Issues | Task scope, requirements and acceptance criteria |
| GitHub Projects | Task assignment and workflow status |
| Progress.md | Technical progress, verification results and session handover |
| Source code | Actual implemented behavior |

Historical documentation must be interpreted alongside the current implementation.

If an issue conflicts with an architectural constraint, report the conflict and request a decision before proceeding with the conflicting implementation.

Do not silently modify architecture, issue scope, or acceptance criteria.

---

## 3. Development Workflow

Each GitHub issue represents an independently reviewable development phase.

### 3.1. Before Implementation

Before starting an assigned issue:

1. Read the root `AGENTS.md`.
2. Read relevant module-specific `AGENTS.md` files.
3. Read `Architecture.md`.
4. Read the corresponding section of this document.
5. Read `Progress.md`.
6. Read the complete GitHub issue and its acceptance criteria.
7. Inspect existing source code and relevant tests.
8. Verify that required dependencies have been implemented.
9. Identify affected modules, projects, and configuration files.
10. Prepare a short implementation approach.

Report architectural conflicts, missing prerequisites, and consequential assumptions before implementation.

### 3.2. During Implementation

- Implement only the assigned issue.
- Preserve existing architectural boundaries.
- Reuse existing infrastructure and conventions.
- Keep changes focused and independently reviewable.
- Avoid unrelated refactoring.
- Add dependencies only when required.
- Introduce abstractions incrementally.
- Write tests alongside implementation.
- Respect tenant isolation, cancellation, timeout and failure-handling requirements.
- Do not implement future phases prematurely.

### 3.3. After Implementation

1. Build affected projects.
2. Execute relevant unit and integration tests.
3. Verify issue acceptance criteria.
4. Inspect changes for unrelated modifications.
5. Update relevant documentation.
6. Record implementation details and verification results in `Progress.md`.
7. Report remaining limitations and unverified behavior.
8. Prepare the changes for code review.

Do not automatically proceed to another issue.

Do not commit, push, merge, deploy, close issues, or modify GitHub Project status unless authorized.

---

## 4. Git Workflow

### 4.1. Project Statuses

| Status | Meaning |
| --- | --- |
| Backlog | Work is not yet ready for implementation |
| Ready | Requirements and dependencies are sufficiently defined |
| In Progress | Implementation is ongoing |
| In Review | Implementation is ready for review |
| Done | Acceptance criteria are satisfied and changes are approved |

An issue must not be considered Done merely because its code has been generated.

### 4.2. Branch Naming

Use descriptive issue-specific branches.

Proposed convention:

```text
feat/<issue-number>-<short-description>
fix/<issue-number>-<short-description>
docs/<issue-number>-<short-description>
test/<issue-number>-<short-description>
```

Examples:

```text
feat/30-redis-cluster-infrastructure
feat/31-shared-caching-infrastructure
feat/34-cache-backplane
feat/36-distributed-locking
test/42-caching-benchmarks
```

Follow repository conventions if a different branch policy has already been established.

### 4.3. Conventional Commits

Use Conventional Commits for commit messages.

```text
<type>(<scope>): <description>
```

Examples:

```text
feat(redis): configure six-node Redis Cluster
feat(cache): integrate HybridCache with Redis
feat(backplane): publish cache invalidation messages
fix(locking): prevent release by non-owning clients
test(cache): verify tenant isolation
docs(caching): document failover limitations
```

### 4.4. Pull Requests

Each pull request should:

- Reference the corresponding GitHub issue.
- Describe the implementation and its motivation.
- Identify architectural decisions.
- Describe configuration changes.
- Include verification results.
- Document known limitations.
- Remain within the assigned issue's scope.

---

## 5. Implementation Roadmap

| Phase | Issue | Focus | Required Dependencies |
| --- | --- | --- | --- |
| 01 | #30 | Redis Cluster Infrastructure | None |
| 02 | #31 | Shared Redis and Caching Infrastructure | #30 |
| 03 | #32 | Multi-Level Caching | #31 |
| 04 | #33 | Cluster Failover and Resharding | #30, #31, #32 |
| 05 | #34 | Distributed Cache Invalidation Backplane | #32 |
| 06 | #35 | Backplane Reliability and Consistency | #34 |
| 07 | #36 | Redis Cluster-Based Distributed Locking | #31 |
| 08 | #37 | RedLock.net Integration and Evaluation | #36 |
| 09 | #38 | Distributed Cache Stampede Protection | #32, #35, #36 |
| 10 | #39 | Event-Driven Cache Invalidation | #32, #35 |
| 11 | #40 | Distributed Rate Limiting | #31 |
| 12 | #41 | Observability | Implemented features from #30–#40 |
| 13 | #42 | Reliability Tests and Benchmarks | #30–#41 |

The default implementation order is sequential.

The dependencies above represent technical prerequisites rather than authorization to execute issues concurrently.

---

# Phase 01 — Redis Cluster Infrastructure

**GitHub Issue:** [#30 — Set up Redis Cluster infrastructure with Docker Compose](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/30)

**Dependencies:** None

## Objective

Establish a reproducible Redis Cluster environment that supports distributed caching, cluster-aware Redis operations, and future horizontal scaling.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P01-T01 | Configure six Redis nodes: three primaries and three replicas. |
| P01-T02 | Create Redis node configuration files. |
| P01-T03 | Implement automated and idempotent cluster initialization. |
| P01-T04 | Configure Docker networking and node discovery. |
| P01-T05 | Configure health checks and persistent volumes. |
| P01-T06 | Verify hash slot distribution. |
| P01-T07 | Validate StackExchange.Redis connectivity. |
| P01-T08 | Test hash tags and cross-slot restrictions. |

## Implementation Guidance

- Extend the existing Docker infrastructure without replacing unrelated services.
- Use explicitly selected Redis image versions.
- Keep cluster configuration reproducible.
- Ensure Redis Cluster announced endpoints are reachable by clients.
- Use a container-based .NET client on the shared Redis Compose network for the selected Issue #30 development topology. Host-based Redis access is not required for this topology.
- Evaluate the available network environment and implementation options before selecting advertised addresses or a Docker networking topology. Do not assume that an endpoint reachable inside Compose is reachable from a host-based client.
- Account for both Redis client ports and cluster bus ports in node-to-node and client connectivity checks.
- Persist node configuration where required.
- Preserve cluster node configuration and node identities across container restarts.
- Make initialization safe on repeated Compose startup and when a cluster is only partially initialized; do not recreate a healthy cluster or silently reset persistent state.
- Do not expose Redis publicly.
- Use Redis database index 0.

## Expected Deliverables

- Redis node configurations.
- Development Docker Compose integration.
- Cluster initialization mechanism.
- Connectivity verification.
- Cluster startup and inspection documentation.

## Acceptance Criteria

- Redis Cluster initializes without manual node configuration.
- Three primaries and three replicas are available.
- All 16,384 hash slots are assigned.
- Cluster state reports `ok`.
- Each primary has an associated replica.
- StackExchange.Redis can discover and communicate with the cluster.
- Same-slot operations execute successfully.
- Invalid cross-slot operations are demonstrated and documented.
- Cluster configuration survives container restarts.
- Advertised endpoints are accessible from the supported client execution environments.
- Clean initialization, repeated Docker Compose startup, and partially initialized cluster handling are verified without manual repair or unintended state reset.

## Verification

Inspect:

```bash
redis-cli CLUSTER INFO
redis-cli CLUSTER NODES
redis-cli CLUSTER SLOTS
```

Verify connectivity from a container-based .NET client attached to the Redis Compose network, including when the application and Redis use separate Compose projects. Inspect the advertised addresses returned by cluster topology commands, and verify the required Redis client and cluster bus ports are reachable for their intended peers.

Test a clean cluster initialization, repeated Docker Compose startup, and a container restart. Confirm that cluster node configuration and node identities persist, the cluster remains healthy, and initialization does not recreate existing nodes. Exercise a partially initialized cluster and record the safe recovery behavior without deleting persistent data.

## Out of Scope

- Application-level caching.
- Distributed locking.
- Comprehensive failover testing.
- Production deployment.

---

# Phase 02 — Shared Redis and Caching Infrastructure

**GitHub Issue:** [#31 — Implement shared Redis and caching infrastructure](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/31)

**Dependencies:** #30

## Objective

Introduce shared application-facing caching functionality without coupling business modules to Redis or HybridCache implementations.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P02-T01 | Establish shared caching infrastructure within BuildingBlocks. |
| P02-T02 | Configure singleton ConnectionMultiplexer registration and lifecycle management. |
| P02-T03 | Implement strongly typed Redis configuration. |
| P02-T04 | Integrate Redis Cluster with IDistributedCache. |
| P02-T05 | Configure HybridCache with Redis as its secondary cache. |
| P02-T06 | Define and implement ICacheService. |
| P02-T07 | Establish tenant-aware and module-aware cache key conventions. |
| P02-T08 | Configure expiration, timeouts and cancellation handling. |
| P02-T09 | Implement Redis health checks. |
| P02-T10 | Validate dependency injection and infrastructure registration. |

## Implementation Guidance

Use existing BuildingBlocks and dependency injection conventions.

Application-facing abstractions must not expose Redis-specific types.

Reuse the shared connection multiplexer for Redis-backed caching where supported by the selected provider.

Keep the cache abstraction minimal. Do not recreate all HybridCache APIs.

Inspect and verify actual TenantId, commerce StoreId and Store aggregate identity semantics before finalizing cache key conventions. Carry this identity verification into Issue #32 for each cached representation.

Use configuration validation and existing secret management practices.

Define dependency health separately from application process liveness.

## Expected Deliverables

- Shared Redis configuration and registration.
- Connection lifecycle management.
- HybridCache integration.
- Application-facing cache abstraction.
- Cache key conventions.
- Health checks.
- Infrastructure registration tests.

## Acceptance Criteria

- Modules can access caching through a shared abstraction.
- Domain projects remain independent of caching frameworks.
- Redis connections are reused.
- HybridCache uses Redis Cluster as L2 storage.
- Configuration can be changed without modifying source code.
- Cache keys support tenant and module isolation.
- Redis connectivity and health can be evaluated.
- Infrastructure supports multiple API instances.

## Out of Scope

- Business-specific cache implementations.
- Backplane.
- Distributed locking.
- Distributed rate limiting.

---

# Phase 03 — Multi-Level Caching

**GitHub Issue:** [#32 — Implement multi-level caching with HybridCache and Redis](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/32)

**Dependencies:** #31

## Objective

Introduce practical L1 and L2 caching for selected Catalog and Store read operations.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P03-T01 | Implement caching for Catalog product details. |
| P03-T02 | Implement caching for category lists. |
| P03-T03 | Implement caching for approved store information. |
| P03-T04 | Configure independent L1 and L2 expiration policies. |
| P03-T05 | Apply Cache-Aside through the shared cache abstraction. |
| P03-T06 | Establish module-specific cache key and tag conventions. |
| P03-T07 | Implement post-commit invalidation for relevant write operations. |
| P03-T08 | Implement bounded TTL jitter. |
| P03-T09 | Deferred by decision on 2026-12-13. Short-lived negative caching remains unimplemented. |
| P03-T10 | Validate cache hit, miss and expiration behavior. |
| P03-T11 | Verify tenant and module isolation. |

## Implementation Guidance

Inspect existing Query Handlers and Infrastructure Read Services before selecting integration points.

Cache read representations rather than mutable aggregates or EF Core tracked entities.

Resolve and verify the existing storefront publication and suspension checks before caching any affected storefront response. Treat this as an existing correctness and security prerequisite, not as a caching implementation task.

Until cross-instance invalidation and missed-notification recovery are verified in Issue #35, restrict initial application caching to single-instance usage or an explicitly documented stale-data policy appropriate to each cached response. Do not infer multi-instance consistency from shared L2 storage alone.

Inspect cached projections for dependencies on Pricing, Inventory, Subscription or other modules.

Authoritative checkout pricing, inventory reservations, authorization and entitlement checks must remain unaffected.

Negative caching must be limited to explicitly approved not-found results. Do not cache authorization failures, infrastructure errors or timeouts.

Invalidation must occur after successful database commit.

Document the dependency mapping between writes and cached representations.

## Expected Deliverables

- Selected Catalog and Store cache integrations.
- Cache policies and key conventions.
- Key-based and tag-based invalidation.
- TTL jitter.
- Cache behavior integration tests.
- Initial performance baseline.

## Acceptance Criteria

- Warm reads can be served from L1.
- L1 misses can retrieve valid data from L2.
- Complete cache misses invoke authoritative reads.
- L1 and L2 expiration policies are independently configurable.
- Cached and uncached results are equivalent under normal conditions.
- Relevant writes invalidate affected cache entries.
- Failed transactions do not trigger committed invalidation.
- Tenant isolation is verified.
- Relevant integration tests pass.

## Out of Scope

- Negative caching for Phase 03. The original GitHub acceptance criterion remains unmet. See section 9.2.
- Cross-instance L1 synchronization.
- Durable event-driven invalidation.
- Distributed stampede protection.

---

# Phase 04 — Redis Cluster Failover and Resharding

**GitHub Issue:** [#33 — Validate Redis Cluster failover and resharding behavior](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/33)

**Dependencies:** #30, #31, #32

## Objective

Evaluate Redis Cluster availability, topology changes, and application recovery behavior.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P04-T01 | Simulate primary node failure. |
| P04-T02 | Validate automatic replica promotion. |
| P04-T03 | Observe replication lag and potential data loss. |
| P04-T04 | Measure failover and application recovery duration. |
| P04-T05 | Add a new primary node. |
| P04-T06 | Add a corresponding replica. |
| P04-T07 | Perform hash slot resharding and rebalancing. |
| P04-T08 | Observe MOVED and ASK redirections. |
| P04-T09 | Validate client topology discovery and connection recovery. |
| P04-T10 | Simulate network partitions and loss of primary quorum. |
| P04-T11 | Evaluate application behavior during Redis unavailability. |
| P04-T12 | Document reproducible failure scenarios and results. |

## Implementation Guidance

Perform all failure experiments in isolated development infrastructure.

Do not run destructive cluster operations against production.

Evaluate the effects of asynchronous replication.

Measure actual behavior rather than assuming that failover guarantees zero downtime or zero data loss.

Record whether application recovery requires intervention or restart.

Restore the reference cluster topology after experiments.

## Expected Deliverables

- Reproducible failure injection procedures.
- Failover and recovery measurements.
- Resharding verification.
- Network partition observations.
- Documented consistency and availability limitations.

## Acceptance Criteria

- Replica promotion is verified when failover requirements are satisfied.
- Application connectivity recovers after successful failover.
- Hash slot coverage remains valid after successful topology changes.
- New primary and replica nodes can be added.
- Hash slots can migrate while application traffic continues.
- StackExchange.Redis handles topology changes.
- Redis unavailability produces controlled application behavior.
- Replication lag and potential write-loss behavior are evaluated.
- Experiments and measurements are documented.

## Out of Scope

- Distributed lock failover safety.
- Comprehensive system-wide performance benchmarks.

---

# Phase 05 — Distributed Cache Invalidation Backplane

**GitHub Issue:** [#34 — Implement distributed cache invalidation using Redis Pub/Sub](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/34)

**Dependencies:** #32

## Objective

Introduce cross-instance invalidation notification infrastructure using Redis Pub/Sub.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P05-T01 | Configure at least three independent application instances. |
| P05-T02 | Configure a development load balancer. |
| P05-T03 | Reproduce the cross-instance L1 invalidation problem. |
| P05-T04 | Define ICacheBackplane. |
| P05-T05 | Implement Redis Pub/Sub publishing. |
| P05-T06 | Define a versioned invalidation message contract. |
| P05-T07 | Introduce unique application instance identifiers. |
| P05-T08 | Establish environment-aware channel naming conventions. |
| P05-T09 | Integrate backplane publishing with shared cache invalidation. |
| P05-T10 | Evaluate HybridCache-compatible local invalidation strategies. |
| P05-T11 | Validate notification delivery across instances. |

## Implementation Guidance

The three API instances must maintain independent L1 caches while sharing Redis L2.

Ensure multi-instance testing does not accidentally introduce unrelated migration, seed or background worker conflicts.

Backplane messages should contain invalidation metadata rather than cached business payloads.

Use versioned contracts and scoped cache keys or tags.

Avoid recursive publication.

Validate the actual HybridCache APIs available in the selected package version.

Do not assume that a public local-only invalidation method exists.

## Expected Deliverables

- Multi-instance development environment.
- Load balancer configuration.
- Shared backplane abstraction.
- Redis Pub/Sub publisher.
- Invalidation message contract.
- Cross-instance delivery verification.

## Acceptance Criteria

- At least three API instances can run simultaneously.
- The original cross-instance stale L1 problem is reproduced.
- Cache invalidation publishes notifications.
- Other application instances receive notifications.
- Messages identify affected cache entries and their origin.
- Modules remain independent of Redis Pub/Sub.
- A viable local invalidation strategy is identified and tested.

## Out of Scope

- Complete production-oriented subscriber recovery.
- Durable message delivery.
- Full concurrent invalidation consistency handling.

---

# Phase 06 — Backplane Reliability and Consistency

**GitHub Issue:** [#35 — Improve cache backplane reliability and consistency](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/35)

**Dependencies:** #34

## Objective

Make distributed cache invalidation resilient to connection failures, missed notifications and concurrent cache operations.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P06-T01 | Implement subscription management using BackgroundService. |
| P06-T02 | Implement cross-instance local cache invalidation. |
| P06-T03 | Manage subscriber startup, shutdown and cancellation. |
| P06-T04 | Validate reconnection and subscription recovery. |
| P06-T05 | Prevent recursive invalidation notifications. |
| P06-T06 | Handle duplicate and out-of-order notifications. |
| P06-T07 | Define recovery behavior for missed notifications. |
| P06-T08 | Establish TTL-based consistency safeguards. |
| P06-T09 | Evaluate and implement an appropriate version-based strategy. |
| P06-T10 | Handle concurrent reads, writes and invalidations. |
| P06-T11 | Implement structured logging. |
| P06-T12 | Verify consistency across multiple application instances. |

## Implementation Guidance

Redis Pub/Sub is not a durable event transport.

A disconnected subscriber can miss invalidation notifications permanently.

The recovery strategy must explicitly address previously populated L1 entries.

Evaluate local invalidation, temporary L1 bypass, generation-based keys and expiration-based recovery.

Do not introduce multiple competing consistency mechanisms without justification.

Version-based invalidation must address the stale factory completion race, not merely change key names.

Prevent delayed backplane notifications from unnecessarily deleting fresh L2 entries.

Do not claim that Redis Pub/Sub provides exactly-once delivery or strong consistency.

## Expected Deliverables

- Lifecycle-managed backplane subscriber.
- Local invalidation mechanism.
- Subscription recovery strategy.
- Version or generation-based safeguards where justified.
- Structured failure logging.
- Multi-instance consistency tests.

## Acceptance Criteria

- Receiving instances invalidate affected L1 entries.
- Remote invalidation does not unnecessarily remove fresh L2 data.
- Duplicate notifications are handled safely.
- Recursive notifications cannot create publication loops.
- Subscriptions recover after connection failure.
- Missed messages are mitigated through documented recovery policies.
- Concurrent stale population scenarios are tested.
- Out-of-order notifications do not overwrite newer values.
- Backplane failure does not crash the application.
- Remaining consistency limitations are documented.

## Out of Scope

- RabbitMQ-based durable invalidation.
- Distributed locking.
- Comprehensive monitoring dashboards.

---

# Phase 07 — Redis Cluster-Based Distributed Locking

**GitHub Issue:** [#36 — Implement Redis Cluster-based distributed locking](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/36)

**Dependencies:** #31

## Objective

Introduce reusable lease-based distributed locking for appropriate coordination workloads.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P07-T01 | Define IDistributedLockService. |
| P07-T02 | Define IDistributedLockHandle. |
| P07-T03 | Implement atomic acquisition using SET NX PX. |
| P07-T04 | Generate unique ownership tokens. |
| P07-T05 | Implement atomic ownership-aware release using Lua. |
| P07-T06 | Implement ownership-aware lease renewal using Lua. |
| P07-T07 | Configure lease duration and acquisition timeout. |
| P07-T08 | Implement bounded retry with exponential backoff and jitter. |
| P07-T09 | Support cancellation and asynchronous disposal. |
| P07-T10 | Establish tenant-aware and module-aware lock keys. |
| P07-T11 | Verify Redis Cluster compatibility. |
| P07-T12 | Test concurrent acquisition across instances. |
| P07-T13 | Simulate expiration, process crashes and primary failover. |
| P07-T14 | Document distributed locking safety limitations. |

## Implementation Guidance

Use a unique ownership token for every acquisition attempt.

Lock release and renewal must atomically compare the stored ownership token.

A client must not release or renew a lock acquired by another client.

Handle uncertain acquisition results caused by network timeouts.

Bound retries and total acquisition duration.

The lock handle must expose or otherwise communicate detected ownership loss.

Lease expiration and primary failover can permit overlapping execution.

Do not use this implementation as a strict correctness guarantee for payments, stock reservations or other critical business operations.

Preserve existing PostgreSQL advisory locks.

## Expected Deliverables

- Shared distributed lock abstractions.
- Redis-backed lock implementation.
- Acquisition, release and renewal mechanisms.
- Configurable retry and timeout policies.
- Concurrency and failure integration tests.
- Documented safety limitations.

## Acceptance Criteria

- Concurrent clients cannot acquire the same unexpired lock under normal operation.
- Acquisition and lease expiration are atomic.
- Non-owning clients cannot release or renew locks.
- Abandoned locks expire.
- Cancellation and acquisition timeout are supported.
- Ownership loss is detectable.
- Redis Cluster execution is verified.
- Failover-induced lock-loss risk is evaluated.
- Relevant integration tests pass.

## Out of Scope

- Redlock implementation.
- Distributed cache population coordination.
- Replacement of business-level concurrency controls.

---

# Phase 08 — RedLock.net Integration and Evaluation

**GitHub Issue:** [#37 — Integrate and evaluate RedLock.net for quorum-based distributed locking](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/37)

**Dependencies:** #36

## Objective

Integrate [RedLock.net](https://github.com/samcook/RedLock.net) as an experimental Infrastructure provider and compare its behavior under failure with the Redis Cluster provider from #36. Delegate the Redlock algorithm to the library.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P08-T01 | Check maintenance, target framework and StackExchange.Redis compatibility. Record the selected package version and review its renewal and release scripts. |
| P08-T02 | Configure five independent Redis instances in an isolated development Compose profile outside the caching cluster. Document startup and teardown. |
| P08-T03 | Design how callers select providers and observe ownership loss. Resolve automatic versus manual renewal before changing any public contract. |
| P08-T04 | Register the adapter through DI with validated options, reusable connections and factory disposal. Preserve tenant and store key isolation. |
| P08-T05 | Map acquisition timeouts, cancellation and retry settings. Document jitter, in-flight commands and any limits on cancellation. |
| P08-T06 | Verify parallel acquisition, token ownership, majority calculation, elapsed time and drift allowance against the selected version. |
| P08-T07 | Test contention, partial failures, failed acquisition cleanup, delayed responses and ownership-aware release with real Redis. |
| P08-T08 | Exercise automatic renewal across lease periods, quorum loss and recovery. Check whether extension can recreate expired keys. |
| P08-T09 | Evaluate network partitions, process pauses, restarts and the limits of failure detection. Distinguish tested outcomes from analysis. |
| P08-T10 | Compare both providers and document resource-enforced fencing, database concurrency controls and remaining risks. |

## Implementation Guidance

Follow [Architecture section 19.4](Architecture.md#194-redlocknet). Use the selected version's source and real Redis tests to evaluate library behavior. Report any unmet requirement before relaxing the shared contract.

## Expected Deliverables

- Isolated Compose profile, provider adapter and configuration examples.
- Integration tests and a comparison with Redis Cluster locking that includes failure scenarios and operational limitations.

## Acceptance Criteria

- Configuration selects either provider behind an application-facing abstraction. Library types stay in Infrastructure. Existing Cluster behavior and tests are preserved.
- Integration tests demonstrate acquisition with two unavailable participants when timing permits, failure with three unavailable, and contention between independent clients. Success requires at least three grants and positive remaining validity.
- Tests verify cleanup after failed acquisition and that stale clients cannot release or extend another owner's key. Document cleanup limits for unreachable participants and delayed commands.
- Tests cover successful automatic extension and renewal failure. Callers can detect observed ownership loss and stop relying on the handle. A later extension cannot clear a reported loss.
- The adapter never reports an unperformed manual renewal as successful. Document any undetectable lease gaps and key recreation behavior.
- Repeatable tests cover tenant isolation, timeout, cancellation and disposal. Record commands, results, configuration and failure assumptions for the selected version.

## Out of Scope

- A custom Redlock algorithm or a fork of the library.
- Production adoption or replacement of authoritative business concurrency controls.
- Claims of consensus, uninterrupted ownership or strict mutual exclusion.

---

# Phase 09 — Distributed Cache Stampede Protection

**GitHub Issue:** [#38 — Implement distributed cache stampede protection](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/38)

**Dependencies:** #32, #35, #36

## Objective

Reduce redundant authoritative data loads caused by concurrent cache misses across independent API instances.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P09-T01 | Verify HybridCache's built-in local stampede protection. |
| P09-T02 | Reproduce distributed cache stampede. |
| P09-T03 | Integrate the existing distributed locking abstraction. |
| P09-T04 | Implement cache-key-specific coordination. |
| P09-T05 | Recheck shared cache after acquiring the lock. |
| P09-T06 | Maintain lock ownership until cache population completes. |
| P09-T07 | Configure acquisition timeouts. |
| P09-T08 | Implement controlled waiting, retry and fallback. |
| P09-T09 | Support cancellation and exception handling. |
| P09-T10 | Handle expiration and ownership loss during population. |
| P09-T11 | Verify tenant and module isolation. |
| P09-T12 | Test concurrent misses across application instances. |
| P09-T13 | Measure database query reduction. |
| P09-T14 | Document performance overhead and consistency limitations. |

## Implementation Guidance

Reuse HybridCache's local request coalescing.

Do not introduce redundant local synchronization.

Distributed coordination should be configurable and applied to appropriate cache workloads.

After acquiring the lock, recheck shared cache without accepting an obsolete local entry.

The lock must protect the complete cache population operation, including the relevant cache write.

Do not assume that releasing a lock when the HybridCache factory returns also protects HybridCache's subsequent L2 write.

Inspect and validate the selected library's actual population lifecycle.

Handle concurrent invalidation and expired lock ownership.

Do not serialize operations for unrelated cache keys.

RedLock.net integration may be evaluated using Phase 08 results but is not a mandatory dependency for the basic implementation.

## Expected Deliverables

- Distributed cache population coordination.
- Cache-specific lock key conventions.
- Shared cache double-check mechanism.
- Bounded fallback behavior.
- Multi-instance concurrency tests.
- Before-and-after database query measurements.

## Acceptance Criteria

- Existing local request coalescing remains functional.
- Concurrent distributed misses are coordinated.
- Under normal operating conditions, requests for the same missing entry share a single coordinated authoritative load.
- Shared L2 is rechecked after lock acquisition.
- Lock ownership covers the required cache population boundary.
- Failures and cancellations do not leave indefinitely held locks.
- Different keys can be processed concurrently.
- Query reduction is demonstrated through measurements.
- Ownership loss and concurrent invalidation are tested.
- Remaining limitations are documented.

## Additional Design Item — Early Refresh

Early refresh is included in the target architecture but does not currently have an explicit task in GitHub Issue #38.

Evaluate:

- Refresh threshold versus hard expiration.
- Coordinated background refresh.
- Bounded concurrency.
- Refresh failure behavior.
- Concurrent invalidation.
- Maximum permitted staleness.

Implementation requires an approved issue scope extension or a separate issue.

Do not silently include early refresh in Phase 09.

---

# Phase 10 — Event-Driven Cache Invalidation

**GitHub Issue:** [#39 — Implement event-driven cache invalidation using RabbitMQ and Outbox](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/39)

**Dependencies:** #32, #35

## Objective

Introduce durable invalidation intent using the existing transactional messaging architecture.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P10-T01 | Identify business events requiring cache invalidation. |
| P10-T02 | Define or reuse relevant integration contracts. |
| P10-T03 | Persist business changes and Outbox records atomically. |
| P10-T04 | Reuse the existing Outbox publishing infrastructure. |
| P10-T05 | Implement cache invalidation consumers. |
| P10-T06 | Implement idempotent handling using Inbox where appropriate. |
| P10-T07 | Map events to affected keys and tags. |
| P10-T08 | Integrate L2 invalidation with the Redis backplane. |
| P10-T09 | Establish acknowledgement and durable processing boundaries. |
| P10-T10 | Reuse retry and dead-letter mechanisms. |
| P10-T11 | Handle duplicate, delayed and out-of-order events. |
| P10-T12 | Test distributed invalidation across instances. |
| P10-T13 | Test concurrent population and invalidation races. |
| P10-T14 | Document consistency guarantees and limitations. |

## Implementation Guidance

Read:

- `docs/NotificationMessagingArchitecture.md`
- `docs/CommerceMessagingRollout.md`
- `docs/ModuleEventCommunicationAssessment.md`

Inspect the current shared Outbox, Inbox and RabbitMQ infrastructure.

Reuse existing PostgreSQL claim stores, workers, publisher identities and failure-routing conventions.

Do not create a second general-purpose Outbox engine.

Catalog and Store may require new producer registrations, event mappings and additive database migrations.

Business state and corresponding Outbox records must commit in the same local transaction.

Choose an explicit consumer acknowledgement model:

### Direct processing

- Receive and validate the message.
- Execute required cache invalidation.
- Publish the backplane notification.
- Acknowledge after successful processing.
- Apply broker retry and dead-letter handling on failure.

### Durable Inbox processing

- Receive and validate the message.
- Persist it in the Inbox.
- Commit before acknowledging RabbitMQ.
- Process invalidation through the Inbox worker.
- Mark the Inbox entry processed only after successful invalidation.
- Apply durable retry or terminal failure handling.

Do not combine these models accidentally.

Redis operations and PostgreSQL Inbox transitions cannot commit atomically together.

Repeated invalidation must be safe.

Durable RabbitMQ delivery does not make the subsequent Redis Pub/Sub notification durable.

## Expected Deliverables

- Module-owned integration events.
- Outbox integration where required.
- Cache invalidation consumer and handlers.
- Event-to-cache dependency mapping.
- Retry and recovery behavior.
- Multi-instance integration tests.

## Acceptance Criteria

- Business changes and Outbox records commit atomically.
- Rolled-back transactions do not produce committed events.
- Events use existing reliable publishing infrastructure.
- Relevant events invalidate affected cache representations.
- Backplane notifications propagate distributed invalidation.
- Duplicate and delayed messages are handled safely.
- Failed processing is retried through the selected durable mechanism.
- Terminal failures remain observable through the relevant DLQ or failed Inbox state.
- Modules do not directly manipulate unrelated module caches.
- Integration tests verify recovery and cross-instance consistency.
- Eventual consistency limitations are documented.

## Out of Scope

- Redesigning unrelated business workflows.
- Replacing existing synchronous authoritative reads.
- Introducing a new messaging platform.

---

# Phase 11 — Distributed Rate Limiting

**GitHub Issue:** [#40 — Implement distributed rate limiting using Redis and Lua](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/40)

**Dependencies:** #31

## Objective

Implement shared, configurable rate limiting across horizontally scaled API instances.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P11-T01 | Define IRateLimiter. |
| P11-T02 | Implement the Token Bucket algorithm. |
| P11-T03 | Implement atomic refill and consumption using Lua. |
| P11-T04 | Use Redis server time for refill calculations. |
| P11-T05 | Implement inactive bucket expiration. |
| P11-T06 | Introduce strongly typed rate limiting configuration. |
| P11-T07 | Support configurable capacity and refill rates. |
| P11-T08 | Establish tenant, user and endpoint-aware keys. |
| P11-T09 | Integrate with the ASP.NET Core request pipeline. |
| P11-T10 | Return HTTP 429 and Retry-After when limits are exceeded. |
| P11-T11 | Verify Redis Cluster compatibility. |
| P11-T12 | Implement configurable failure policies. |
| P11-T13 | Test concurrent requests across multiple instances. |
| P11-T14 | Test refill, expiration, bursts and Redis failure. |
| P11-T15 | Document performance and reliability trade-offs. |

## Implementation Guidance

Token refill and consumption must execute atomically.

Use cluster-compatible Lua operations with explicit key arguments.

Handle script cache misses and failover.

Use a consistent server-side time source and handle backward clock movement defensively.

Expire inactive buckets to prevent uncontrolled memory usage.

Derive rate limiting identity from validated authentication, tenant context or trusted proxy information.

Do not blindly retry uncertain token consumption.

Distinguish actual rate-limit rejection from Redis infrastructure failure.

Failure behavior must be explicitly configurable per policy.

A fail-closed dependency failure should not automatically be described as a genuine HTTP 429 rate-limit decision.

Distributed rate limiting must not replace strict subscription quota enforcement.

## Expected Deliverables

- Rate limiting abstraction.
- Lua Token Bucket implementation.
- Typed configuration and policy definitions.
- ASP.NET Core pipeline integration.
- HTTP response handling.
- Multi-instance concurrency tests.
- Documented failure policies.

## Acceptance Criteria

- Multiple API instances share rate limiting state.
- Refill and consumption are atomic.
- Concurrent requests do not exceed available tokens under normal operation.
- Capacity and refill rates are configurable.
- Tenant, user and endpoint isolation are supported.
- Inactive buckets expire.
- Actual limit violations return HTTP 429.
- Retry-After reflects the estimated waiting duration.
- Redis Cluster compatibility is verified.
- Infrastructure failures follow configured policies.
- Failover-related inconsistencies are evaluated.
- Integration tests pass.

## Out of Scope

- Alternative rate limiting algorithms.
- API gateway migration.
- Strict global enforcement under every infrastructure failure scenario.

---

# Phase 12 — Observability

**GitHub Issue:** [#41 — Add caching and Redis Cluster observability](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/41)

**Dependencies:** Implemented functionality from #30–#40

## Objective

Provide operational visibility into application caching, Redis Cluster health, distributed coordination and invalidation behavior.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P12-T01 | Integrate OpenTelemetry into the application. |
| P12-T02 | Collect verifiable L1 and L2 hit and miss metrics. |
| P12-T03 | Measure cache operation duration and error rates. |
| P12-T04 | Collect cache factory and stampede protection metrics. |
| P12-T05 | Monitor Redis latency, timeouts and connection failures. |
| P12-T06 | Collect distributed lock acquisition, contention and renewal metrics. |
| P12-T07 | Collect Redlock quorum and failure metrics. |
| P12-T08 | Collect backplane publication, reception and failure metrics. |
| P12-T09 | Monitor rate limiting decisions and failures. |
| P12-T10 | Collect event-driven invalidation metrics. |
| P12-T11 | Integrate Redis Exporter. |
| P12-T12 | Monitor Redis memory, eviction and replication lag. |
| P12-T13 | Monitor cluster state, slot coverage and availability. |
| P12-T14 | Configure Prometheus metric collection. |
| P12-T15 | Create Grafana dashboards. |
| P12-T16 | Define basic infrastructure alerting rules. |
| P12-T17 | Verify monitoring across application instances. |
| P12-T18 | Document metric definitions and limitations. |

## Implementation Guidance

Reuse existing Serilog infrastructure.

Prefer standard .NET metrics and available library instrumentation before adding custom metrics.

Use counters, histograms and gauges according to metric semantics.

Avoid duplicate instrumentation.

Validate whether the selected HybridCache version exposes reliable layer-specific metrics.

Do not fabricate L1 and L2 metrics from ambiguous cache signals.

Use bounded labels such as module, operation, category and result.

Do not use tenant IDs, user IDs, product IDs, full cache keys or request IDs as metric labels.

Monitoring must not expose credentials or cached business payloads.

Expose metrics through appropriately restricted endpoints.

## Monitoring Architecture

```mermaid
flowchart LR
    A[API Instance A] --> P[Prometheus]
    B[API Instance B] --> P
    C[API Instance C] --> P

    R[Redis Cluster] --> E[Redis Exporter]
    E --> P

    P --> G[Grafana]
    P --> ALERT[Alerting Rules]
```

## Expected Deliverables

- OpenTelemetry metrics integration.
- Application-level cache instrumentation.
- Redis Exporter configuration.
- Prometheus configuration.
- Version-controlled Grafana dashboards.
- Basic alert definitions.
- Metric documentation.

## Acceptance Criteria

- Prometheus collects application metrics.
- Cache-layer behavior is distinguishable using verified instrumentation.
- Cache latency and failure rates are observable.
- Distributed lock and Redlock behavior are observable.
- Backplane connectivity and processing failures are observable.
- Rate limit decisions are distinguishable from dependency failures.
- Redis Cluster health and replication metrics are visible.
- Dashboards support individual and aggregated instance views.
- Configured alerts respond to relevant failures.
- Metrics avoid sensitive information and unbounded cardinality.
- Monitoring limitations are documented.

## Out of Scope

- Full distributed tracing across every business workflow.
- Centralized log aggregation redesign.
- Production-grade alert management infrastructure.

---

# Phase 13 — Reliability Tests and Benchmarks

**GitHub Issue:** [#42 — Perform distributed caching reliability tests and benchmarks](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/42)

**Dependencies:** #30–#41

## Objective

Evaluate actual caching performance, distributed behavior, infrastructure failure recovery and remaining limitations through reproducible experiments.

## Implementation Tasks

| ID | Task |
| --- | --- |
| P13-T01 | Establish a reproducible k6 environment. |
| P13-T02 | Define representative workloads and performance baselines. |
| P13-T03 | Compare cached and uncached application performance. |
| P13-T04 | Compare L1 and L2 access latency. |
| P13-T05 | Compare single-instance and multi-instance performance. |
| P13-T06 | Measure database query reduction from stampede protection. |
| P13-T07 | Test Redis primary failure and failover under load. |
| P13-T08 | Test Redis unavailability and application recovery. |
| P13-T09 | Evaluate resharding under concurrent workloads. |
| P13-T10 | Simulate backplane message loss and recovery. |
| P13-T11 | Test concurrent population and invalidation races. |
| P13-T12 | Test lock expiration, ownership loss and process crashes. |
| P13-T13 | Test Redlock partial failures and quorum loss. |
| P13-T14 | Verify rate limiting under concurrent traffic. |
| P13-T15 | Test delayed and duplicate integration event delivery. |
| P13-T16 | Collect and analyze application and infrastructure metrics. |
| P13-T17 | Document benchmarks, decisions and remaining limitations. |
| P13-T18 | Update README architecture diagrams and testing instructions. |

## Implementation Guidance

Use isolated development infrastructure and synthetic test data.

Do not execute load or failure tests against production.

Use consistent datasets, request patterns, hardware resources and measurement durations when comparing scenarios.

Record application and infrastructure configuration.

Distinguish cold-cache and warm-cache workloads.

Do not claim performance improvements without measurements.

Do not interpret a local six-container Redis Cluster as evidence of host-level high availability.

Restore infrastructure to a known healthy state after experiments.

## Benchmark Scenarios

| Scenario | Evaluation |
| --- | --- |
| Uncached reads | Baseline database and application performance |
| Cold cache | Initial population cost |
| Warm L1 | In-process cache performance |
| Warm L2 | Distributed cache performance |
| Concurrent cache misses | Stampede protection |
| Single API instance | Baseline application throughput |
| Multiple API instances | Horizontal scaling behavior |
| Redis primary failure | Failover and recovery |
| Redis unavailable | Graceful degradation |
| Resharding | Topology changes during traffic |
| Backplane disconnection | Missed invalidation recovery |
| Distributed lock expiry | Ownership loss behavior |
| Redlock quorum loss | Experimental locking limitations |
| Rate limiting | Shared enforcement under concurrency |
| Duplicate integration events | Invalidation idempotency |

## Required Measurements

- Requests per second.
- Total requests.
- Error rate.
- p50 latency.
- p95 latency.
- p99 latency.
- Database query count.
- Cache hit and miss ratios.
- Cache factory execution count.
- Redis memory consumption.
- Lock acquisition duration.
- Lock contention.
- Failover duration.
- Application recovery duration.
- Rate limiting decisions.
- CPU and memory usage where available.

## Expected Deliverables

- Version-controlled k6 scenarios.
- Reproducible benchmark procedures.
- Recorded benchmark results.
- Failure injection procedures.
- Reliability evaluation report.
- Updated architecture documentation.
- Updated README.

## Acceptance Criteria

- Experiments can be reproduced from documented instructions.
- Cached and uncached workloads are compared fairly.
- Latency, throughput, errors and database queries are recorded.
- L1 and L2 performance is evaluated.
- Stampede protection demonstrates measurable query reduction or its lack of benefit is explained.
- Redis failover and application recovery are evaluated.
- Cross-instance consistency is verified.
- Distributed lock and Redlock failure scenarios are evaluated.
- Distributed rate limiting is tested under concurrency.
- Graceful degradation is evaluated.
- Remaining limitations are explicitly documented.
- README describes verified capabilities rather than unimplemented plans.

---

## 6. Implementation Dependency Diagram

```mermaid
flowchart TD
    P30["#30 Redis Cluster"]
    P31["#31 Shared Infrastructure"]
    P32["#32 Multi-Level Caching"]
    P33["#33 Failover and Resharding"]
    P34["#34 Backplane"]
    P35["#35 Backplane Reliability"]
    P36["#36 Distributed Locking"]
    P37["#37 RedLock.net"]
    P38["#38 Stampede Protection"]
    P39["#39 Event-Driven Invalidation"]
    P40["#40 Rate Limiting"]
    P41["#41 Observability"]
    P42["#42 Reliability and Benchmarks"]

    P30 --> P31
    P31 --> P32
    P32 --> P33
    P32 --> P34
    P34 --> P35
    P31 --> P36
    P36 --> P37
    P36 --> P38
    P32 --> P38
    P35 --> P38
    P35 --> P39
    P31 --> P40

    P33 --> P41
    P37 --> P41
    P38 --> P41
    P39 --> P41
    P40 --> P41

    P41 --> P42
```

---

## 7. Testing Requirements

Testing is part of every implementation phase.

Phase 13 is intended for comprehensive system-level evaluation rather than postponing all testing until the end.

### 7.1. Unit Tests

Use existing MSTest and mocking conventions.

Cover deterministic behavior such as:

- Cache key generation.
- Identity normalization.
- Configuration validation.
- Invalidation dependency mapping.
- Backplane contract validation.
- Lock policy validation.
- Retry calculation.
- Rate limiting policy selection.

### 7.2. Integration Tests

Use real provider infrastructure for behavior that depends on Redis, PostgreSQL or RabbitMQ.

Reuse existing Testcontainers conventions.

Single-node Redis tests do not establish cluster compatibility.

Mock-based tests do not establish Redis atomicity, distributed locking behavior or RabbitMQ delivery guarantees.

### 7.3. Multi-Instance Tests

Use independent application instances or appropriately isolated service providers.

Verify actual independence of:

- L1 cache.
- Instance identity.
- Dependency injection lifecycle.
- Backplane subscription.
- Concurrent cache factory execution.

Shared infrastructure must remain representative of the intended deployment.

### 7.4. Regression Tests

Verify existing behavior in affected modules.

Caching must not change:

- Domain invariants.
- Authorization.
- Tenant isolation.
- Checkout pricing correctness.
- Inventory reservation behavior.
- Payment correctness.
- Subscription entitlement checks.
- Existing reliable messaging guarantees.

---

## 8. Definition of Done

Every issue must satisfy the following requirements before being considered complete.

### Implementation

- [ ] Assigned issue scope is implemented.
- [ ] Repository and module development rules are preserved.
- [ ] Architectural constraints are satisfied.
- [ ] Changes remain focused and reviewable.
- [ ] Configuration follows existing conventions.
- [ ] No production secrets are committed.

### Correctness

- [ ] Tenant and module isolation are preserved.
- [ ] Existing business invariants remain intact.
- [ ] Cancellation and timeout behavior are considered.
- [ ] Relevant concurrency scenarios are addressed.
- [ ] Failure behavior is explicit.
- [ ] Remaining limitations are documented.

### Verification

- [ ] Relevant projects build successfully.
- [ ] Relevant unit tests pass.
- [ ] Relevant integration tests pass.
- [ ] Issue acceptance criteria have been verified.
- [ ] Unverified behavior is explicitly reported.

### Documentation

- [ ] Architecture.md reflects approved decisions where necessary.
- [ ] Progress.md records implementation and verification results.
- [ ] Configuration changes are documented.
- [ ] Operational procedures are documented where relevant.
- [ ] Known limitations and unresolved issues are recorded.

### Review

- [ ] Changed files and their purposes are summarized.
- [ ] Test commands and results are reported.
- [ ] Assumptions and architectural decisions are reported.
- [ ] Changes are ready for review.

---

## 9. Architecture and Issue Reconciliation

The GitHub issue backlog contains requirements that require reconciliation with the initial Architecture.md draft.

### 9.1. Roadmap

Architecture.md references this thirteen-phase roadmap for the current GitHub issues. Keep the implementation sequence here and avoid maintaining a second phase table.

### 9.2. Negative Caching

The original GitHub Issue #32 requires short-lived caching of missing resources. On 2026-12-13 the team deferred this requirement for Phase 03. No measurements currently justify the additional expiration and creation-invalidation logic. Keep negative caching disabled and disclose the unmet criterion in the pull request. Reconsider it if repeated lookups for missing resources cause measurable database load.

### 9.3. RedLock.net

Issue #37 uses RedLock.net for experimental quorum-based locking. Production adoption remains a separate architectural decision.

### 9.4. Early Refresh

Early refresh appears in the target architecture but is not explicitly assigned in the current issue backlog.

Do not implement it without approved scope.

Create a separate issue or extend an existing issue after reviewing dependencies and acceptance criteria.

### 9.5. Local-Only Invalidation

Issue #35 requires remote invalidation without unnecessarily removing fresh L2 entries.

Validate HybridCache's actual capabilities before selecting an implementation.

If the requirement cannot be satisfied using supported APIs and the approved architecture, report the conflict instead of silently weakening the acceptance criterion.

### 9.6. Acknowledgement Boundaries

Issue #39 mentions both invalidation-before-ACK and optional Inbox processing.

These correspond to different durable processing boundaries.

Select one model explicitly and preserve its acknowledgement and retry guarantees.

Obtain approval for any required acceptance criterion adjustment.

### 9.7. Observability

Issue #41 requires distinguishable L1 and L2 metrics.

Verify available instrumentation.

If exact metrics are unavailable, introduce justified instrumentation or report the limitation.

Do not invent statistics or silently mark the criterion complete.

---

## 10. AI Agent Execution Protocol

When assigned a GitHub issue, the implementation agent should follow this protocol.

### Step 1 — Understand

Inspect the assigned issue, relevant documentation, source code and existing tests.

### Step 2 — Plan

Identify:

- Affected projects.
- Required dependencies.
- Proposed changes.
- Implementation sequence.
- Verification approach.
- Architectural risks.

### Step 3 — Implement

Execute the assigned tasks while respecting scope and repository conventions.

### Step 4 — Verify

Run appropriate builds, tests and infrastructure checks.

Do not claim successful verification for commands that were not executed.

### Step 5 — Document

Update relevant documentation and technical progress.

### Step 6 — Report

Provide a final implementation report using the following format:

```markdown
## Issue

#<issue-number> — <issue-title>

## Implementation Summary

Describe the completed functionality.

## Changed Files

List important changed files and their responsibilities.

## Architectural Decisions

Record approved decisions and important assumptions.

## Verification

List commands executed and their actual results.

## Acceptance Criteria

Identify satisfied, pending and unverified criteria.

## Known Limitations

Describe remaining risks or unsupported scenarios.

## Follow-Up Work

Identify necessary future work without implementing it.
```

Stop after the assigned issue is implemented and reported.

---

## 11. Progress Tracking

Detailed implementation status is maintained in:

- GitHub Issues.
- GitHub Projects.
- [Progress.md](Progress.md).

Do not maintain duplicate completion checklists across multiple documents unnecessarily.

This document defines task identities and expected behavior rather than live task status.

Existing GitHub checklist states should not be considered verification evidence without supporting implementation or test results.

---

## 12. Related Documentation

- [Repository README](../../README.md)
- [Repository Development Rules](../../AGENTS.md)
- [Catalog Development Rules](../../src/Modules/Catalog/AGENTS.md)
- [Distributed Caching Architecture](Architecture.md)
- [Implementation Progress](Progress.md)
- [Notification Messaging Architecture](../NotificationMessagingArchitecture.md)
- [Commerce Messaging Rollout](../CommerceMessagingRollout.md)
- [Module Event Communication Assessment](../ModuleEventCommunicationAssessment.md)
- [Docker Production Guide](../DockerProductionGuide.md)
- [Production Deployment Runbook](../ProductionDeploymentRunbook.md)

---

This implementation plan is a living document.

Update it when approved issue scope, implementation dependencies or architectural decisions change.

Never mark planned functionality as implemented without verification evidence.
