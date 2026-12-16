<div align="center">

# Modular SaaS E-Commerce

**A multi-tenant commerce platform with a storefront for customers and a dashboard for merchants.**

ASP.NET Core · Next.js · PostgreSQL · RabbitMQ · HybridCache · Redis Cluster

![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)
![Next.js](https://img.shields.io/badge/Next.js-16-111827?style=flat-square)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?style=flat-square)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-4-FF6600?style=flat-square)
![Architecture](https://img.shields.io/badge/Architecture-Modular_Monolith-0F766E?style=flat-square)
![Status](https://img.shields.io/badge/Status-Active_Development-CA8A04?style=flat-square)

[Quick start](#quick-start) · [Modules](#business-modules) · [Architecture](#architecture) · [Messaging](#reliable-messaging) · [Caching](#caching) · [Local setup](#local-development) · [Tests](#testing) · [Guides](#documentation)

<img src="docs/assets/platform-overview.svg" alt="Platform overview: storefront and merchant dashboard connect to an ASP.NET Core host with ten business modules, PostgreSQL, RabbitMQ, and external provider adapters." width="1200">

</div>

A merchant can configure a store, publish products, set prices and manage stock.
Customers browse by store slug, check out and follow their orders through payment
and delivery. The [Next.js application](frontend/app) serves both experiences.

The backend is a **modular monolith**. Ten business modules run in one
[ASP.NET Core host](src/Host/ECommerce.API/Program.cs). Each owns its PostgreSQL
data and EF Core migrations. Checkout uses direct module calls for decisions
that need an immediate answer. RabbitMQ carries committed business events to
other modules, including fulfillment updates, reservation releases and email.

## Quick start

Choose a starting point based on what you want to explore.

| Goal | Start here | What you need |
| --- | --- | --- |
| Build and inspect the code | Commands below | .NET 10 SDK, Node.js 22 and npm |
| Run the full test suite | [Testing](#testing) | .NET 10 SDK and Docker with Linux containers |
| Run the API and web app on your machine | [Local development](#local-development) | PostgreSQL, RabbitMQ, EF Core tools and development settings |
| Run the container workspace | [Workspace guide](docs/DevelopmentWorkspace.md) | Docker Compose, private settings and the API user secrets directory |
| Trace a purchase in code | [Checkout and fulfillment](#checkout-and-fulfillment) | Start with the Order command handler |

```sh
git clone https://github.com/gorkemkayas/modular-saas-ecommerce.git
cd modular-saas-ecommerce
dotnet build ECommerce.slnx
npm --prefix frontend ci
npm --prefix frontend run build
```

The build does not require a running commerce database or identity server.
**Sign-in and onboarding require a compatible AuthService** maintained in a
separate repository. The [local identity profile](docs/DevelopmentWorkspace.md#local-identity-service)
can build a sibling checkout. You can also connect to an existing service.

## Technology

| Area | Stack |
| --- | --- |
| API | C#, .NET 10, ASP.NET Core controllers, JWT, OpenAPI, Scalar, Serilog |
| Application | Domain-driven design, Clean Architecture, CQRS and MediatR |
| Persistence | EF Core, Npgsql and module-owned PostgreSQL databases |
| Messaging | RabbitMQ, transactional Outbox and Inbox, .NET hosted services |
| Caching | HybridCache, StackExchange.Redis and Redis Cluster |
| Web | Next.js 16 App Router, React 19, TypeScript, Tailwind CSS 4 and Radix UI |
| Testing | MSTest, Moq, SQLite and Testcontainers |

## Product tour

| Route | What to try |
| --- | --- |
| `/` and `/store-register` | Explore the platform and register a store owner |
| `/{storeSlug}/admin` | Manage branding, catalog, pricing, inventory, orders, shipments and notifications |
| `/{storeSlug}/products` | Browse products, categories, brands and variants |
| `/{storeSlug}/cart` and `/{storeSlug}/checkout` | Review the browser-local cart and place an order |
| `/{storeSlug}/account` | Manage addresses, preferences and consents, then review orders and shipments |

A fresh installation has no complete demo storefront. To exercise checkout,
set up a store, publish a product, configure its price and available stock,
and enable a shipping carrier. Use a customer account with an address.
Choose development providers before testing payment or email flows.

## Business modules

| Module | Owns | Implemented examples |
| --- | --- | --- |
| [Store](src/Modules/Store) | Tenant-to-store mapping and storefront identity | Provisioning, slug availability, branding, publication, suspension |
| [Catalog](src/Modules/Catalog) | Products and catalog organization | Simple/variant products, SKU and slug value objects, attributes, categories, brands, media |
| [Customer](src/Modules/Customer) | Commerce customer profiles | Identity synchronization, addresses, preferences, consents, account lifecycle |
| [Pricing](src/Modules/Pricing) | Price lists and price resolution | Product/variant prices, currency, compare-at prices, priorities, default lists |
| [Order](src/Modules/Order) | Order lifecycle and purchase snapshots | Placement, cancellation, totals, payment/fulfillment state, domain events, Outbox |
| [Inventory](src/Modules/Inventory) | Stock availability and reservations | On-hand/reserved stock, reservation release/confirmation, stock movements, reorder thresholds |
| [Payment](src/Modules/Payment) | Commerce payment lifecycle | Checkout, authorization, capture, cancellation, refunds, attempts, callbacks/webhooks |
| [Shipment](src/Modules/Shipment) | Fulfillment and tracking | Carriers, shipment lines, packages, dispatch, delivery, exceptions, tracking history |
| [Notification](src/Modules/Notification) | Transactional communication | Templates, rendering, dispatch/attempt history, Resend integration, Inbox processing, retry/DLQ |
| [Subscription](src/Modules/Subscription) | SaaS plans and tenant subscriptions | Plan features/quotas, provisioning, subscription checkout, payment completion |

Subscription contracts expose feature and quota information. Existing checks
include storefront video access, price-list limits, and shipping-carrier limits.
Feature definitions do not imply that every listed feature already has a user flow.

## Architecture

```mermaid
flowchart LR
    Browser[Customer or merchant] --> Web[Next.js]
    Web -->|API proxy and server requests| Host
    Web -->|Owner registration| Auth[External AuthService]
    subgraph API[One ASP.NET Core process]
        Host[Controllers and request context] -->|MediatR| Modules[Ten business modules]
        Modules -->|Committed events| Outbox[Outbox workers]
        Inbox[Consumers and Inbox workers] --> Modules
    end
    Host -->|Identity integration| Auth
    Modules --> DB[(PostgreSQL per module)]
    Modules --> Cache[HybridCache L1]
    Cache -.-> Redis[(Optional Redis L2)]
    Outbox --> MQ[RabbitMQ]
    MQ --> Inbox
    Modules --> Providers[Payment and email providers]
    Host --> Media[Cloudinary]
```

### Code boundaries

| Layer | Responsibility | Example |
| --- | --- | --- |
| Host | HTTP endpoints, policies, middleware, dependency injection and error handling | [Controllers](src/Host/ECommerce.API/Controllers) |
| Application | CQRS commands, queries, handlers and orchestration | [Order use cases](src/Modules/Order/Order.Application/Orders) |
| Domain | Aggregate behavior, value objects, invariants and domain events | [Order aggregate](src/Modules/Order/Order.Domain/Entities/Order.cs) |
| Infrastructure | EF Core, repositories, provider adapters and workers | [Order persistence](src/Modules/Order/Order.Infrastructure/Persistence) |
| Contracts | Module APIs, DTOs and integration events exposed to other modules | [Order contracts](src/Modules/Order/Order.Contracts) |

[BuildingBlocks](src/BuildingBlocks) contains reusable mechanisms such as request
context, caching and messaging. Business rules stay in the owning modules.
Commands and queries have separate handlers and can use the same module database.

### Tenant and store context

The Next.js [route handlers](frontend/app/api) forward requests and manage
cookie-based sessions. The API validates JWT issuer, signature, lifetime and
the `tenant-api` audience before populating the request context.

- **Tenant** — [TenantContext](src/BuildingBlocks/BuildingBlocks.Infrastructure/Tenancy/TenantContext.cs)
  exposes an integer ID and its deterministic GUID representation.
- **Store** — the Store aggregate has its own ID and a tenant association.
  The admin store query looks up the store by tenant. Catalog management
  controllers use the tenant-derived GUID as their store scope.
- **Slug** — public routes use a human-readable address. A slug alone does
  not establish store ownership or publication status.

The database boundary separates modules. Tenant isolation also depends on
authorization and scoped reads and writes inside each module. See the
[known storefront issue](#known-limitations) before exposing public routes.

### Checkout and fulfillment

Follow [PlaceOrderCommandHandler](src/Modules/Order/Order.Application/Orders/Commands/PlaceOrder/PlaceOrderCommandHandler.cs)
and [CapturePaymentCommandHandler](src/Modules/Payment/Payment.Application/Payments/Commands/CapturePayment/CapturePaymentCommandHandler.cs)
to see where synchronous coordination ends.

```mermaid
sequenceDiagram
    actor Buyer
    participant Order
    participant Context as Customer / Catalog / Pricing / Shipment
    participant Stock as Inventory
    participant Payment
    participant Gateway as Payment provider
    participant Shipping as Shipment

    Buyer->>Order: Place order
    Order->>Context: Resolve customer, items, prices, carrier
    Context-->>Order: Purchase context
    Order->>Stock: Check availability and reserve stock
    Order->>Order: Persist order with snapshots
    alt Order persistence fails
        Order->>Stock: Attempt reservation release
    else Order persisted
        Order-->>Buyer: Order created
        Buyer->>Payment: Start / complete payment
        Payment->>Gateway: Execute provider operation
        Gateway-->>Payment: Payment outcome
        Payment->>Payment: Persist payment state
        opt Payment captured successfully
            Payment->>Order: Synchronize captured state
            Payment->>Stock: Confirm inventory deduction
            Payment->>Shipping: Ensure shipment exists
        end
    end
```

Order stores a snapshot of the purchase so later catalog and pricing changes
do not rewrite the purchase history. Module transactions commit independently.
If the order save fails after reservation, Order attempts a compensating release.
Later cancellation of a committed order follows the durable event path below.

## Reliable messaging

| Producer | Consumer | What changes |
| --- | --- | --- |
| Order, Payment and Shipment | Notification | [Ten email outcomes](docs/CommerceMessagingRollout.md) cover order confirmation and cancellation, payment status and shipment status |
| Shipment | Order | [Fulfillment events](docs/ShipmentOrderFulfillmentMessaging.md) update the order snapshot using per-order revisions |
| Order | Inventory | [Reservation cancellation](docs/OrderInventoryReservationCancellation.md) releases reserved stock after cancellation passes the payment checks |

Creating an unpaid order does not trigger a confirmation email. The first
successful authorization or capture can trigger confirmation. On cancellation,
Inventory and Notification consume separate events and can complete at different times.

```mermaid
sequenceDiagram
    participant O as Order
    participant DB as Order database
    participant W as Outbox worker
    participant R as RabbitMQ
    participant C as Notification consumer
    participant N as Notification database
    participant D as Dispatch worker
    participant P as Email provider
    O->>DB: Commit order change and Outbox records together
    W->>DB: Claim committed records with a lease
    W->>R: Publish order cancellation
    R-->>W: Publisher confirmation
    R->>C: Deliver event
    C->>N: Commit Inbox receipt by MessageId
    C-->>R: Acknowledge durable receipt
    Note over N: Inbox worker commits dispatch, delivery work and processed state
    D->>N: Claim queued delivery
    D->>P: Send outside the database transaction
    P-->>D: Return provider result
    D->>N: Persist outcome and attempt history
```

**What an acknowledgement means.** RabbitMQ can remove a delivery once the
consumer has durably recorded it. The email may still be pending. The Inbox
and dispatch workers own retries after that point.

- Outbox workers use publisher confirmations and persisted retry state.
  A crash after publication can cause redelivery. Consumers deduplicate by
  message ID and apply business-specific idempotency checks.
- Before durable receipt, transient failures use retry queues. Permanent
  failures and exhausted retries go to a dead-letter queue.
- PostgreSQL claims use expiring leases and ownership checks. Provider calls
  use a stable request and idempotency key with a bounded deduplication window.
  End-to-end delivery can produce duplicates.

See [broker topology and retries](docs/NotificationMessagingArchitecture.md)
and [dispatch recovery](docs/NotificationDispatchDelivery.md) for failure scenarios.

## Caching

PostgreSQL remains authoritative. Selected tenant-admin reads use
[HybridCacheService](src/BuildingBlocks/BuildingBlocks.Infrastructure/Caching/HybridCacheService.cs)
with in-process memory (L1) and optional Redis Cluster (L2).

| Admin read | Cache scope | L1 | L2 |
| --- | --- | ---: | ---: |
| [Product details](src/Modules/Catalog/Catalog.Application/Products/Queries/GetProductById/GetProductByIdQueryHandler.cs) | Store and product | 30 s | 5 min |
| [Category tree](src/Modules/Catalog/Catalog.Application/Categories/Queries/GetCategoryTree/GetCategoryTreeQueryHandler.cs) | Store | 1 min | 15 min |
| [Store information](src/Modules/Store/Store.Application/Stores/Queries/GetAdminStoreInfo/GetAdminStoreInfoQueryHandler.cs) | Tenant | 30 s | 5 min |

These are the [configured expiration limits](src/Host/ECommerce.API/appsettings.json).
The default jitter shortens both lifetimes by the same random fraction, up to
10%. [Keys](src/BuildingBlocks/BuildingBlocks.Application/Abstractions/Caching/CacheKey.cs)
include the environment, module, schema version and scope.

**After a write**, affected handlers remove cached entries. With Redis enabled,
the API publishes key or tag invalidations over Redis Pub/Sub. Receiving API
replicas evict the affected L1 entry for key notifications. Tag notifications
are published, and receiver-side tag eviction is pending. Pub/Sub has no
durable replay, so a replica that misses a notification can serve a cached value
until expiration. The [verification notes](docs/caching/Progress.md#session-035--end-to-end-key-invalidation-across-three-api-instances)
record the three-instance key invalidation results and remaining consistency limitations.

**Configuration.** Local API runs use L1 by default. The Docker workspace
enables Redis and starts six nodes. For other environments, supply
`Caching:Redis:Enabled`, reachable `Caching:Redis:Endpoints` and
`Caching:Redis:Password`. Cluster nodes advertise Docker service names.
Run clients on the [cluster network](docs/caching/RedisCluster.md) or provide
addresses reachable from the client.

## Repository layout

```text
.
├── src/
│   ├── BuildingBlocks/
│   │   ├── BuildingBlocks.Domain/
│   │   ├── BuildingBlocks.Application/
│   │   ├── BuildingBlocks.Infrastructure/
│   │   ├── BuildingBlocks.Messaging/
│   │   ├── BuildingBlocks.Messaging.RabbitMQ/
│   │   └── tests/
│   ├── Host/
│   │   ├── ECommerce.API/              # Main backend composition root
│   │   └── tests/ECommerce.API.UnitTests/
│   └── Modules/
│       ├── Catalog/   Customer/   Inventory/   Notification/   Order/
│       ├── Payment/   Pricing/    Shipment/    Store/          Subscription/
│       └── <Module>/
│           ├── <Module>.Domain/
│           ├── <Module>.Application/
│           ├── <Module>.Infrastructure/
│           ├── <Module>.Contracts/
│           └── tests/                  # Available for most modules
├── frontend/                           # Next.js application (npm)
├── infra/docker/
│   ├── compose/                        # Compose stacks and overrides
│   ├── nginx/
│   ├── postgres/
│   └── redis/
├── scripts/                            # Workspace, migration and verification tools
├── docs/                               # Architecture and deployment notes
└── ECommerce.slnx
```

Run Compose commands from the repository root with `--project-directory .`.
This keeps relative paths, build contexts and default project names stable
when using the files in [infra/docker/compose](infra/docker/compose).

| Compose file | Use |
| --- | --- |
| `development.yml` | Local RabbitMQ |
| `production.yml` | Database, broker, API, frontend and optional edge proxy |
| `workspace.yml` | [Development workspace](docs/DevelopmentWorkspace.md) with Redis Cluster |
| `backplane.yml` | Workspace override for multiple API replicas behind Nginx |
| `redis-cluster.yml` | [Standalone development cluster](docs/caching/RedisCluster.md) |
| `redis-cluster.test.yml` | Disposable override for the standalone cluster |
| `redis-app-network.yml` | Connect the production API stack to the external Redis development network |

## Local development

### Choose a runtime

| Setting | Native API and web | Docker workspace |
| --- | --- | --- |
| Start | Follow the steps below | Configure [private workspace settings](docs/DevelopmentWorkspace.md), then run `./scripts/workspace.sh` on Linux |
| Web | `https://localhost:3000` | `http://localhost:3000` |
| API | `https://localhost:7177` | `http://localhost:5241` |
| Database and broker | Local PostgreSQL and RabbitMQ from `development.yml` | PostgreSQL 18 and RabbitMQ containers |
| Cache | Memory by default | Memory and Redis Cluster |
| Email | Development selects Resend. The steps below switch it to Mock | Mock provider with dispatch worker disabled |

Choose one setup at a time. The API and web processes share host ports across
these modes. Keep credentials in user secrets or private environment files.
The [workspace guide](docs/DevelopmentWorkspace.md) covers Windows commands,
hot reload, identity settings and existing volumes.

### Native setup

Start in the cloned repository with PowerShell, .NET 10, Node.js 22, npm,
PostgreSQL 17 with `createdb` on your PATH, and Docker Compose. Use a local
PostgreSQL role that can create databases.

```powershell
dotnet restore ECommerce.slnx
dotnet dev-certs https --trust
dotnet ef --version
```

If the EF CLI is missing, install it with
`dotnet tool install --global dotnet-ef --version "10.*"`.

#### 1. Start RabbitMQ

```powershell
docker compose --project-directory . -f infra/docker/compose/development.yml up -d
```

This starts only RabbitMQ. The API connects on port 5672 and the management
UI is at [localhost:15672](http://localhost:15672). Set the API's
`Messaging:RabbitMq:Password` to match the local broker configuration.
The example below uses the [development defaults](infra/docker/compose/development.yml).

#### 2. Configure the ten module databases and identity

Keep the same PowerShell session through the migration step. Replace the example
values first. Skip `createdb` for databases that already exist.

```powershell
$apiProject = "src/Host/ECommerce.API/ECommerce.API.csproj"
$moduleNames = @(
    "Store", "Catalog", "Customer", "Pricing", "Inventory",
    "Notification", "Order", "Payment", "Shipment", "Subscription"
)
$databasePassword = "replace-with-your-local-postgres-password"

foreach ($module in $moduleNames) {
    $databaseName = "ecommerce_$($module.ToLowerInvariant())"
    createdb --host=localhost --port=5432 --username=postgres $databaseName
    if ($LASTEXITCODE -ne 0) { throw "Database creation failed for $module" }
    dotnet user-secrets set "Modules:$($module):Database:ConnectionString" "Host=localhost;Port=5432;Database=$databaseName;Username=postgres;Password=$databasePassword" --project $apiProject
}

dotnet user-secrets set "Jwt:Secret" "replace-with-the-auth-service-signing-secret-at-least-32-characters" --project $apiProject
dotnet user-secrets set "Jwt:Issuer" "https://your-auth-service.example" --project $apiProject
dotnet user-secrets set "AuthService:BaseUrl" "https://your-auth-service.example" --project $apiProject
dotnet user-secrets set "AuthService:ApiKey" "replace-with-your-auth-service-api-key" --project $apiProject
dotnet user-secrets set "ServiceTokens:ECommerce" "replace-with-your-internal-service-token" --project $apiProject
dotnet user-secrets set "Messaging:RabbitMq:Password" "ecommerce-dev" --project $apiProject
dotnet user-secrets set "Modules:Notification:Email:Provider" "Mock" --project $apiProject
dotnet user-secrets set "Frontend:BaseUrl" "https://localhost:3000" --project $apiProject
```

The identity service must issue tokens with the configured issuer/signing secret
and the `tenant-api` audience expected by the API. Configure the provider settings
for the flows you want to exercise.

| Flow | Additional configuration |
| --- | --- |
| Real email delivery | `Modules:Notification:Email:Provider=Resend`, API key, sender settings, webhook secret |
| Product/store media uploads | `CloudinaryMediaStorage:CloudName`, `ApiKey`, `ApiSecret` |
| Real commerce payments | `Modules:Payment:Gateway:Provider=Iyzico`, provider credentials/account setup, callback URL |
| Subscription checkout | `Modules:Subscription:Iyzico` credentials, base URL, callback URL |

The commerce payment gateway defaults to `Mock` in development. Subscription
checkout uses the Iyzico subscription adapter and requires its own configuration.

#### 3. Apply migrations

```powershell
foreach ($module in $moduleNames) {
    dotnet ef database update --project "src/Modules/$module/$module.Infrastructure" --startup-project $apiProject --context "$($module)DbContext" -- --environment Development
    if ($LASTEXITCODE -ne 0) { throw "Migration failed for $module" }
}
```

Apply migrations explicitly for a fresh installation. Startup handles selected
schema and seed tasks for Notification, Subscription and development Order
databases. Other modules still need their own migrations.

For a targeted Order and Shipment migration, the optional
[ShipmentMigrator](scripts/ShipmentMigrator) tool reads the API's appsettings
and development overrides. From the repository root, verify both targets
(`Modules__Order__Database__ConnectionString` and
`Modules__Shipment__Database__ConnectionString`) before running
`dotnet run --project scripts/ShipmentMigrator`. It applies Order first and
Shipment second, in separate databases. A Shipment failure leaves committed
Order migrations in place.

#### 4. Start the API and check the host

```powershell
dotnet run --project $apiProject --launch-profile https
```

Open [Scalar](https://localhost:7177/scalar/v1) or the
[OpenAPI document](https://localhost:7177/openapi/v1.json) in Development.
From another terminal, check the running API.

```powershell
Invoke-RestMethod https://localhost:7177/health/live
Invoke-RestMethod https://localhost:7177/api/storefront/stores
```

| Endpoint | What it verifies |
| --- | --- |
| `GET /health/live` | The process can serve HTTP. It skips dependency probes. |
| `GET /health/redis` | Registered only with Redis enabled. A timed Redis ping can return a degraded result. |
| `GET /api/storefront/stores` | Reads the public store list. A new installation may return an empty list. |
| `GET /api/stores/me` | Authenticated tenant administrator's store information |
| `GET /api/stores/me/categories/tree` | Tenant-scoped category tree |
| `GET /api/stores/me/products/{productId}` | Tenant-scoped product details by GUID |

#### 5. Start the web application

Create `frontend/.env.local` with local values. Keep the AuthService API key server-side.

```dotenv
NEXT_PUBLIC_API_BASE_URL=https://localhost:7177
NEXT_PUBLIC_DEFAULT_STORE_SLUG=your-published-store-slug
AUTH_SERVICE_BASE_URL=https://your-auth-service.example
AUTH_SERVICE_API_KEY=replace-with-your-auth-service-api-key
AUTH_SERVICE_STORE_OWNER_REGISTER_PATH=/api/v1/tenants/register
```

From the repository root in another terminal, run the web development server.

```powershell
npm --prefix frontend ci
npm --prefix frontend run dev
```

The development script uses HTTPS. Open `https://localhost:3000` and trust the
development certificate as needed. The Next.js server must also trust the API
certificate for server-side proxy requests.

### Troubleshooting

| Symptom | First check |
| --- | --- |
| API exits during startup | Check the host log, module connection strings, PostgreSQL permissions and applied migrations. |
| Public store list is empty | Verify that a store exists and meets publication requirements. |
| Sign-in fails | Check the AuthService URL, issuer, signing key and `tenant-api` audience on both sides. |
| Redis hostnames do not resolve | Check the Docker network. The development nodes advertise internal names such as `redis-7000`. |
| An event is acknowledged but email is pending | Inspect the Notification Inbox, dispatch worker switch and provider settings. The workspace disables dispatch. |
| Next.js cannot reach the API | Check the server-side API base URL and local certificate trust. A container's localhost refers to that container. |

## Testing

The solution contains 19 unit test projects and six integration test projects.
The latter include PostgreSQL, RabbitMQ and Redis scenarios. Start Docker
before running the full suite. The container-based tests create isolated resources.

```sh
dotnet build ECommerce.slnx
dotnet test ECommerce.slnx --no-build
```

To work on one area, run a project directly.

```sh
dotnet test src/Host/tests/ECommerce.API.UnitTests
dotnet test src/Modules/Catalog/tests/Catalog.Infrastructure.IntegrationTests
dotnet test src/BuildingBlocks/tests/BuildingBlocks.Messaging.RabbitMQ.IntegrationTests
```

The [Redis Cluster reliability lab](docs/caching/RedisClusterReliability.md)
exercises failover and slot movement on disposable infrastructure. For a
smaller check, run `bash scripts/CacheBackplaneSmoke/run.sh` on Linux with
Docker, Compose, OpenSSL and the .NET 10 SDK. It publishes one key and one tag
invalidation and compares the messages received by two subscribers.

### Known limitations

- **Storefront visibility** — the [controller](src/Host/ECommerce.API/Controllers/Store/StorefrontController.cs)
  uses `GetStoreBySlugQuery` for the storefront detail route. The
  [tests](src/Host/tests/ECommerce.API.UnitTests/Controllers/StorefrontControllerTests.cs)
  expect `GetPublishedStoreFrontBySlugQuery`, which checks publication and
  active status. Review this discrepancy before exposing the route publicly.
- **Verification snapshot** — on the code shared by `master` at `1152739`
  and `f4f0e98`, the solution built with zero warnings
  and errors. Of 963 tests, 928 passed, 21 were skipped and the 14 storefront
  tests above failed. All 170 integration tests passed. The Next.js production
  build passed with TypeScript build errors ignored by the existing
  [Next.js configuration](frontend/next.config.mjs).
- **Operational scope** — these checks do not establish production readiness,
  cross-replica L1 consistency or live payment and email delivery.

## Deployment

The [production stack](infra/docker/compose/production.yml) runs the API,
Next.js, PostgreSQL 17 and RabbitMQ. Add the `edge` profile for the bundled
HTTP-only Nginx proxy. Arrange TLS termination and external identity separately.

1. Copy [the environment template](.env.production.example) to a private
   `.env.production` file. Replace all placeholders and review provider and
   messaging worker settings.
2. Validate the rendered configuration without printing secrets.
3. Provision the ten module databases and apply the migrations for the target
   release before accepting traffic. The initialization script only creates
   databases on a fresh PostgreSQL volume.
4. Persist the Data Protection key ring so encrypted payment credentials
   remain readable after a restart. Review backups and rollback procedures.

The example environment file omits six variables referenced by Compose.
For Iyzico payments, configure `IYZICO_API_KEY` and `IYZICO_SECRET_KEY`.
For subscription checkout, configure `SUBSCRIPTION_IYZICO_API_KEY`,
`SUBSCRIPTION_IYZICO_SECRET_KEY`, `SUBSCRIPTION_IYZICO_BASE_URL` and
`SUBSCRIPTION_IYZICO_CALLBACK_URL`. Compose substitutes empty strings for
missing values even when configuration validation succeeds.

```sh
docker compose --project-directory . --env-file .env.production -f infra/docker/compose/production.yml config --quiet
```

See the [Docker guide](docs/DockerProductionGuide.md) and
[production runbook](docs/ProductionDeploymentRunbook.md) for startup and
operations. Check the current Compose definitions when using older examples.

## Documentation

| Topic | Guides |
| --- | --- |
| Development | [Container workspace](docs/DevelopmentWorkspace.md) · [Redis Cluster](docs/caching/RedisCluster.md) |
| Domain design | [Order](docs/OrderModuleDesign.md) · [Pricing](docs/PricingModuleDesign.md) · [Shipment](docs/ShipmentModuleDesign.md) · [Notification](docs/NotificationModuleDesign.md) |
| Cross-module workflows | [Commerce events](docs/CommerceMessagingRollout.md) · [Shipment to Order](docs/ShipmentOrderFulfillmentMessaging.md) · [Order to Inventory](docs/OrderInventoryReservationCancellation.md) |
| Delivery and recovery | [Messaging architecture](docs/NotificationMessagingArchitecture.md) · [Dispatch](docs/NotificationDispatchDelivery.md) · [Verification history](docs/Phase8MessagingVerification.md) |
| Caching | [Architecture](docs/caching/Architecture.md) · [Implementation plan](docs/caching/ImplementationPlan.md) · [Progress](docs/caching/Progress.md) · [Cluster experiments](docs/caching/RedisClusterReliability.md) |
| Operations | [Docker production guide](docs/DockerProductionGuide.md) · [Deployment runbook](docs/ProductionDeploymentRunbook.md) |

Design documents include proposals and historical decisions. For current runtime
behavior, start with the [composition root](src/Host/ECommerce.API/Program.cs),
the [module registrations](src/Host/ECommerce.API/Extensions) and the
[Compose files](infra/docker/compose).
