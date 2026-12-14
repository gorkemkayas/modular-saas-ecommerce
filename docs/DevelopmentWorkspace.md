# Container development workspace

Open the repository in Rider or your preferred editor on Linux or Windows.
Run Compose from the repository root against a Linux Docker Engine.
The workspace runs the Next.js development server, API, PostgreSQL, RabbitMQ
and the six-node Redis Cluster. Only the frontend (3000) and API (5241)
publish loopback ports. The API joins both the database/broker and Redis networks.

## Linux

Keep the workspace settings in `~/.config/ECommerceDev/workspace.env`
(mode 600). Set `ECOMMERCE_USER_SECRETS_ROOT` to the absolute path to
`~/.microsoft/usersecrets`. The mounted project directory must exist and
contain the API's development secrets. Keep existing passwords when migrating.

Start the full development session with `./scripts/workspace.sh`. For detached
operation or a status check, use `./scripts/workspace.sh up -d --build` or
`./scripts/workspace.sh ps -a`. The script also accepts `stop` and `logs`.
The equivalent commands for detached startup with a separate watch process are
shown below.

```bash
dc=(docker compose --project-directory . --env-file "$HOME/.config/ECommerceDev/workspace.env" -f infra/docker/compose/workspace.yml)
"${dc[@]}" config --quiet
"${dc[@]}" up -d --build
"${dc[@]}" watch --no-up ecommerce-frontend
```

Open `http://localhost:3000` or `http://localhost:5241/scalar/v1`. Leave
the watch command running while editing frontend files. It syncs source and
rebuilds the frontend image on npm dependency changes. The API watches its
read-only source bind mount independently. Stop the watcher with Ctrl+C and
use `"${dc[@]}" stop` to stop the containers while retaining data.

A fresh Linux Docker Engine has its own volumes. For a migration, restore
the workspace data before starting the application. Use the same PostgreSQL
major version, RabbitMQ node name, Redis node configuration and project
name as the source. Preserve all six Redis data directories, RabbitMQ data
and the API Data Protection key ring in addition to the module databases.
Restore only into empty targets and retain the source backup.

### Backplane override

To validate the multi-replica configuration without starting services, use
the same settings file and add the Nginx override after the workspace file:

```bash
"${dc[@]}" -f infra/docker/compose/backplane.yml config --quiet
```

## Windows

```powershell
$settings = Join-Path $env:LOCALAPPDATA 'ECommerceDev/workspace.env'
$dc = @('compose', '--project-directory', '.', '--env-file', $settings, '-f', 'infra/docker/compose/workspace.yml')
docker @dc config --quiet
docker @dc up -d
docker @dc logs -f ecommerce-api
```

On a new machine create the settings file outside the repository before running
Compose. Set `DEV_POSTGRES_PASSWORD` and `DEV_RABBIT_PASSWORD` to separate random
alphanumeric values. Keep these values stable for the lifetime of the database
and broker volumes. If the existing Redis cluster uses a custom password,
provide its original `REDIS_PASSWORD` to Compose. Configure the API project's
Windows .NET user secrets as described in the README. Only that project's
secrets directory is mounted into the API, read-only. Container connection
settings override the Windows database and broker addresses.

Visit `http://localhost:5241/scalar/v1`. Edit a C# file and save.
The SDK container watches the mounted source tree and hot reloads supported
changes or restarts the API. Linux build outputs and NuGet packages live on
Docker volumes. Use `docker @dc stop` to stop the workspace and retain data.
Starting it again uses the same volumes.

For frontend edits run `docker @dc watch --no-up ecommerce-frontend`.

## Local identity service

The `local-identity` profile builds the separate AuthService repository.
The verified revision is `cdf853b19ec9a0cff3edf74bdf9f09f603d89582`. Clone
`https://github.com/gorkemkayas/AuthService.git` into `../AuthService`, or set
`AUTH_SERVICE_SOURCE` to an existing checkout. The profile runs the API and its
own PostgreSQL 16 volume. New identity volumes receive the upstream development
seed. Historical identities require an AuthService database backup.

Set these entries in the private workspace environment file:

| Setting | Local value |
| --- | --- |
| `COMPOSE_PROFILES` | `local-identity` |
| `AuthService__BaseUrl`, `Jwt__Issuer` | `http://auth-api:8080` |
| `Jwt__Secret` | Random local signing key of at least 32 bytes |
| `ServiceTokens__ECommerce` | Random local service token |
| `DEV_AUTH_POSTGRES_PASSWORD` | Separate random alphanumeric database password |
| `AUTH_WORKSPACE_ENV_FILE` | Absolute path to the private identity environment file |

In the identity environment file (mode 600), set `Jwt__Issuer` and
`Jwt__Secret` to the same values as the commerce API and
`ECommerce__ServiceToken` to its `ServiceTokens__ECommerce` value.
Set `Seed__AdminPassword` to a strong development-only password. The identity
service runs migrations at startup. Its health endpoint is reachable at
`http://auth-api:8080/health` inside Compose. External SMTP delivery is
disabled for this workspace.

## External identity service

For an independently hosted AuthService, omit the local profile. Set `AuthService__BaseUrl`
in the private workspace settings to configure its reachable development URL
for both containers. Set `AUTH_SERVICE_API_KEY` there for the frontend registration
route and keep the API's key in user secrets. Alternatively, set the API URL
using the API's `AuthService:BaseUrl` user secret or a development Compose
override. An address using localhost inside the API refers to the API container.
For a Windows-hosted identity service provide an address reachable from Docker
and a certificate trusted by the container for that name. Outbound notification
dispatch is disabled on the imported data and the email provider is Mock.

## Import an existing Windows development database

Use PostgreSQL 18 client tools for a PostgreSQL 18 source. Stop application
writers while capturing all ten module databases. Create a custom-format
archive for each database in a private directory outside the repository.
Record checksums. For example, for one module:

```powershell
pg_dump -h localhost -U postgres -d ecommerce_store -Fc -f "$backupDir/Store.dump"
pg_restore -l "$backupDir/Store.dump"
```

Start only `ecommerce-db` first. The entrypoint creates the ten module databases
on first initialization. Restore into empty databases before starting the API
and its migration, seed and messaging workers. The example below assumes the
target has been checked for existing tables.

```powershell
docker @dc up -d --wait ecommerce-db
$dbContainer = docker @dc ps -q ecommerce-db
docker cp "$backupDir/Store.dump" "${dbContainer}:/tmp/Store.dump"
docker @dc exec -T ecommerce-db pg_restore --exit-on-error --single-transaction --no-owner --no-acl -U postgres -d ecommerce_store /tmp/Store.dump
docker @dc exec -T ecommerce-db unlink /tmp/Store.dump
```

Repeat for each configured module. The local target role owns restored objects.
Compare table counts, row content and sequence state with the source before
starting the API. Restore failures require investigation before proceeding.
Keep the archives and Windows databases. To return to the previous workflow,
stop this workspace and start the Windows API with its original user secrets.
Subsequent writes to the Docker databases are independent of the Windows copy.
