# Distributed Caching — Implementation Progress

## 1. Current Status

| Property | Value |
| --- | --- |
| Initiative | Distributed Caching Infrastructure |
| Overall Status | In Progress |
| Current Phase | Phase 10 — Event-Driven Cache Invalidation |
| Current Issue | #39 |
| Current Task | Review verified #39 changes and rollout prerequisites. |
| Last Updated | 2026-12-20 |

The distributed caching architecture and implementation plan have been prepared, reconciled with the thirteen-issue roadmap, and reviewed against the current repository.

Issue #30 Redis Cluster development infrastructure has been implemented and verified for container-based clients. Issue #31 has a working shared cache registration and application-facing read-through abstraction.

---

## 2. Progress Tracking Rules

This document provides technical progress tracking and continuity between development sessions.

GitHub Issues and GitHub Projects remain the authoritative sources for task scope, acceptance criteria, and workflow status.

Update this document after each meaningful implementation session.

- Record actual implementation progress.
- Record approved architectural decisions.
- Record executed verification commands and their results.
- Record unresolved problems and implementation limitations.
- Keep the next recommended action up to date.
- Do not mark unverified functionality as completed.
- Do not duplicate complete GitHub issue descriptions.
- Do not remove unresolved issues without recording their resolution.
- Do not record credentials, secrets, or sensitive configuration values.

Keep this document concise and relevant to the current implementation state.

---

## 3. Phase Overview

| Phase | Issue | Description | Technical Status |
| --- | --- | --- | --- |
| 01 | [#30](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/30) | Redis Cluster Infrastructure | Verified |
| 02 | [#31](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/31) | Shared Caching Infrastructure | Verified |
| 03 | [#32](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/32) | Multi-Level Caching | Unverified for the deferred criterion recorded in Session 021 |
| 04 | [#33](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/33) | Cluster Failover and Resharding | Verified |
| 05 | [#34](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/34) | Redis Pub/Sub Backplane | Routing, stale L1 baseline, notification delivery, and the local key eviction candidate verified. Receiver-side tag eviction is deferred. |
| 06 | [#35](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/35) | Backplane Reliability | Key-based scope verified. Receiver-side tag eviction and stale factory mitigation deferred. |
| 07 | [#36](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/36) | Distributed Locking | Completed (issue closed) |
| 08 | [#37](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/37) | RedLock.net Integration and Evaluation | Verified in isolated tests, closure approved |
| 09 | [#38](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/38) | Distributed Stampede Protection | Not Started |
| 10 | [#39](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/39) | Event-Driven Cache Invalidation | Verified in isolated tests, developer review pending |
| 11 | [#40](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/40) | Distributed Rate Limiting | Acceptance criteria verified in focused tests and an isolated Redis Cluster, developer review pending |
| 12 | [#41](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/41) | Observability | Not Started |
| 13 | [#42](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/42) | Reliability Tests and Benchmarks | Not Started |

### Technical Status Definitions

| Status | Meaning |
| --- | --- |
| Not Started | No implementation has been recorded |
| In Progress | Implementation is ongoing |
| Blocked | Implementation cannot proceed due to an unresolved dependency or decision |
| Unverified | Implementation exists but required verification is incomplete |
| Verified | Implementation and relevant acceptance criteria have been verified |

Technical verification does not automatically close a GitHub issue or approve a pull request.

---

## 4. Current Implementation Context

### Active Phase

Phase 10 — Event-Driven Cache Invalidation

### Active Issue

[#39 — Event-driven cache invalidation](https://github.com/gorkemkayas/modular-saas-ecommerce/issues/39)

### Active Task

Session 059 covers transactional producers, migrations and end-to-end verification. See Architecture section 21.7 before enabling workers.

### Prior backplane verification

The hosted subscriber lifecycle, remote L1 key eviction, subscription recovery, duplicate and out-of-order delivery, and TTL-based recovery from a missed key notification have been verified on standalone Redis. Sessions 027–033 record those results. Session 034 confirms that a factory completing after invalidation can repopulate both L1 and Redis with stale data. Session 035 verifies the existing key invalidation behavior across three API instances.

### Implemented and Verified

- The API calls the shared registration. It binds and validates Redis options, registers a singleton connection multiplexer when Redis is enabled, and wires Redis-backed distributed caching into HybridCache.
- `ICacheService.GetOrCreateAsync` delegates to HybridCache. The registration works with Redis disabled, and a second call for the same key reuses the L1 value.
- Two separate .NET processes verified Redis L2 population and retrieval through the same DI registration and `ICacheService`.
- The API exposes `/health/live` independently of Redis and maps `/health/redis` when Redis is enabled. The developer reported that the Redis endpoint detected a manually induced Redis outage.
- The #33 lab verified automatic failover, API L2 recovery in the same process, live slot migration, and cold PostgreSQL reads during quorum loss and complete Redis unavailability. It also checked all 16,384 slots after rebalancing and verified a newly recreated six-node reference topology.

### Verification Limitations

- The complete API unit test suite has 14 failures in the existing storefront controller tests. The tests expect `GetPublishedStoreFrontBySlugQuery`, while the controller sends `GetStoreBySlugQuery`.
- The #32 product baseline covers sequential reads against local containers. The #33 cluster results cover a single Docker host and API instance. Production load and cross-instance L1 synchronization remain unverified.

### Changed Files

`ICacheService.cs` defines the application contract. `HybridCacheService.cs` implements it, and `CachingServiceCollectionExtensions.cs` registers it. `CachingServiceCollectionExtensionsTests.cs` covers DI resolution, L1 reuse, and conditional health and singleton connection registrations. `CacheKeyTests.cs` covers tenant and module separation.

---

## 5. Architectural Decision Log

This section records consequential architectural decisions made during implementation.

Decisions affecting the target architecture must also be reflected in Architecture.md where appropriate.

| ID | Date | Decision | Rationale |
| --- | --- | --- | --- |
| P01-D01 | 2026-12-08 | Use one Redis Compose project with service-name announcements and a shared external network for the separately composed .NET application. | The developer confirmed that both application and Redis run in containers; this avoids host-specific endpoint translation. |
| P01-D02 | 2026-12-08 | Use a one-shot init service and preserve node volumes across restarts. | Fresh clusters are created automatically; healthy clusters are skipped; incomplete empty clusters are reconciled without resetting state. |
| P06-D01 | 2026-12-16 | Defer the stale factory mitigation to a future HybridCache extension library. | Keep the current HybridCache read path and avoid adding a Redis version lookup to each L1 hit. Session 034 preserves the reproduction for the future library. |

Existing architectural direction is defined in [Architecture.md](Architecture.md).

Proposed decisions must not be recorded as approved decisions before approval.

---

## 6. Open Questions and Known Issues

| ID | Related Issue | Description | Status |
| --- | --- | --- | --- |
| OPEN-002 | #31–#32 | Verify TenantId, commerce StoreId and Store aggregate identity semantics for each cached representation. | Open |
| OPEN-003 | #32 | Existing correctness and security concern: public storefront paths use a general store-by-slug lookup without verified publication and suspension checks. Resolve and verify before caching affected responses. | Open |
| OPEN-004 | #35 | Receiver-side tag eviction must avoid rewriting shared tag metadata or restoring stale L2 data. Key eviction and TTL-based recovery were verified separately. | Deferred to a future HybridCache extension library. |
| OPEN-005 | #38 | Early refresh requires explicit issue scope approval before implementation. | Open |
| OPEN-006 | #39 | Use direct processing with successful removal and backplane publication before success ACK. | Decided in Session 057 |
| OPEN-007 | #41 | Verify available HybridCache instrumentation for distinguishable L1 and L2 metrics. | Open |
| OPEN-008 | #33 | Verify evidence for the previously checked failover and application recovery measurement task. | Resolved by new measurements in Session 023 |
| OPEN-009 | #30 | Container-based client topology selected and verified on the shared Redis Compose network; host-based access is outside the selected development topology. | Resolved |
| OPEN-010 | #32–#35 | Restrict initial caching to one instance or document an acceptable stale-data policy until cross-instance invalidation and recovery are verified. | Open |
| OPEN-011 | #35 | A factory that captured an old value can repopulate both L1 and Redis after the subscriber processes a key invalidation. Session 034 verifies the race. | Reproduced. Mitigation deferred to a future HybridCache extension library. |
| OPEN-012 | #37 | Decide separately whether the experimental RedLock.net provider is suitable for production use. | Open |

These entries are known design questions, reported discrepancies, or verification gaps. They do not necessarily block the current phase.

The roadmap discrepancy previously tracked as OPEN-001 was resolved during the original documentation session. Session 023 records fresh failover and application recovery measurements for #33.

Additional problems discovered during implementation should be recorded here.

---

## 7. Verification History

Issue #30 verification was performed against the local Docker development environment and an isolated tmpfs test project.

Record actual build, test, infrastructure inspection and benchmark results here.

| Date | Issue | Verification | Result | Notes |
| --- | --- | --- | --- | --- |
| 2026-12-08 | #30 | `docker compose config --quiet`; `dotnet build scripts/RedisClusterSmoke/RedisClusterSmoke.csproj --no-restore`; `sh -n` in Redis image | Passed | Compose files, .NET smoke project, and init script syntax validated. Host build reported NU1900 because NuGet vulnerability data was unavailable. |
| 2026-12-08 | #30 | `CLUSTER INFO`, `CLUSTER SLOTS`, and container-based .NET smoke | Passed | Six connected nodes, three primaries, three replicas, 16,384 slots; advertised service names and redirected `GET foo` verified. |
| 2026-12-08 | #30 | Same-tag and different-tag `MGET` | Passed | Same-slot request returned two missing values; different tags returned `CROSSSLOT`. |
| 2026-12-08 | #30 | Isolated tmpfs clean startup, repeated `up`, and partial empty startup | Passed | Init exited 0; repeated startup skipped creation and preserved node ID; partial nodes joined and gained one replica per primary. |
| 2026-12-08 | #30 | Persistent development node restart | Passed | Redis 7000 kept its node ID and a short-lived test value; cluster returned to `ok`. Test key removed. |
| 2026-12-08 | #30 | Pre-commit review: `docker compose config --quiet`, `dotnet build --no-restore`, `git diff --check`, live `CLUSTER INFO`, and container-based .NET smoke | Passed | Six Redis containers healthy; 16,384 slots assigned; all six endpoints connected. Build emitted NU1900 because NuGet vulnerability data was unavailable. Actual ecommerce API connection remains Issue #31. |
| 2026-12-11 | #31 | `dotnet build src/Host/ECommerce.API/ECommerce.API.csproj --no-restore -m:1` | Passed | API compiled with zero errors and two warnings during the initial DI verification. |
| 2026-12-11 | #31 | Filtered MSTest run for `CachingServiceCollectionExtensionsTests` | Passed | Developer reported one test passed and seven build warnings. |
| 2026-12-11 | #31 | Two-process `ICacheService` smoke test against an isolated Redis Cluster | Passed | Cluster reported 16,384 assigned slots. The writer called its factory once and waited for the Redis key before exiting. The fresh reader returned the expected value with zero factory calls. An earlier run exited the writer immediately and missed in L2. |
| 2026-12-12 | #31 | Development API health endpoints with Redis running and then stopped | Developer verified | Both routes returned HTTP 200 in the initial request capture. The developer subsequently inspected the response and confirmed that the Redis endpoint reported a failure when the Redis instances were stopped. |
| 2026-12-12 | #31 | API build and focused cache MSTest run | Passed | API build reported zero errors and two warnings (NU1510 and NU1903). Twelve focused cases passed. |
| 2026-12-12 | #31 | Full API MSTest run | Failed | 204 passed, 21 skipped, and 14 failed. All failures were in the existing storefront controller tests due to their query expectations. |

### Verification Rules

- Record only commands that were actually executed.
- Include relevant test counts and failures.
- Distinguish build success from runtime verification.
- Distinguish single-instance testing from distributed testing.
- Distinguish local development results from production guarantees.
- Record reasons when verification cannot be performed.

---

## 8. Implementation Session History

### Session 001 — Documentation Preparation

**Date:** 2026-12-08

**Scope:** Distributed caching development preparation.

**Completed:**

- Reviewed the repository analysis.
- Reviewed existing architecture documentation.
- Reviewed repository and Catalog development rules.
- Reviewed existing messaging and deployment documentation.
- Prepared the distributed caching architecture specification.
- Prepared the implementation plan aligned with GitHub Issues #30–#42.
- Established the initial technical progress tracking document.

**Implementation changes:** None recorded.

**Verification:** Documentation preparation only. No builds, tests, or infrastructure verification recorded.

**Remaining preparation:**

- Reconcile Architecture.md with ImplementationPlan.md.
- Update root AGENTS.md with caching documentation references.
- Perform a documentation consistency review using the implementation agent.

---

### Session 002 — Architecture Consistency Review and Documentation Reconciliation

**Date:** 2026-12-08

**Scope:** Read-only architecture review followed by the approved documentation corrections.

**Completed:**

- Verified that the root `AGENTS.md` update with caching documentation references is present.
- Completed the read-only consistency review of the requested documentation, relevant source and configuration, existing tests, and GitHub Issues #30–#42.
- Replaced the outdated architecture roadmap reference with the thirteen-phase ImplementationPlan.md sequence.
- Clarified Issue #32 prerequisites for storefront publication and suspension checks, tenant/store identity, negative caching, and initial single-instance or documented stale-data usage.
- Expanded Issue #30 verification guidance for advertised endpoints, host and container clients, ports, persistent node identity, repeated startup, restarts, and partial initialization.
- Preserved open decisions for HybridCache local-only invalidation, version-based consistency, RabbitMQ acknowledgement, layer-specific metrics, and Redlock production adoption.

**Findings carried forward:** Issue #30 networking and startup verification; Issues #31–#32 identity and storefront correctness; Issues #32–#35 cross-instance stale-data policy; Issue #35 invalidation and versioning; Issue #39 acknowledgement boundary; Issue #41 layer-specific metrics; Issue #33 measurement evidence gap.

**Implementation changes:** None. No caching phase or acceptance criterion was verified.

**Verification:** Documentation diff and consistency checks only. No build, test, Redis, Docker Compose, or infrastructure verification was performed.

**Next Action:** Prepare the Issue #30 implementation approach and evaluate available networking options without finalizing a topology prematurely.

---

### Session 003 — Redis Cluster container topology and initialization

**Date:** 2026-12-08

**Issue:** #30

**Completed:**

- Reused the developer-created six-node Redis Compose configuration and persistent volumes.
- Configured each Redis node to announce its Docker service name and current bridge IP; Redis ports are not published to the host.
- Added a one-shot, bounded init service for fresh clusters, healthy repeat startup, and safe recovery of incomplete empty clusters.
- Added an external-network Compose override for the separately composed API and an isolated tmpfs Compose test overlay.
- Verified StackExchange.Redis discovery from a container using only `redis-7000:7000` as the seed.
- Verified same-slot `MGET`, expected `CROSSSLOT`, clean initialization, repeat startup, partial empty initialization, and persistent node restart.

**Changed Files:** See the Phase 01 changed-files list above and [RedisCluster.md](RedisCluster.md).

**Architectural Decisions:** P01-D01 and P01-D02. The selected environment is container-based; Redis and the API remain separate Compose projects joined by an external network.

**Verification Limitations:** The actual API does not register a Redis client yet; that belongs to Issue #31. The application Compose override was syntax-checked with placeholder environment configuration, not deployed. The init service stops safely for an incomplete cluster containing keys or unexpected slot ownership. Production availability and failover behavior were not tested.

**Next Action:** Developer review of Issue #30 infrastructure and documentation. Do not change GitHub issue or project status automatically.

---

### Session 004 — Shared cache abstraction and L1/L2 verification

**Date:** 2026-12-11

**Issue:** #31

The developer agreed to start with a single `GetOrCreateAsync` operation. The application contract uses framework-independent types, and the Infrastructure implementation delegates to HybridCache. The local L1 test and the separate Redis Cluster smoke test passed. The smoke test used a temporary console application and did not exercise full API startup or HTTP requests. Its first read attempt missed after the writer exited immediately. The successful run confirmed the Redis key before starting the reader.

---

### Session 005 — Per-operation expiration and cancellation

**Date:** 2026-12-11

**Issue:** #31, P02-T08

- Added immutable `CachePolicy` to the application contract. Callers provide positive local and distributed durations with local expiration bounded by distributed expiration. The adapter forwards both durations and the caller token to HybridCache.
- Nine focused MSTest cases passed across CachePolicyTests, CacheKeyTests and CachingServiceCollectionExtensionsTests, covering invalid durations, two expiration mappings, cancellation of a running factory with one caller, L1 reuse and tenant key separation.
- A temporary two-process smoke test against an isolated Redis Cluster observed 59.901 seconds remaining for a 60-second distributed policy. The second process read the value with zero factory calls. Local expiration mapping was verified at the adapter boundary.
- Module-specific configuration belongs with the first cached use case in Issue #32. Redis health checks are next in Issue #31.

---

### Session 006 — Redis health and final shared caching verification

**Date:** 2026-12-12

**Issue:** #31

Conditional registration tests verified the Redis health check, its tag and degraded failure status, and the singleton connection registration. The module isolation test changed only the module while holding the tenant and resource constant. The developer exercised the API health endpoints and verified that the Redis dependency check detected a local outage. The scoped cache suite passed. The full API suite exposed the existing storefront query mismatch.

### Session 007 — Catalog product-detail expiration policy

**Issue:** #32

The API configures `Caching:Policies:Catalog:ProductDetail` with a 30-second L1 TTL and a five-minute L2 TTL. Catalog Infrastructure validates both durations at startup and exposes the immutable policy through the `CatalogCachePolicies` singleton. The singleton takes a snapshot on first resolution. Restart the application to apply changes.

The API test project built and all 16 focused tests passed across `CatalogCachePoliciesTests`, `CacheKeyTests`, and `CachePolicyTests`. The new tests verify configuration binding, singleton lifetime, and startup validation for missing or invalid durations. The product query and update handlers are pending.

### Session 008 — Catalog product-detail read verification

**Issue:** #32

All nine focused tests passed across `ProductDetailCacheTests` and `CatalogCachePoliciesTests`. The handler tests used HybridCache with Redis disabled and a mocked Catalog read service. They verified payload equivalence after a local cache hit, separation of identical product IDs across stores, and repeated reads for missing products. HTTP behavior, PostgreSQL, Redis L2, and post-commit invalidation were outside this verification.

### Session 009 — Product details update invalidation verification

**Issue:** #32

All nine Catalog Application unit tests passed. Two new tests verify that `UpdateProductDetailsCommandHandler` removes the exact store-scoped product-detail key once after the save completes and makes no cache call when the save fails. These tests mock the unit of work and cache service. PostgreSQL and Redis behavior remains to be verified together.

### Session 010 — Product slug change invalidation

**Issue:** #32

`ChangeProductSlugCommandHandler` removes the store-scoped product-detail key after a successful save. All 11 Catalog Application unit tests passed. The new tests verify removal after save completion and confirm that a duplicate slug causes neither a save nor a cache call.

### Session 011 — Product category assignment invalidation

**Issue:** #32

`AssignProductCategoriesCommandHandler` removes the store-scoped product-detail key after a successful save. All 13 Catalog Application unit tests passed. The new tests verify exact key removal after save completion and confirm that a category missing from the store causes neither a save nor a cache call. PostgreSQL and Redis verification remains pending.

### Session 012 — Remaining product-detail write invalidations

**Issue:** #32

Added post-save product-detail invalidation to `SetProductAttributes`, `AddVariant`, `AddProductMedia`, `ActivateProduct`, `ArchiveProduct`, `PublishProduct`, and `UnpublishProduct`. All 20 Catalog Application unit tests passed. Seven new tests hold the save operation open and verify that each command removes the exact store-scoped product-detail key once the save completes. The API built and nine focused cache tests also passed. Real PostgreSQL and Redis invalidation is still pending.

### Session 013 — Product-detail PostgreSQL and Redis integration

**Issue:** #32

All eight Catalog Infrastructure integration tests passed, including two new tests that seed their own products in isolated PostgreSQL and standalone Redis containers. The tests exercise the real Catalog handlers and caching registration. They verify a PostgreSQL read on a total miss, local reuse, a Redis hit from an independent service provider without a PostgreSQL read, expiry at both layers, and cache invalidation after `UpdateProductDetails` persists a changed name. HTTP routing and Redis Cluster behavior were outside this run.

### Session 014 — Catalog-wide cache policy location

**Issue:** #32

Moved `CatalogCachePolicies` to `Catalog.Application.Caching` now that it contains both product-detail and category-tree policies. Updated consumers and test fixtures to supply both policies. The API built, all 21 focused API caching tests passed, and all eight Catalog Infrastructure integration tests passed. Category-tree query caching and write invalidation remain pending.

### Session 015 — Tenant-admin category tree caching

**Issue:** #32

`GetCategoryTreeQueryHandler` uses the store-scoped tree key and the configured `CategoryTree` policy. `CreateCategory`, `UpdateCategory`, `ChangeCategoryParent`, `ActivateCategory`, and `DeactivateCategory` remove that key after saving. A valid empty tree is cacheable and category creation invalidates it. Product-category assignments have no effect on this representation.

All 20 Catalog Application unit tests and 10 Catalog Infrastructure integration tests passed. The category integration tests verify PostgreSQL fallback, L1 and L2 hits, store isolation and fresh reads after all five category writes. They use isolated PostgreSQL and standalone Redis, with a mocked subscription quota for category creation. HTTP routing and Redis Cluster behavior were outside this run.

---

### Session 016 — Tenant-admin Store information read

**Issue:** #32

`GET /api/stores/me` sends `GetAdminStoreInfoQuery`, which uses the tenant-scoped key and configured Store policy. On a cache miss it delegates to the existing tenant lookup. Missing stores still return HTTP 404 and are not cached. Other callers continue to use the existing queries. The API built, and the focused test run reported 146 passed and one skipped. The handler test used HybridCache L1 and a mocked lookup. Store write invalidation and PostgreSQL/Redis verification remain pending, so the admin read can return stale information until expiration.

---

### Session 017 — Tenant-admin Store write invalidation

**Issue:** #32

The eight commands that change or remove a cached Store response now invalidate the tenant's admin Store key after a successful save. The new integration test seeds its own stores in isolated PostgreSQL and standalone Redis, verifies that each command removes the exact Redis key while preserving another tenant's key, and confirms that the next read returns the updated DTO or no result after deletion. All 188 Store Application unit tests and six Store Infrastructure integration tests passed. HTTP routing, Redis Cluster, and cross-instance L1 invalidation were outside this test run.

---

### Session 018 — Tenant-scoped tag invalidation

**Issue:** #32

The shared cache forwards optional tags and delegates logical invalidation to HybridCache. The test uses `CacheKey.ForTenantCollection` with the environment, module, schema version, tenant ID and group name. Product detail remains ID-based with exact-key invalidation.

All 12 Catalog Infrastructure integration tests passed. Two cases verified that invalidating a group refreshed both entries and preserved another tenant's cached value for the same product ID. One used the original provider and the other read from standalone Redis with an empty L1. Physical key deletion, Redis Cluster and synchronization of existing L1 caches on other instances were outside this verification.

---

### Session 019 — Bounded TTL jitter

**Issue:** #32

The shared HybridCache adapter uses the existing `Caching:JitterPercentage` setting. Startup validation accepts 0 through 20 inclusive. The default 10 reduces both TTLs by the same random fraction up to 10% without modifying the module policy. Set the value to 0 and restart to disable jitter.

All 27 filtered API caching tests passed. The API test build reported MSB3277 for EF Core Relational 10.0.0 and 10.0.3. The standalone Redis test checked 16 distinct product keys for TTL spread within the 270–300 second range, allowing for elapsed time and rounding.

The first Catalog integration run passed 12 of 13 tests. The cold-reader tag test returned a stale value once. Both tag cases and the jitter test passed on a focused rerun, then all 13 passed on a full rerun. The intermittent failure remains unexplained. No load test or Redis Cluster verification was performed.

---

### Session 020 — Cold-reader tag invalidation race

**Issue:** #32

HybridCache 10.1.0 compared a pending tag invalidation with the new reader's timestamp when the L2 payload arrived before the tag metadata. Upgraded Microsoft.Extensions.Caching.Hybrid to 10.11.1, which compares the stored entry's creation time. Restore packages and rebuild before running the API.

The new regression test holds tag metadata until the payload is available. In an isolated comparison it returned the old value on 10.1.0 and passed on 10.11.1. The original Redis scenario also failed during repeated runs on 10.1.0. With 10.11.1 both the local and cold reader cases passed 50 iterations each against standalone Redis. The temporary repetition loop was removed. All 28 filtered API caching tests and 13 Catalog integration tests passed. This does not synchronize already populated L1 caches across instances.

---

### Session 021 — Negative caching deferred for #32

On 2026-12-13 the developer decided to skip negative caching for the current admin queries. There is no measured database load from repeated missing-resource lookups to justify the extra TTL and invalidation logic. No negative caching was implemented or tested. The original GitHub acceptance criterion remains unmet and should be disclosed in the pull request.

---

### Session 022 — Initial product-detail baseline and verification

**Issue #32, 2026-12-13.** The Release baseline uses one seeded simple product, PostgreSQL 16 and standalone Redis 8.2.11 in local Testcontainers. Each path uses 20 warm-up reads followed by 200 sequential samples in one DI scope. Each result matched the complete serialized DTO from the direct read. Assertions, cache preparation and comparison serialization are outside the timer.

| Path | Mean (µs) | p50 (µs) | p95 (µs) | SELECTs for 200 reads |
| --- | ---: | ---: | ---: | ---: |
| Direct PostgreSQL read service | 7094.55 | 6321.10 | 10780.80 | 1000 |
| Product query handler, Redis L2 | 1189.66 | 1169.40 | 1654.90 | 0 |
| Product query handler, memory L1 | 16.15 | 15.30 | 18.50 | 0 |

The EF Core split query issued five SELECTs per direct read. The test evicts the local entry before each Redis read, then deletes the isolated Redis key before measuring L1. The product policy uses 30 seconds locally and 5 minutes in Redis with up to 10% jitter. These measurements exclude HTTP, concurrent traffic and production data. Read and write frequencies in production remain unknown. Timing values are observations, not pass thresholds.

Reproduce from the repository root with Docker available.

```sh
dotnet test src/Modules/Catalog/tests/Catalog.Infrastructure.IntegrationTests -c Release --filter TestCategory=PerformanceBaseline --logger "console;verbosity=detailed"
```

The final incremental Release solution build completed with 0 errors and 20 warnings, including an EF Core Relational version conflict, nullable warnings and test analyzer findings. Catalog passed 20 application and 14 integration tests. Store passed 188 application, 200 domain and 6 integration tests. Order infrastructure passed 12 unit tests and Pricing infrastructure passed 6 integration tests. The API suite passed 220, skipped 21 and failed the 14 previously recorded storefront slug cases. The 28 filtered API caching tests all passed and are included in the 220.

The tests cover cache hits, misses, expiration, key and tag invalidation, tenant separation, module key separation and bounded jitter. Negative caching remains deferred under Session 021. The original issue acceptance criteria are therefore only partially met.

---

### Session 023 — Redis Cluster failure and resharding

**Issue #33, 2026-12-14.** Added an executable lab that reuses the temporary Redis Compose configuration, runs the real ECommerce.API against dedicated PostgreSQL databases, and exercises the authenticated Catalog category-tree endpoint. The lab uses short local cache expiry to expose Redis behavior and a second persistent StackExchange.Redis connection to verify redirects.

All scenarios passed in one end-to-end run. Replica promotion was observed within 9.645 seconds and the same API returned an L2-backed response within 10.551 seconds. A deliberately unreplicated acknowledged Redis write was lost. The new primary and replica joined successfully, the .NET client followed both redirect types, and rebalancing preserved all slots. Cold reads during quorum loss and full Redis unavailability returned HTTP 200 from PostgreSQL. The process subsequently populated L2 again, and the reference six-node topology was recreated and verified. The [runbook](RedisClusterReliability.md#observed-results) records the full measurements and limits.

Both Release builds succeeded. The 28 filtered API caching unit tests and 14 Catalog infrastructure integration tests passed. Compose configuration validation, Python compilation, and `git diff --check` passed. The development tests exercised one application instance and one Docker host.

---

### Session 024 — Cross-instance Product Detail cache baseline

**Issue:** #34, tasks P05-T01 through P05-T03

The development Compose override started three API containers behind Nginx. The `/health/live` endpoint returned HTTP 200 from all three upstream addresses. In a separate routing check, `/health/redis` returned HTTP 200 twelve times, with four responses from each API.

The stale L1 experiment reused the #33 lab's disposable PostgreSQL and six-node Redis Cluster setup. Three separate processes ran the same Release API build. The experiment addressed each process directly so that the write and subsequent reads had deterministic targets. It used one synthetic product and the existing authenticated Catalog GET and PUT endpoints. The configured Product Detail L1 TTL was 30 seconds with jitter disabled for the lab. An unauthenticated GET returned 401 and a different tenant received 404.

| Observation | API A | API B | API C |
| --- | --- | --- | --- |
| Warmed product reads | v1 | v1 | v1 |
| Reads after PUT on A, within 0.88 s of starting the warm-up | v2 | v1 | v1 |
| At 30.82 s from the start of the warm-up | — | v2 | v2 |

The PUT returned 204 and PostgreSQL held v2. The exact store-scoped Redis key was absent after the PUT and stayed absent while B and C returned v1, which isolates the stale values to their L1 caches. A's fresh read restored the Redis key. The disposable environment was removed after the experiment.

`dotnet build src/Host/ECommerce.API -c Release` succeeded with zero warnings and errors. The two focused Catalog integration tests for read/update invalidation and L1/L2 expiration passed. Pub/Sub publication and remote eviction remain outside this baseline.

---

### Session 025 — HybridCache local invalidation investigation

**Issue:** #34, task P05-T10

Inspected the public API and the [source revision for HybridCache 10.11.1](https://github.com/dotnet/extensions/tree/4ce23635cd1397ca82f7bc4e1acaa5eb4a79fb53/src/Libraries/Microsoft.Extensions.Caching.Hybrid). There is no public HybridCache API to remove an entry from L1 only. Both removal operations affect shared Redis when it is configured. Key removal deletes the Redis key. Tag removal advances a shared invalidation timestamp and leaves payload bytes in place.

An exploratory Release program used the repository's caching registration, three independent service providers, and an isolated Redis 8.2.11 container. All 13 assertions passed. The receiver's `IMemoryCache.Remove(key)` evicted the entry without changing the fresh Redis payload. The receiver subsequently read v2 while another provider retained v1 and a separate tenant's key remained unchanged. This relies on the default implementation using the registered `IMemoryCache` and the original string key. A compatibility test would be needed if adopted. Per-read L1 bypass retrieved fresh L2 data while leaving the stale L1 entry in place when both local reads and writes were disabled.

Removing a tag string from `IMemoryCache` did not affect its entries. Evicting just a tagged payload could reload the old Redis payload when the receiver still had stale tag metadata. Calling `RemoveByTagAsync` again on the receiver rewrote the shared marker and invalidated a value created after the first invalidation. These results leave the receiver's tag strategy open.

The investigation made no runtime changes. It did not evaluate in-flight factory races, remote delivery, or cluster behavior. The temporary Redis container was removed.

---

### Session 026 — Redis Cluster backplane delivery verification

**Issue:** #34, tasks P05-T04 through P05-T09 and P05-T11

The shared cache service publishes a versioned key or tag notification after successful HybridCache invalidation. Each notification carries one fully scoped target, a message ID, and the originating process ID. Redis publication is enabled when the host provides an environment name and Redis is enabled. A publication failure is logged without retrying a potentially completed publish.

The smoke test uses the actual shared cache registration, one publisher process, and two independent test subscriber processes on a disposable six-node Redis Cluster. The publisher first populates two synthetic cache records, then calls `ICacheService.RemoveAsync` and `ICacheService.RemoveByTagAsync`. Both subscribers received the same two messages. The test verified the schema version, the exact scoped key and tag, distinct message IDs, and the publisher's origin ID. The script removed the disposable containers and network on exit.

From the repository root, run the smoke test with the .NET 10 SDK, Docker Compose, and OpenSSL available.

```bash
bash scripts/CacheBackplaneSmoke/run.sh
```

The Release API build and all 28 focused API caching unit tests passed. The smoke test verifies propagation to test subscribers. It does not run three HTTP hosts or apply remote eviction. The previously verified three-API Nginx setup is recorded in Session 024. Automatic subscriber processing, reconnection, missed messages, and the receiving-side tag strategy remain follow-up work.

---

### Session 027 — Hosted subscriber lifecycle

**Issue** #35, P06-T01 and P06-T03, with notification receipt logging for P06-T11.

The hosted subscriber shares the existing Redis connection and environment-specific channel with the publisher. It records receipt at Debug level with the channel name and omits the payload. Host cancellation ends the background task and removes its callback from the channel.

A temporary Release .NET host used the production caching registration and publisher against an isolated Redis 8.2.11 container. The build reported zero warnings and errors. Redis reported one subscriber after startup. The published notification produced the expected Debug log. After host shutdown, a ping succeeded on the same connection, the subscriber count was zero, and a subsequent publish returned zero receivers. The temporary host files and container were removed.

The Release API build and all 28 focused caching unit tests passed. The test command used the filter `FullyQualifiedName~Caching|FullyQualifiedName~Cache`. The working-tree diff passed `git diff HEAD --check`.

This verification covers a single subscriber and graceful shutdown on standalone Redis. Cluster reconnection, missed notifications, message validation, and remote eviction remain open.

---

### Session 028 — Remote key eviction with fresh L2 data

The receiving subscriber uses HybridCache 10.11.1's registered `IMemoryCache` and the full target key from a valid version 1 notification. The subscriber ignores messages from its own instance and defers tag eviction. This relies on the default HybridCache implementation's L1 key mapping.

A temporary Release harness built with zero warnings and errors. It used two independent .NET hosts with the shared caching registration and a disposable Redis 8.2.11 instance. The receiver cached `v1` and the writer stored `v2` in Redis before sending the notification. The receiver returned `v1` before publication and its target L1 entry disappeared after publication, before the next cache read. The Redis payload for `v2` was byte-for-byte unchanged, and the receiver then returned `v2` with zero factory calls. A key for the same resource ID in a different tenant retained its L1 entry and its Redis payload. Temporary files and the Redis container were removed.

The harness covered one remote key notification on standalone Redis. Redis Cluster, tag eviction, reconnect recovery, and in-flight factory races remain open.

---

### Session 029 — Pub/Sub subscription recovery after Redis restart

**Issue** #35, P06-T04. A temporary Release host used the production caching registration and publisher against an isolated Redis 8.2.11 container. The build reported zero warnings and errors.

The receiver had one subscription and evicted its first L1 key before the outage. Stopping Redis triggered `ConnectionFailed` on the subscription connection with `SocketClosed`. The receiver host stayed running. After starting the same container on the same endpoint, StackExchange.Redis reported `ConnectionRestored` for the subscription. Redis reported one subscriber, and a new key notification produced a Debug log and evicted a second L1 key before expiration. The receiver retained the same process ID, instance ID, and multiplexer throughout. The second eviction was observed within 21 ms of publication in this run. Approximately 1.7 seconds elapsed from the Docker start command through the post-restart checks and graceful shutdown.

The test covered an established subscription on standalone Redis. Initial subscription failure, Redis Cluster failover, and recovery from missed notifications remain open. The temporary harness and container were removed.

---

### Session 030 — Duplicate key delivery

**Issue** #35, P06-T05 and the duplicate delivery case of P06-T06. A temporary Release harness built with zero warnings and errors and used the production publisher and subscriber against isolated Redis 8.2.11.

The publisher sent a key notification three times with the same payload and message ID. The receiver handled the first delivery with its stale L1 populated, the second with its L1 entry absent, and the third after reloading the fresh value into L1. The third delivery evicted the fresh local copy. The Redis payload was byte-for-byte unchanged after each delivery, and the receiver twice read the fresh value with zero source factory calls. Another tenant's entry and Redis payload were unchanged.

An independent Pub/Sub observer captured the three identical publications and no extra publication during a two-second observation window after the final delivery. The test covered the key notification path on standalone Redis. The temporary harness and Redis container were removed.

---

### Session 031 — Out-of-order key delivery

**Issue** #35, the out-of-order case of P06-T06. A temporary Release harness built with zero warnings and errors and used the production registrations against isolated Redis 8.2.11.

The receiver held `v1` in L1. The writer stored `v2`, prepared its key notification, then stored `v3` and sent a separate notification with a distinct message ID. The receiver evicted its L1 entry and read `v3`. Only then did the writer send the delayed notification associated with `v2`. The delayed delivery evicted the fresh L1 copy, and the receiver read `v3` again with zero source factory calls. The Redis payload for `v3` was byte-for-byte unchanged after both deliveries. The other tenant's L1 and L2 entries remained unchanged.

The test covered two key notifications delivered out of order on standalone Redis. It did not model concurrent cache population. The temporary harness and Redis container were removed.

---

### Session 032 — Missed key notification during receiver-only disconnect

**Issue** #35, P06-T07 baseline. A temporary Release harness built with zero warnings and errors. A test TCP relay disconnected only the receiving host from standalone Redis 8.2.11. The writer and independent Pub/Sub observer stayed connected.

The receiver held `v1` in L1. While it was disconnected, the writer stored `v2` and sent a key notification. The observer received the expected message ID while Redis reported only that observer on the channel. After restoration, the same receiver connection subscribed again. During a two-second observation window no notification was processed, and the receiver returned `v1` from the same L1 entry. A new control notification then evicted `v1`, and the receiver read `v2` from Redis with zero source factory calls.

The original notification was missed in this scenario. Expiration-based recovery remains to be verified. The temporary harness, relay, and Redis container were removed.

---

### Session 033 — Local expiration after a missed key notification

**Issue** #35, P06-T07 and P06-T08. A temporary Release harness built with zero warnings and errors. The receiver used the production cache service with a 15-second L1 test policy and jitter disabled for measurement. The writer and observer remained connected to standalone Redis 8.2.11 while a TCP relay disconnected only the receiver.

The receiver warmed L1 with `v1`. During the outage, the writer stored `v2` and sent a notification received only by the independent observer. After reconnecting, the receiver returned `v1` at 2.94 seconds from the start of warm-up. The harness observed the local entry expire at 15.01 seconds and the receiver then read `v2` with zero source factory calls. The `v2` Redis payload remained unchanged. The receiver processed no notification during recovery, and the writer sent no second notification.

The existing L1 TTL bounds the lifetime of the already populated local entry when Redis holds the fresh value. Early recovery, stale L2 values, and concurrent factory completion are outside this test. Production TTLs and application code were unchanged. The temporary harness, relay, and Redis container were removed.

---

### Session 034 — Stale factory completion after key invalidation

**Issue** #35, P06-T10 baseline for P06-T09. A temporary Release harness built with zero warnings and errors. It used three independent service providers, the production cache service and backplane subscriber, standalone Redis 8.2.11, and a test-controlled in-memory source value.

A cold read captured `v1` and waited on a test signal. The writer changed the source to `v2` and called `ICacheService.RemoveAsync`. The harness waited for the receiving subscriber's post-eviction Debug log and confirmed the read was still blocked and the key absent from both its L1 and Redis. After the factory resumed, a subsequent read in the same provider returned `v1` from L1. The Redis key also reappeared, and a third provider with an empty L1 read `v1` without invoking its source factory. The source remained `v2`. The harness waited for the Redis write separately from the first read's completion.

This reproduces the stale write after successful notification processing. The data source was synthetic and the Redis provider was real. Application code was unchanged, and the temporary harness and Redis container were removed.

**Developer decision.** Defer the mitigation to a future HybridCache extension library. P06-T10 has a verified reproduction. The implementation of a safeguard and its regression verification under P06-T09 and P06-T10 remain deferred. A factory can still repopulate both cache layers with old data, so the L1 TTL alone cannot bound stale reads when Redis also holds the old value.

Reuse this controlled race when work on the library starts. Release the factory that holds `v1` only after the source is `v2` and invalidation has completed. Subsequent readers on the original host and an independent host with an empty L1 must both obtain `v2`.

---

### Session 035 — End-to-end key invalidation across three API instances

**Issue** #35, P06-T12 for the product-detail key path. The Release API build completed with zero warnings and errors. All 28 focused API caching unit tests passed.

Three independent API containers ran the same Release build against a disposable PostgreSQL database and a six-node Redis 8.2.11 Cluster. Each API passed liveness and Redis health checks. The test addressed each instance directly and used a synthetic product seeded in PostgreSQL, tenant-admin credentials scoped to the test, and the existing authenticated Catalog GET and PUT endpoints. The product-detail L1 TTL was 30 seconds with jitter disabled.

All replicas initially returned `v1`. Updating the product through API A returned HTTP 204 and committed `v2` in PostgreSQL. The Pub/Sub observer captured the exact scoped key notification. APIs B and C logged local eviction and returned `v2` within 0.907 seconds from the start of the initial warm-up, before L1 expiration. After API A repopulated Redis with `v2`, replaying the original message left the Redis payload byte-for-byte unchanged both before and after the replicas' next reads. All replicas returned `v2` after replay. A cross-tenant read returned HTTP 404 and an unauthenticated read returned HTTP 401. The temporary test containers and configuration were removed.

The developer deferred the stale factory mitigation discussed after Session 034. Remote tag eviction also remains open. The test covered product-detail key invalidation and delayed replay on a single Docker host. It did not cover Cluster failover or concurrent cache population.

---

### Session 036 — Initial subscription failure and disconnected shutdown

**Issue** #35, host availability acceptance criterion. A temporary ASP.NET Core host ran the production caching registration and subscriber. It used a 1-second Redis connection timeout, a 1-second operation timeout, and one connection retry. The Release probe built with zero warnings and errors.

With Redis unavailable before startup, the HTTP liveness endpoint initially returned 200. The first subscription raised an unhandled `RedisConnectionException`, and the default `StopHost` behavior shut down the host without an external stop request. After 2.11 seconds from the start of the probe, shutdown had completed and the endpoint was unreachable. This scenario fails the host availability criterion.

In the separate shutdown scenario, the host first subscribed successfully to standalone Redis 8.2.11. After Redis was stopped, the subscription reported `SocketClosed` and the liveness endpoint still returned HTTP 200. An explicit `StopAsync` then completed in approximately 0.01 seconds, with the subscriber task in `RanToCompletion`. This scenario passed. The temporary host and container were removed. Application code was unchanged.

---

### Session 037 — Subscription recovery after startup with Redis unavailable

**Issue** #35, follow-up to the host availability failure in Session 036. A temporary ASP.NET Core host used the production caching registration and the updated subscriber. Its Release build completed with zero errors and one analyzer warning about the separate test publisher service provider.

The host started with no Redis server listening at the configured endpoint. The initial subscription raised `RedisConnectionException`, which the subscriber logged. Ten HTTP liveness checks returned 200 while Redis remained unavailable. A disposable Redis 8.2.11 container was then started at that endpoint. Redis reported one subscriber about 0.50 seconds after the test signaled container startup. The receiver kept the same process ID, instance ID, background task, and connection multiplexer.

The separate publisher sent a new key notification. The receiver recorded exactly one receipt, removed the seeded L1 entry, and returned HTTP 200 again. The test verified recovery after initial subscription failure on standalone Redis. Application code was unchanged during verification. The temporary host and Redis container were removed.

---

### Session 038 — Accepted key-based scope and API cleanup

**Scope decision.** The developer accepted the verified key-based backplane as sufficient for #35. Receiver-side tag eviction and the stale factory mitigation in P06-T09 and P06-T10 are deferred to a future HybridCache extension library. Session 025 records the tag metadata limitation. Session 034 records how a factory that completed after invalidation restored stale data in both cache layers. The library should use these scenarios as regression tests.

The unused `src/API` copy of `GlobalExceptionHandler` and the associated legacy logging category were removed. The API project compiles and registers the host implementation, which remains in place. MSBuild compile-item inspection covered all 75 evaluable projects. The remaining project file, `Store.API.csproj`, was empty.

Final Release verification passed 36 focused caching and global exception handler tests. Twenty previously ignored cases remained skipped. A repeated three-API Redis Cluster test returned `v2` on B and C after 1.020 seconds from warm-up, within the 30-second L1 TTL. The fresh Redis payload was unchanged after replay. The repeated cold-start test kept the HTTP host available with Redis offline and processed exactly one notification after Redis started, using the same process, worker, and multiplexer.

---

### Session 039 — Distributed lock contracts and options

Added provider-independent lock service and handle contracts and bound the `DistributedLocking` configuration section in the API host. The lease, acquisition timeout, and retry bounds are validated at startup. The API build passed with zero warnings and errors. The focused `DistributedLockingServiceCollectionExtensionsTests` run passed all five cases covering configuration binding and startup rejection of invalid durations.

---

### Session 040 — Tenant- and module-scoped lock keys

Added the `DistributedLockKey` format `ecommerce:<environment>:lock:<module>:tenant:<tenant-id>:<resource>:<resource-id>` and updated the acquisition contract to accept the typed key. The three key tests verified deterministic serialization and separation by tenant and module. All eight focused key and options tests passed.

---

### Session 041 — Atomic single-attempt lease acquisition

Added an internal Redis acquisition method using a conditional string write with expiry and a unique ownership token per attempt. Startup validation rejects `TimeSpan.MaxValue`, which the Redis client interprets as no expiry. All eight focused key and options tests passed.

A temporary .NET harness ran two competing attempts through independent connections against an isolated Redis 8.2.11 container. One attempt returned a token and the other returned null. Redis held the winning token and reported a remaining TTL of 14,995 ms for the configured 15,000 ms lease.

---

### Session 042 — Ownership-checked lease release

Added a single-key Lua release operation that deletes the lock only when the stored token matches the provided token. A temporary .NET harness used two independent connections to an isolated Redis 8.2.11 container. A's lease expired and B acquired the same key. A's stale-token release returned false and B retained its token and a positive TTL. B's own release returned true and removed the key.

---

### Session 043 — Ownership-checked lease renewal

Added a single-key Lua renewal operation that checks the stored token and applies `PEXPIRE` atomically. A temporary .NET harness ran against an isolated Redis 8.2.11 container. The current owner's renewal raised the TTL from 14,596 ms to 14,998 ms for a 15,000 ms lease without changing the token. After A's lease expired and B acquired the same key, A's stale-token renewal returned false. B's token and absolute expiration measured with `PEXPIRETIME` stayed unchanged.

---

### Session 044 — Lock handle lifecycle

Added a per-acquisition handle that serializes renewal and disposal and reports detected ownership loss. A temporary .NET harness ran against an isolated Redis 8.2.11 container. First disposal removed the lock key. After another client acquired the same key, repeated disposal preserved its token and exact expiration. Renewal on the disposed handle threw `ObjectDisposedException`. A separate expired-handle scenario verified that rejected renewal set `IsOwnershipLost` and disposal preserved the next owner's lock.

---

### Session 045 — Single-attempt acquisition through the service contract

Connected `IDistributedLockService.TryAcquireAsync` to the Redis acquisition method and created a separate handle on each success. A temporary .NET harness used the interface with two independent connections to an isolated Redis 8.2.11 node. The first call returned a handle, the competing call returned null, and the same key was acquired with a new token after the first handle disposed.

---

### Session 046 — Bounded acquisition retries

Added a shared acquisition budget, exponential backoff with jitter for confirmed contention, caller cancellation, and ownership-checked cleanup of a late successful attempt. All eight focused key and options tests passed.

A temporary .NET harness against an isolated Redis 8.2.11 node verified acquisition after the original owner released, a null result after 302 ms with a 300 ms budget, and cancellation with the caller's token. The harness allowed a real Redis write to succeed while delaying its completion to the lock service. The caller received no handle, only one acquisition command was submitted, and the cleanup removed the lease before its TTL expired.

The delayed response was simulated in the test harness. A network failure and Cluster failover were outside this verification.

---

### Session 047 — Conditional lock service registration

Registered `IDistributedLockService` as a singleton in the existing Redis-enabled branch that registers the shared connection. Extended the caching registration tests to verify that disabled Redis produces no lock service descriptor and enabled Redis produces one singleton descriptor. All 11 focused registration, options, and key tests passed.

The registration tests inspected DI descriptors without opening a Redis connection.

---

### Session 048 — Lock lifecycle on Redis Cluster

Added the reusable `scripts/RedisClusterLocking` probe and documented how to run it with the isolated Compose override. The probe built with zero warnings and errors. The Redis 8.2.11 cluster reported six known nodes and all 16,384 slots healthy. Each of two independently configured service providers resolved its own singleton lock service and connection, and reached all three primaries.

The probe verified exactly one winner under contention, a positive lease expiry, ownership-checked renewal, release, and reacquisition with a fresh token on keys routed to three different primaries. A separate expired-handle scenario confirmed that stale renewal reported ownership loss and stale disposal preserved the next owner's token and absolute expiration. Initial probe runs incorrectly required six open client connections. The final probe checks the three primary connections, with six-node topology checked at the cluster.

This session verified normal Cluster operation and natural lease expiration using two clients in one probe process.

---

### Session 049 — Lock owner process crash

Extended the Redis Cluster probe with a separate child process that acquired a six-second lease. The probe killed that process without disposing its handle. The child exited with code 137. Redis retained the original token and absolute expiry. A second client received a null result while the TTL was positive and acquired the same key with a new token after Redis expired the key.

The build passed with zero warnings and errors. The three-primary lifecycle and stale-handle scenarios also passed on the same isolated six-node Redis 8.2.11 cluster.

---

### Session 050 — Lease retention and loss during primary failover

Added a repeatable failover check using the isolated six-node Redis 8.2.11 Compose project. Two independent owner processes acquired leases on primary 7001. The first token and its absolute expiry were confirmed on replica 7005. The second write was acknowledged with no connected replica after the replication stream was disconnected. The measured replication offset gap was 239 bytes.

After pausing the old primary and resuming the replica, automatic promotion completed in 8.764 seconds. The replicated lease retained its token and exact expiry and rejected a competing acquisition. The unreplicated lease was absent on the promoted node, and a separate client acquired the same key while the original owner processes were alive and the original lease still had 48,356 ms remaining. The probe build passed with zero warnings and errors. The three-primary lifecycle, stale-handle, and client process crash checks also passed again on a separate isolated cluster.

Reproducing lease loss establishes a possible overlap between owners. Redis Cluster leases provide best-effort coordination. Keep authoritative concurrency controls for correctness-critical operations. Next for #36, review the code and verification evidence against the issue acceptance criteria before requesting developer approval.

---

### Session 051 — Repeatable acquisition policy verification

Moved retry, acquisition timeout, caller cancellation, and late-success coverage into the repository's Redis Cluster probe. A test-only wrapper forwards the real SET to Redis and withholds its result until the caller's acquisition budget expires. The test verifies that the lease exists while the result is withheld and that it is removed before natural expiry once the result is delivered.

The probe built with zero warnings and errors. On an isolated six-node Redis 8.2.11 cluster, retry acquired a released lease, a 450 ms acquisition budget returned null after 451 ms, and caller cancellation propagated the original token. The late case returned no handle, submitted one SET, and removed the lease before its TTL. The existing lifecycle and crash checks passed again, along with all 11 focused MSTest cases. The late-response wrapper does not simulate a network disconnection.

---

### Session 052 — Cross-process lock contention

Added a synchronized race using two separate application processes with independent DI providers, Redis connections, and seed nodes. On an isolated six-node Redis 8.2.11 cluster, one process acquired the shared key and held its unexpired lease until the other process reported contention and exited. A third client acquired the same key after the winning process disposed its handle.

The Cluster lifecycle, crash, retry, timeout, cancellation, and late-success checks also passed. The probe built with zero warnings and errors, and all 11 focused MSTest cases passed. Removed reported trailing whitespace from the working tree and existing staged snapshots without staging other changes. The working tree, cached diff, and full diff against HEAD passed their whitespace checks.

---

### Session 053 — Reject expired renewal responses

Added a regression that delays a successful Redis renewal response until the renewed lease expires and a second client acquires the lock. The new check failed on the previous implementation because the original handle still returned true.

The handle now retains the millisecond lease duration used at acquisition and measures renewal elapsed time with a monotonic clock. A successful response that consumes the full usable lease window raises `TimeoutException`. Only a Redis rejection confirms ownership loss. The regression checks that a later rejected renewal sets `IsOwnershipLost` and that the original handle cannot alter the replacement owner's token or expiry.

The updated probe built with zero warnings and errors. The late-renewal regression, full Cluster probe, separate failover check, and all 11 focused MSTest cases passed. The fix is included in PR #54 for review.

---

### Session 054 — Issue #37 scope revision (2026-12-19)

Confirmed #36 is closed. The developer selected RedLock.net for #37. Updated the GitHub issue, architecture and Phase 08 plan. Production use remains open under OPEN-012.

This session covered planning only. No dependency was added and no provider behavior was verified.

---

### Session 055 — RedLock.net feasibility review (2026-12-19)

[NuGet](https://www.nuget.org/packages/RedLock.net/2.3.2) and the [upstream default branch](https://github.com/samcook/RedLock.net/commits/master/) showed no release or commit after 2022-04-13. Treat maintenance as a risk. No package was added to the repository.

A temporary net10.0 console project with RedLock.net 2.3.2 and StackExchange.Redis 3.4.35 built cleanly using SDK 10.0.116. Two runs against five isolated Redis 8.2.11 containers used a two-second lease. Acquisition, contention, three automatic extensions and reacquisition after disposal succeeded. Deleting all keys led to recreation of all five. Replacing three tokens forced Conflicted (2/5). Removing the replacements returned the same handle to Acquired (5/5). This matches the [extension script](https://github.com/samcook/RedLock.net/blob/release-2.3.2/RedLockNet.SERedis/Lua/Extend.lua) and [timer](https://github.com/samcook/RedLock.net/blob/release-2.3.2/RedLockNet.SERedis/RedLock.cs#L301-L355).

These were isolated probes, not host integration tests or network failures. Polling can miss a transient loss. Repository integration, cancellation and outage behavior remain unverified.

---

### Session 056 — Issue #37 implementation and verification (2026-12-19)

Added the opt-in RedLock.net 2.3.2 adapter, validated settings, independent connections, isolated Compose profile and [operations guide](RedLockNet.md). RedisCluster remains the default. Manual renewal moved to a separate capability interface. Updated the Cluster probe callers. Detected loss is terminal and stops automatic renewal. Sampling cannot rule out unobserved gaps.

- `dotnet build src/Host/ECommerce.API --no-restore` passed with zero errors and warnings.
- API unit test filter `FullyQualifiedName~Lock|FullyQualifiedName~CachingServiceCollectionExtensionsTests` passed 22/22. The full API unit suite reported 239 passed, 14 failed and 21 skipped. A separate export of HEAD reported 228 passed, 14 failed and 21 skipped. The same 14 Storefront slug cases failed in both.
- `bash scripts/RedLockNet/verify.sh` passed on five isolated Redis 8.2.11 containers. Verified contention, tenant separation, automatic extension, replacement token protection, terminal detected loss, release, delayed write timeout and cancellation cleanup. Three live participants granted the lease. Two live participants failed and retained no partial keys.
- The isolated [Cluster lifecycle probe](RedisCluster.md#distributed-lock-lifecycle-check) passed all 13 checks. `python3 scripts/RedisClusterLocking/failover.py` reproduced both retained and lost leases after promotion as expected.
- Test projects were torn down. No deployment or production verification. Arbitrary partitions, process suspension and restart risks are documented analysis. OPEN-012 remains open.

---

### Session 057 — Direct invalidation prerequisites (2026-12-20)

The developer selected direct processing and immediate post-commit invalidation backed by transactional Outbox recovery. The current 23 command handlers target three keys. No tag is attached to these cached reads.

| Business changes (command names) | Owning key |
| --- | --- |
| UpdateProductDetails, ChangeProductSlug, AssignProductCategories, SetProductAttributes, AddVariant, AddProductMedia, ActivateProduct, ArchiveProduct, PublishProduct, UnpublishProduct | Catalog ProductCacheKeys.Detail(StoreId, ProductId) |
| CreateCategory, UpdateCategory, ChangeCategoryParent, ActivateCategory, DeactivateCategory | Catalog CategoryCacheKeys.Tree(StoreId) |
| UpdateStoreProfile, ChangeStoreSlug, PublishStore, UnpublishStore, ActivateStore, SuspendStore, ArchiveStore, DeletePendingStore | Store StoreCacheKeys.AdminStoreInfo(TenantId) |

Category assignment affects product details only. A valid empty category tree requires invalidation on creation. Store deletion must retain the tenant ID in the event. Store aggregate identity cannot substitute for that tenant ID.

The infrastructure interface IDistributedCacheInvalidator propagates publication errors and cancellation and rejects missing backplane configuration. Existing post-commit callers retain best-effort publication. The Redis integration test uses two service providers in one process and a standalone Redis container. It checks L2 removal, remote L1 eviction and isolation for the same product ID in another store.

Verification with dotnet test --no-restore passed 20 Catalog and 188 Store application unit tests before implementation, then 32 API caching tests and 9 Catalog cache integration tests. The first integration run failed on a single-hosted-service assumption and an existing Redis TTL assertion. The fixture now starts all registered hosted services. The unchanged TTL assertion passed on rerun and its intermittent failure remains unexplained.

### Session 058 — Integration contracts and direct receivers (2026-12-20)

The approved aggregate-based design uses three v1 contracts and 23 explicit change kinds. Two consumer identities share the existing generic RabbitMQ topology and failure router. The receivers validate envelope and payload identity, time at broker precision, change kind and required IDs. Invalid data triggers permanent failure routing. Invalidation failures propagate to the shared consumer. Both consumers default to disabled. See Architecture section 21.3 for configuration and bindings.

The API test project built with zero errors and warnings. All 37 focused caching tests passed. The full API suite reported 248 passed, 21 skipped and 14 failed. The same 14 StorefrontController failures reproduced on an isolated HEAD export. A temporary harness using isolated RabbitMQ 4.2.9 and Redis 8.2.11 containers verified a consumer on each queue and removal of all three target keys through the real publisher and receivers. This bypassed PostgreSQL and did not exercise retries, DLQ or process crashes.

### Session 059 — Transactional producers and recovery verification (2026-12-20)

Catalog and Store now stage module-specific facts through DomainEventOutboxDbContext and use separate typed publishers, database migrations and shared claim workers. Catalog combines repeated field changes of the same kind per aggregate within a save. Store deletion retains both identifiers. Immediate key removal logs expected Redis errors after commit. The durable receiver still propagates failures. No tag invalidation is needed for the three current representations.

The additive migrations were applied to isolated PostgreSQL databases. EF reported no pending model changes for either module. No persistent developer or production database was migrated. Both consumers and both publisher workers default to disabled. The migrations are required even when processing is disabled. See Architecture section 21.7 for staged activation, backlog handling and rollback.

| Verification | Result |
| --- | --- |
| dotnet build ECommerce.slnx -p:NuGetAudit=false | 0 errors, 0 warnings |
| Catalog application and infrastructure | 20 unit and 16 integration tests passed |
| Store application, domain and infrastructure | 188 application, 200 domain and 6 integration tests passed |
| BuildingBlocks RabbitMQ integration | 11 passed |
| Host cache tests | 38 passed, included in the API unit total |
| Host API unit suite | 249 passed, 21 skipped, 14 failed. All 14 failure names match the isolated HEAD StorefrontController baseline from Session 058. |
| Host API integration | 1 passed with PostgreSQL 16, RabbitMQ 4.2.9 and Redis 8.2.11 |
| git diff --check | Passed |

The module tests cover all 23 change kinds. The Host test applies both migration histories, verifies rollback of both business state and event rows, recovers an expired claim, runs the production processors and direct consumers, and checks L2 and remote L1 eviction with independent service providers. A controlled timeout exercises real broker retry and retry exhaustion to the DLQ. A blocked factory demonstrates the refill race, followed by eviction through a delayed older event. The test also replays a duplicate delivery. These checks do not guarantee exactly-once delivery or prevent stale repopulation.

A temporary multi-process harness additionally killed an isolated Catalog writer after commit and before removal. The independent reader verified stale L1 and L2 were present before starting the publisher worker. A separate consumer removed the keys and the reader fetched the updated PostgreSQL value. This exercised standalone Redis and separate .NET processes on one Docker host. Cluster failover, production load and deployment were outside this run.

### Session 060 — Rate limiting contracts and startup validation

**Issue #40.** Added the provider-independent limiter contracts and typed policy configuration. Endpoints using the same policy and subject will share one bucket stored under one Redis key. The initial subject scopes are tenant, tenant user, and IP. Each enabled policy explicitly selects its failure mode.

The API registers the rate limiting options and their startup validator. Four focused MSTest cases passed using the production registration in an isolated Generic Host. Startup succeeded with the section missing and with a valid policy. It rejected enabled rate limiting without policies and reported all three field errors for an invalid policy. The failure tests observed the exceptions from `StartAsync()` before resolving any options. The standalone API build also passed with zero warnings and errors. Full API startup, request enforcement, and Redis Cluster behavior were outside this verification.

### Session 061 — Lua token bucket

**Issue #40.** Embedded the token bucket script in BuildingBlocks.Infrastructure. One Redis hash stores the fractional token balance and last refill timestamp. The script uses Redis server time to refill and consume one token atomically. Expiration is based on time to full capacity and rejection reports time to the next token. When the stored timestamp is ahead of server time, the script preserves it and adds the clock difference to the wait and expiration calculations.

The focused `TokenBucketScriptTests` integration test passed on standalone Redis 8.2.11. It covered concurrent burst requests, fractional refill, rejection wait, clock rollback handling through a seeded future timestamp, inactivity expiry, and recreation. Cluster routing, script invocation through `IRateLimiter`, and the HTTP pipeline remain unverified. The script rejects an expiration outside its exact integer range before writing to Redis. Align policy validation and .NET wait-duration bounds when integrating it.

### Session 062 — Redis limiter registration

**Issue #40.** The limiter validates the policy and subject before building a key and invoking the Lua script through the existing multiplexer. The API registers the limiter as a singleton when rate limiting and Redis are enabled. Startup validation reports enabled rate limiting with Redis disabled as a configuration error. The key builder uses the Host environment name.

Six focused MSTest cases passed in an isolated Generic Host. They cover disabled registration, valid and invalid options, the Redis configuration prerequisite, and singleton resolution with the existing connection registration. The connection is mocked for these DI tests. A separate standalone Redis check verified allowance, rejection with a retry duration, case-insensitive bucket sharing, invalid inputs, and cancellation before dispatch. Full API startup, HTTP enforcement, Redis outages, and Cluster routing remain unverified.

### Session 063 — Inventory HTTP pilot on Redis Cluster

**Issue #40.** Exercised the Inventory search action through the actual API and its JWT authorization, request context, rate limiting middleware, PostgreSQL query, and a disposable six-node Redis Cluster. The existing development cluster bootstrap refused to change the role of `redis-7004`. Its persistent state was preserved, and the test used an isolated cluster instead. Test JWTs were issued with an ephemeral issuer and signing key for the temporary API processes. The local identity service was outside this run.

With the shipped pilot policy of 20 tokens and 2 tokens per second, the authenticated search returned HTTP 200. A separate run temporarily set the capacity to 2 and the refill rate to 0.2 tokens per second. The same user received HTTP 200 twice, then HTTP 429 with `Retry-After: 5`. An unauthenticated request between the two successful requests returned HTTP 401 and did not consume the test user's allowance. A second authenticated user in the same tenant received HTTP 200 while the first user's bucket was empty. The first user received HTTP 200 again after the wait.

The temporary overrides and containers were removed, the workspace dependencies were returned to their stopped state, and the default `RateLimiting:Enabled` setting remains false. Multi-instance sharing, Redis outage handling, and failover were outside this run.

### Session 064 — Shared allowance, outages, and failover

**Issue #40.** Two API processes on separate loopback ports used the same disposable six-node Redis Cluster. With capacity 5 and a refill rate of 0.01 tokens per second, one request to each process succeeded before a 16-request concurrent burst. Three burst requests succeeded and 13 returned HTTP 429. Both instances returned a bounded `Retry-After` for the exhausted bucket. Separate tenants and users still received HTTP 200.

The test verified the exhausted bucket on the replica, killed its primary, and observed replica 7004 taking ownership from primary 7000. The fail-closed API returned HTTP 503 during the outage and both API processes again returned HTTP 429 for the replicated bucket after promotion. Promotion and application recovery took 7.2 seconds in the final run. Pausing all remaining Redis nodes returned HTTP 200 for `FailOpen` and HTTP 503 for `FailClosed`. Both instances returned HTTP 429 again after recovery.

Losing a different shard made still-connected Redis nodes return `CLUSTERDOWN`. The original code returned HTTP 500 for both policies. The limiter now maps that specific Redis error to `Unavailable` without retrying token consumption. The rerun returned HTTP 200 for `FailOpen` and HTTP 503 for `FailClosed`. Unexpected script errors still propagate.

**Verification.** The 14 focused API unit cases and both standalone Redis integration cases passed. The full API unit suite reported 263 passed, 21 skipped, and 14 failures in the previously documented storefront controller cases. The temporary API processes and Redis resources were removed. The tracked pilot remains disabled.

**Trade-offs.** Each evaluated request incurs one Redis round trip and sends the Lua script body. Redis executes the refill, consumption, and expiry update together on the bucket's slot owner. An idle bucket expires when it would have refilled, limiting idle-key accumulation. The failover test deliberately confirmed replication beforehand. Redis replication is asynchronous, so unreplicated writes can be lost and a promoted replica may restore previously consumed allowance. Timeouts can also leave the outcome uncertain. No production latency benchmark or strict failover enforcement guarantee was established.

### Session 065 — Duration validation and endpoint policy isolation

**Issue #40.** Startup validation rejects rate policies whose capacity and refill rate produce a full-refill duration outside the supported .NET duration range. The Lua script applies the same millisecond limit before writing the hash, including when a backwards clock adjustment adds to the wait. Tests cover extreme and near-limit configuration values and verify that an unsupported Lua duration does not create a bucket.

A repeatable HTTP integration test uses the production rate limiting registration, request context middleware, rate limiting middleware, and a standalone Redis container. It sets a fixed authenticated tenant and user in the test host. Once the first endpoint exhausts its policy, another endpoint with the same policy receives HTTP 429 and a positive `Retry-After`. An endpoint using a different policy still returns HTTP 200 and then exhausts its own bucket independently.

**Verification.** The API build had zero warnings and errors. All 17 focused unit cases and all 3 rate limiting integration tests passed. The final two-API Cluster run again verified shared capacity, tenant and user isolation, outage and recovery behavior, and HTTP 200 and 503 for the respective failure policies on `CLUSTERDOWN`. The test observed promotion and application recovery in 9.0 seconds for the replicated bucket. The full API unit suite reported 266 passed, 21 skipped, and the same 14 documented Storefront failures. Temporary containers and volumes were removed. The default pilot remains disabled.

### Session 066 — API-wide rate limiting policies

Extended the merged #40 pilot to API controllers. Tenant users share a default
bucket per tenant and user. Anonymous traffic and authenticated callers
without a tenant-user pair use separate IP policies. Inventory search retains
its own limit. Login and registration, session operations, webhooks, checkout
callbacks, and internal integrations have explicit policies. Health checks
and documentation remain outside the controller defaults. The API validates
required policy scopes at startup and accepts one forwarded IP hop from
explicitly configured proxy addresses. The Redis-enabled development workspace
enables the rollout. The base configuration retains an opt-in feature flag.
See the [policy values and rollout settings](Architecture.md#204-rate-limit-scope).

**Verification.** The API build passed with zero warnings and errors. All 19
focused unit cases and all 4 Redis integration tests passed. The HTTP integration
test exercised real MVC endpoints, default policy sharing, explicit policy
isolation, trusted forwarded addresses, rejection of forwarded addresses from
an untrusted peer, tenant isolation, and health check bypass. The full API unit
suite reported 268 passed, 21 skipped, and the same 14 Storefront failures.
Workspace and production Compose configurations parsed successfully. No shared
environment was activated, and the rollout thresholds have not been calibrated
against shared-environment traffic.

## 9. Next Action

Before activating the API-wide rate limiting rollout in a shared environment,
configure Redis and the actual proxy addresses, then validate the policy
thresholds against representative client and provider traffic.

Review #39 and the rollout sequence before activation. Monitor pending and failed messages. The stale factory mitigation and receiver-side tag support remain deferred under #35. No GitHub workflow changes were made.

### Store information dependency mapping

The tenant-admin endpoint uses the signed-in tenant's GUID. Only `GetAdminStoreInfoQuery` caches the response. On a miss it delegates to `GetStoreByTenantIdQuery`, which also serves authentication, payment callbacks, and a super-admin lookup. The current response can include unpublished and pending stores.

- `UpdateStoreProfile` changes branding, profile details, and storefront and authentication page media fields.
- `ChangeStoreSlug` changes the slug.
- `PublishStore` and `UnpublishStore` change publication.
- `ActivateStore` changes status. `SuspendStore` and `ArchiveStore` change both status and publication.
- `DeletePendingStore` removes a pending store, so it must invalidate any cached response after a successful delete.
- `ProvisionStoreForTenant` creates an unpublished pending store. It must clear a cached miss if negative caching is enabled for this lookup.

The subscription completion callback uses `ActivateStore` and `PublishStore` on success and `DeletePendingStore` on failure. The code review found no independent Store writer outside these command handlers. The media upload endpoint stores files and returns their URLs. Profile updates persist the URLs included in the response.

---

## 10. Session Handover Template

Use the following structure when recording a new implementation session in the session history.

```markdown
### Session XXX — Short Description

**Date:** YYYY-MM-DD

**Issue:** #XX

**Tasks:**
- Task ID and description

**Completed:**
- Verified implementation details

**Changed Files:**
- Important file paths and their purposes

**Architectural Decisions:**
- Approved decisions or references to decision IDs

**Verification:**
- Command
- Actual result

**Remaining Work:**
- Incomplete tasks

**Known Issues:**
- Unresolved issues or references

**Next Action:**
- Recommended next task
```

Avoid duplicating information already available in Architecture.md, ImplementationPlan.md, or GitHub Issues.

---

## 11. Related Documentation

- [Repository Development Rules](../../AGENTS.md)
- [Distributed Caching Architecture](Architecture.md)
- [Implementation Plan](ImplementationPlan.md)
- [Repository README](../../README.md)
- [GitHub Issues](https://github.com/gorkemkayas/modular-saas-ecommerce/issues)

---

This document is a living implementation record.

Keep it accurate, concise, and consistent with verified repository behavior.
