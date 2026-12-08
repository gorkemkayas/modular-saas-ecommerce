# AGENTS.md

## Project Overview

This repository is a modular monolith, multi-tenant e-commerce backend built with ASP.NET Core.

Architecture and design principles:

- Modular Monolith
- Domain-Driven Design (DDD)
- Clean Architecture
- CQRS
- MediatR
- EF Core
- PostgreSQL
- Event-Driven Architecture
- Transactional Outbox and Inbox
- Reliable Messaging with RabbitMQ

This codebase is intended to be portfolio-grade and industry-style.

Prefer maintainable, explicit, reliable, and professional code over shortcuts.

---

## Communication Preferences

- Communicate with the developer in Turkish.
- Write source code, identifiers, code comments, commit messages, and technical documentation in English.
- Keep explanations clear, structured, and technically accurate.
- Explain consequential architectural decisions and their trade-offs.
- Clearly distinguish verified facts from assumptions and recommendations.
- Do not claim that an implementation or verification has succeeded unless it has actually been completed.

---

## Instruction Scope

This file defines repository-wide development rules.

Before working within a specific module or directory:

- Inspect applicable nested `AGENTS.md` files.
- Follow module-specific rules in addition to repository-wide rules.
- More specific instructions apply within their respective directory scope.
- Report conflicts between applicable instructions before making consequential architectural changes.

---

## Repository Structure

Follow the existing repository organization.

- `src/Modules/` — Business modules
- `src/BuildingBlocks/` — Shared architectural and infrastructure components
- `src/Host/` — Application hosts and composition roots
- `frontend/` — Web application
- `docs/` — Architecture, implementation, and operational documentation
- `infra/` — Infrastructure and deployment configuration
- `scripts/` — Development and operational scripts

Module-related projects must be created under `src/Modules/`.

Do not create module projects under a separate repository-root `Modules/` directory.

Inspect the existing directory structure before creating new files, directories, or projects.

---

## Documentation and Sources of Truth

Repository documentation is part of the development process.

Before implementing a feature:

1. Read this file.
2. Read applicable module-specific `AGENTS.md` files.
3. Inspect the repository README where relevant.
4. Read relevant architecture and implementation documentation.
5. Inspect the assigned GitHub issue if applicable.
6. Inspect the current implementation and existing tests.

### Documentation Responsibilities

| Resource | Responsibility |
| --- | --- |
| AGENTS.md | Repository-wide development rules |
| Nested AGENTS.md files | Directory-specific and module-specific rules |
| README.md | Project overview and verified capabilities |
| Architecture documents | Architectural direction, decisions, and constraints |
| Implementation plans | Implementation sequence, dependencies, and technical guidance |
| GitHub Issues | Feature scope, tasks, and acceptance criteria |
| GitHub Projects | Assignment and workflow status |
| Progress documents | Technical progress, verification, and session continuity |
| Source code and tests | Actual implemented and verified behavior |

Historical design documents may describe earlier stages of development.

Do not assume that every documented proposal has been implemented.

If documentation conflicts with the current implementation:

- Identify the discrepancy.
- Determine whether it affects the assigned task.
- Report consequential conflicts.
- Do not silently change architecture or business behavior to resolve a documentation inconsistency.

If required documentation or issue details are unavailable, report the limitation instead of inventing requirements.

---

## Core Architecture Rules

### Module Boundaries

- Respect module boundaries at all times.
- Do not create tight coupling between modules.
- Do not directly reach into another module's internals unless an existing integration pattern already allows it.
- Prefer module APIs, contracts, application abstractions, or integration/event-based communication when needed.
- Each module remains responsible for its own business data and invariants.
- Do not introduce shared business logic into BuildingBlocks merely to avoid duplication.
- BuildingBlocks should contain genuinely reusable architectural and infrastructure mechanisms.

### Layer Boundaries

Follow the existing architectural layering:

- **Domain** → business rules, invariants, entities, value objects, domain services, repository abstractions
- **Application** → use cases, commands, queries, handlers, orchestration, validation
- **Infrastructure** → EF Core, persistence, external services, repository implementations, integrations
- **API / Host** → controllers, HTTP endpoints, dependency injection wiring, middleware, composition root

Do not move responsibilities to the wrong layer.

Preserve dependency direction and avoid introducing circular project references.

---

## Domain Rules

- Keep Domain pure.
- Do not introduce infrastructure concerns into Domain.
- Do not inject EF Core, database, HTTP, Redis, RabbitMQ clients, or framework-specific logic into Domain entities.
- Business invariants should be protected inside aggregates and domain methods.
- Child entities should be controlled through their aggregate root.
- Prefer meaningful Value Objects where they improve correctness and clarity.
- Avoid anemic domain models.
- Domain events should represent meaningful business facts.
- Domain aggregates must not directly publish integration events or communicate with external infrastructure.

---

## Application Rules

- Application layer should orchestrate use cases, not become a dumping ground for business logic.
- Use CQRS consistently where it already exists.
- Commands and Queries must stay separated.
- Handlers should remain focused and cohesive.
- Validation should be explicit.
- Uniqueness checks and repository-backed existence checks may be handled in Application when they require persistence access.
- Use application-facing abstractions when external infrastructure dependencies require separation.
- Avoid exposing provider-specific implementation types through application abstractions.
- Do not weaken existing authorization, validation, or business consistency guarantees when introducing infrastructure optimizations.

---

## Infrastructure Rules

- EF Core configurations belong in Infrastructure.
- Repository implementations belong in Infrastructure.
- Keep persistence concerns out of Domain and Application unless there is an intentional abstraction already in place.
- Follow existing DbContext and module registration patterns.
- Follow existing dependency injection and Options binding conventions.
- Validate configuration where appropriate.
- Manage external connections according to their intended lifecycles.
- Avoid creating expensive infrastructure connections per request.
- Keep provider-specific implementation details within appropriate infrastructure boundaries.
- Reuse existing infrastructure mechanisms before introducing alternatives.

---

## Multi-Tenancy and Security

Tenant and store isolation are mandatory correctness requirements.

- Preserve existing authentication and authorization mechanisms.
- Validate tenant and store ownership before accessing scoped business data.
- Do not trust unvalidated tenant identifiers supplied by clients.
- Do not assume that TenantId, StoreId, Store aggregate identity, and public store slug are interchangeable.
- Inspect the actual identity model of the affected use case.
- Preserve tenant isolation in database queries, cache keys, integration events, background services, and distributed coordination mechanisms.
- Do not use cached data to bypass required authorization or ownership checks.
- Do not expose credentials, tokens, connection strings, or sensitive business data.
- Do not commit production secrets.
- Avoid logging sensitive information.
- Consider tenant isolation when writing automated tests.

Report potential cross-tenant data exposure as a correctness issue rather than treating it as a minor implementation detail.

---

## Reliability and Distributed Systems

When working with external infrastructure, messaging, caching, or distributed coordination:

- Consider partial failures.
- Respect cancellation tokens where applicable.
- Use bounded operation timeouts.
- Avoid unbounded retries and waiting.
- Apply retry policies only when appropriate.
- Consider whether retrying an uncertain operation can duplicate side effects.
- Use exponential backoff and jitter where justified.
- Design retryable operations to be idempotent where required.
- Consider concurrency, duplicate execution, ordering, and process crashes.
- Preserve existing transaction boundaries.
- Do not assume that operations across independent systems share an atomic transaction.
- Distinguish eventual consistency from strong consistency.
- Do not claim exactly-once delivery or strict distributed mutual exclusion without established guarantees.
- Document significant reliability limitations.

Prefer established repository reliability mechanisms over introducing competing implementations.

---

## Messaging and Integration Events

Reuse the existing RabbitMQ, Outbox, and Inbox infrastructure when implementing reliable messaging.

- Preserve module ownership of business events and integration contracts.
- Persist business changes and corresponding Outbox records atomically when durable event publication is required.
- Do not publish committed business facts before their owning transaction succeeds.
- Follow existing publisher confirmation, consumer acknowledgement, retry, and dead-letter conventions.
- Preserve idempotency requirements.
- Consider duplicate and out-of-order message delivery.
- Reuse existing claim-based workers and lease mechanisms where appropriate.
- Do not introduce another general-purpose Outbox or Inbox engine without an approved architectural requirement.
- Do not move synchronous authoritative business operations to asynchronous messaging merely to increase event coverage.

Select acknowledgement and processing boundaries explicitly.

For durable Inbox processing, acknowledge broker delivery after durable receipt and track subsequent processing through the Inbox lifecycle.

For direct processing, acknowledge according to the established successful processing boundary.

Do not confuse these two models.

---

## Distributed Caching Initiative

The repository contains a dedicated distributed caching initiative.

The following documents define its architecture, implementation sequence, and current technical progress:

| Document | Purpose |
| --- | --- |
| [docs/caching/Architecture.md](docs/caching/Architecture.md) | Target architecture and technical constraints |
| [docs/caching/ImplementationPlan.md](docs/caching/ImplementationPlan.md) | Implementation phases, dependencies, tasks, and acceptance criteria |
| [docs/caching/Progress.md](docs/caching/Progress.md) | Technical progress, decisions, verification results, and session handover |

### Required Reading

Before implementing any caching-related task:

1. Read `docs/caching/Architecture.md`.
2. Read the relevant phase of `docs/caching/ImplementationPlan.md`.
3. Read `docs/caching/Progress.md`.
4. Read the assigned GitHub issue and its acceptance criteria.
5. Inspect relevant existing source code and tests.
6. Verify required dependencies and prerequisites.

### Implementation Scope

The caching initiative is organized around GitHub Issues #30–#42.

The detailed implementation roadmap is maintained in `ImplementationPlan.md`.

- Implement only the explicitly assigned issue or task.
- Do not implement later phases prematurely.
- Do not introduce infrastructure merely because it appears in the target architecture.
- Preserve approved architectural decisions.
- Do not silently finalize consequential open design questions.
- Report conflicts between architecture, issue requirements, and implementation capabilities.
- Obtain approval before expanding the assigned scope.

### Caching-Specific Constraints

- PostgreSQL remains the authoritative source of business data.
- Preserve module ownership and tenant isolation.
- Keep Redis and HybridCache implementation details outside Domain.
- Use existing HybridCache functionality before recreating it.
- Reuse existing RabbitMQ and transactional messaging infrastructure.
- Preserve authoritative business checks for correctness-critical operations.
- Do not replace existing business concurrency controls with Redis-based locking without explicit architectural approval.
- Do not assume Redis Pub/Sub provides durable delivery.
- Do not assume Redis Cluster failover guarantees zero data loss.
- Do not introduce unverified caching consistency guarantees.

Detailed caching policies, algorithms, infrastructure requirements, and failure-handling strategies belong in `docs/caching/Architecture.md`.

### Progress Updates

After each meaningful caching implementation session:

- Update `docs/caching/Progress.md`.
- Record implemented tasks.
- Record approved decisions.
- Record actual verification results.
- Record unresolved issues and limitations.
- Update the recommended next action.

Update `Architecture.md` when approved architectural decisions change.

Update `ImplementationPlan.md` only when approved task scope, dependencies, or implementation requirements change.

Do not mark unverified implementation as completed.

Do not modify GitHub Issues or GitHub Project workflow status without authorization.

---

## Coding Style

- Prefer explicit, readable code over clever abstractions.
- Reuse existing project patterns before introducing new ones.
- Do not introduce unnecessary abstractions, base classes, helpers, or utility layers.
- Do not introduce new libraries unless there is a clear need.
- Avoid overengineering.
- Keep files cohesive and responsibilities clear.
- Use clear naming and consistent conventions.
- Prefer asynchronous APIs for I/O-bound operations where appropriate.
- Avoid blocking asynchronous execution unnecessarily.
- Follow existing nullable reference type conventions.
- Handle errors explicitly.
- Do not silently swallow unexpected exceptions.
- Avoid unnecessary comments that merely restate the code.
- Explain non-obvious constraints and technical decisions where useful.

---

## Mapping

- Prefer explicit/manual mapping unless the project already uses a mapping approach in that area.
- Do not introduce AutoMapper or similar tools unless explicitly requested.

---

## Refactoring Rules

- Do not refactor unrelated code.
- Do not rename or move files unless necessary for the requested task.
- Keep changes scoped to the requested feature or bug.
- If you notice architectural issues outside the requested scope, mention them briefly instead of silently refactoring large areas.
- Preserve existing public contracts unless changing them is explicitly required.
- Do not introduce unrelated formatting changes.
- Do not overwrite or revert existing developer changes.
- Inspect the working tree before making changes.
- Avoid destructive Git operations.

---

## Dependency Management

Before introducing a new package, framework, or infrastructure dependency:

- Verify that existing dependencies cannot reasonably satisfy the requirement.
- Identify the concrete implementation need.
- Check compatibility with the current runtime and architecture.
- Follow existing package management conventions.
- Prefer maintained and stable dependencies.
- Avoid duplicate libraries providing equivalent functionality.

Consequential dependency or infrastructure changes outside the assigned scope require approval.

---

## Task Management

GitHub Issues and GitHub Projects are used for development planning and workflow management.

### Project Workflow

| Status | Meaning |
| --- | --- |
| Backlog | Work is not yet ready for implementation |
| Ready | Work is sufficiently defined and ready to start |
| In Progress | Implementation is ongoing |
| In Review | Implementation is ready for review |
| Done | Acceptance criteria are satisfied and changes are approved |

### Task Execution

- Identify the assigned issue or task.
- Read its scope and acceptance criteria.
- Verify required prerequisites.
- Keep implementation focused on that task.
- Do not automatically proceed to the next task.
- Do not silently expand requirements.
- Record incomplete work and blockers.
- Treat technical verification and final developer approval as separate concerns.

A task is not complete merely because code has been generated.

Do not automatically close issues, change project statuses, or mark GitHub checklists complete without authorization.

---

## Git and Pull Request Conventions

### Branch Naming

Follow existing repository branch conventions.

When no other convention has been established, prefer descriptive issue-specific branch names.

Examples:

```text
feat/30-redis-cluster-infrastructure
feat/31-shared-caching-infrastructure
fix/35-backplane-reconnection
docs/37-redlock-limitations
test/42-caching-benchmarks
```

### Conventional Commits

Use Conventional Commits when preparing commit messages.

Format:

```text
<type>(<scope>): <description>
```

Supported types include:

| Type | Purpose |
| --- | --- |
| feat | New functionality |
| fix | Bug fix |
| refactor | Code restructuring without intended behavior changes |
| test | Test additions or improvements |
| docs | Documentation changes |
| chore | Maintenance work |
| perf | Performance improvements |
| build | Build system or dependency changes |
| ci | Continuous integration changes |

Examples:

```text
feat(cache): integrate HybridCache with Redis
feat(redis): configure Redis Cluster infrastructure
fix(backplane): recover subscriptions after reconnect
test(cache): verify tenant isolation
docs(caching): document failover limitations
```

Keep commit messages concise, descriptive, and in English.

### Pull Requests

When preparing a pull request:

- Follow the repository pull request template if available.
- Reference the relevant GitHub issue.
- Describe the motivation and implementation.
- Document important technical decisions.
- Identify configuration or migration requirements.
- Include actual verification results.
- Document remaining limitations.
- Keep the pull request focused on the assigned scope.

### Git Authorization

Unless explicitly authorized:

- Do not create or switch branches.
- Do not commit changes.
- Do not push changes.
- Do not create or merge pull requests.
- Do not delete branches.
- Do not close GitHub issues.
- Do not modify GitHub Project statuses.
- Do not rewrite Git history.

Never use destructive Git operations against developer changes.

---

## Database and Infrastructure Safety

When modifying database or infrastructure configuration:

- Preserve existing module database ownership.
- Inspect existing migrations and persistence conventions.
- Prefer additive migrations where appropriate.
- Do not modify previously applied migrations without an explicitly approved reason.
- Do not delete existing business data.
- Do not execute destructive database commands without authorization.
- Do not reset persistent volumes without authorization.
- Do not execute load tests or failure injection against production.
- Do not deploy infrastructure or application changes without authorization.
- Document migration, configuration, and rollback requirements where applicable.

Use isolated development or test infrastructure for destructive experiments and failure scenarios.

---

## Testing and Verification

Testing is part of implementation, not a separate optional activity.

Follow existing MSTest, mocking, and Testcontainers conventions.

Before finishing a task, when possible:

1. Build the relevant project or solution.
2. Run relevant unit tests.
3. Run relevant integration tests.
4. Check for obvious compile-time and runtime issues.
5. Verify the assigned acceptance criteria.
6. Review the changes for unintended regressions.
7. Summarize clearly:
   - Which files changed.
   - Why they changed.
   - Which tests were executed.
   - What the actual verification results were.
   - Any assumptions made.
   - Any remaining issues.

### Testing Principles

- Add or update tests for meaningful behavior changes.
- Prefer focused tests that verify actual requirements.
- Use real provider infrastructure when behavior depends on provider-specific semantics.
- Do not rely exclusively on mocks to establish distributed systems guarantees.
- Consider failure scenarios and concurrency where relevant.
- Verify tenant isolation when scoped data is involved.
- Preserve existing business invariants.
- Do not weaken or remove existing tests merely to make a new implementation pass.
- Do not modify unrelated tests.

### Verification Limitations

If builds or tests cannot be executed:

- Explain the reason.
- Identify which behavior remains unverified.
- Do not report unexecuted tests as successful.
- Do not mark the task as fully verified.

Distinguish between:

- Code implemented.
- Build verified.
- Unit tests verified.
- Integration tests verified.
- Distributed behavior verified.
- Production behavior verified.

These are different verification levels.

---

## Definition of Done

A task is technically complete when:

- The assigned scope has been implemented.
- Applicable architectural rules are preserved.
- Relevant acceptance criteria are satisfied.
- Existing business behavior remains correct.
- Relevant tests have been added or updated.
- Required builds and tests have been executed successfully.
- Configuration and operational requirements are documented where applicable.
- Consequential decisions and assumptions are recorded.
- Relevant progress documentation is updated.
- Remaining limitations are reported.

If required verification is incomplete, classify the implementation as unverified rather than fully complete.

Final approval, issue closure, and pull request merging remain separate developer-controlled actions.

---

## Working Style

When implementing a task:

1. First understand the local module and existing conventions.
2. Read relevant documentation and task requirements.
3. Follow existing structure before inventing a new one.
4. Identify architectural constraints and dependencies.
5. Keep the solution simple and aligned with the current architecture.
6. Prefer production-appropriate code over demo-style shortcuts.
7. Implement only the requested scope.
8. Verify the implementation.
9. Update relevant documentation.
10. Report results and remaining limitations.

If the task is ambiguous, prefer the most conservative architecture-aligned solution for minor, reversible decisions.

For consequential ambiguity affecting architecture, security, business correctness, public contracts, data integrity, or assigned scope, explain the options and request a decision.

Do not introduce major architectural changes based on unsupported assumptions.

---

## Implementation Workflow

### Step 1 — Understand

Inspect applicable instructions, documentation, existing implementation, tests, and task requirements.

### Step 2 — Plan

For non-trivial tasks, briefly identify:

- Affected components.
- Proposed implementation approach.
- Existing mechanisms that can be reused.
- Dependencies.
- Architectural risks.
- Verification strategy.

### Step 3 — Implement

Execute the assigned task while preserving repository conventions and architectural boundaries.

### Step 4 — Verify

Execute relevant builds, tests, and acceptance criteria checks.

### Step 5 — Document

Update affected documentation and initiative-specific progress records.

### Step 6 — Report

Summarize actual changes, verification results, decisions, limitations, and recommended next actions.

Stop after completing the assigned scope.

Do not automatically continue to another issue or implementation phase.

---

## Implementation Report

After completing a non-trivial implementation task, use the following reporting structure where appropriate:

```markdown
## Task

Assigned issue or task identifier.

## Implementation Summary

Describe the implemented functionality.

## Changed Files

List important changed files and explain their responsibilities.

## Architectural Decisions

Describe approved decisions and significant assumptions.

## Verification

List executed commands and their actual results.

## Acceptance Criteria

Identify satisfied, pending, and unverified requirements.

## Known Limitations

Describe remaining risks, blockers, or unsupported scenarios.

## Documentation Updates

Identify updated documentation and progress records.

## Next Action

Identify the recommended next task without implementing it.
```

Keep reports proportional to the size and complexity of the task.

---

## Final Principles

- Correctness before optimization.
- Security before convenience.
- Reliability before unsupported guarantees.
- Explicit design before unnecessary abstraction.
- Existing architecture before speculative redesign.
- Verified behavior before assumptions.
- Maintainability before shortcuts.
- Assigned scope before unrelated improvements.

The goal is to evolve the repository incrementally while preserving architectural quality, business correctness, and operational reliability.