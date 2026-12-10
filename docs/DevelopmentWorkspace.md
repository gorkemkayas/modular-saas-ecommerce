# Container development workspace

Open the repository in Cursor on Windows. Docker Desktop must be running Linux
containers. Run the commands below in PowerShell from the repository root.
The workspace Compose file includes the existing six-node development cluster.
It uses the same project name and Redis volumes. PostgreSQL and RabbitMQ use
dedicated development volumes. The API joins the database/broker network and
the Redis network. Only the API publishes a host port, on loopback.

## Start and stop

```powershell
$settings = Join-Path $env:LOCALAPPDATA 'ECommerceDev/workspace.env'
$dc = @('compose', '--env-file', $settings, '-f', 'docker-compose.workspace.yml')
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

Visit `http://localhost:5241/scalar/v1`. Edit a C# file in Cursor and save.
The SDK container watches the mounted source tree and hot reloads supported
changes or restarts the API. Linux build outputs and NuGet packages live on
Docker volumes. Use `docker @dc stop` to stop the workspace and retain data.
Starting it again uses the same volumes.

The external AuthService is a separate dependency. Set its trusted HTTPS URL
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
