#!/usr/bin/env python3
"""Run issue #33 against disposable Docker infrastructure."""
import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import hmac
import json
import os
from pathlib import Path
import secrets
import select
import subprocess
import threading
import time
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[2]
REDIS_IMAGE = "redis:8.2.11-alpine"
SDK_IMAGE = "mcr.microsoft.com/dotnet/sdk:10.0"
TFM = "net10.0"
API_OUTPUT = ROOT / "src/Host/ECommerce.API/bin/Release" / TFM
PROBE_OUTPUT = Path(__file__).resolve().parent / "bin/Release" / TFM
INITIAL_NODES = tuple(range(7000, 7006))


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def run(*args, timeout=40, check=True, env=None):
    result = subprocess.run(args, cwd=ROOT, env=env, text=True,
                            capture_output=True, timeout=timeout)
    if check and result.returncode:
        raise RuntimeError(f"{' '.join(args[:3])} failed: {result.stderr.strip()} {result.stdout.strip()}")
    return result.stdout.strip()


def wait_for(description, predicate, timeout=35, interval=0.2):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = predicate()
        if result:
            return result
        time.sleep(interval)
    raise RuntimeError(f"Timed out waiting for {description}")


def fields(output):
    return dict(line.split(":", 1) for line in output.splitlines() if ":" in line)


def timestamp(start):
    return round(time.monotonic() - start, 3)


class Lab:
    def __init__(self):
        self.project = f"ecommerce-issue33-{uuid.uuid4().hex[:10]}"
        self.network = f"{self.project}_redis-cluster"
        self.compose_args = ("docker", "compose", "--project-directory", ".", "-p", self.project,
                             "-f", "infra/docker/compose/redis-cluster.yml",
                             "-f", "infra/docker/compose/redis-cluster.test.yml")
        self.password = secrets.token_hex(16)
        self.jwt_secret = secrets.token_hex(32)
        self.env = dict(os.environ, REDIS_PASSWORD=self.password, REDISCLI_AUTH=self.password)
        self.nodes = {port: f"{self.project}-redis-{port}-1" for port in INITIAL_NODES}
        self.paused = set()
        self.extra_containers = []
        self.api = f"{self.project}-api"
        self.postgres = f"{self.project}-pg"
        self.probe = None

    def compose(self, *args, **kwargs):
        return run(*self.compose_args, *args, env=self.env, **kwargs)

    def cli(self, port, *args):
        return self.redis_exec(port, "-p", str(port), *args)

    def redis_exec(self, port, *args, check=True):
        return run("docker", "exec", self.nodes[port], "redis-cli", *args, timeout=180, check=check)

    def cluster_info(self, port):
        return fields(self.cli(port, "CLUSTER", "INFO"))

    def cluster_nodes(self, port):
        return {int(row[1].split("@", 1)[0].rsplit(":", 1)[1]): row
                for row in map(str.split, self.cli(port, "CLUSTER", "NODES").splitlines())}

    def check_slots(self, port, expected_nodes):
        def nodes_agree():
            info = self.cluster_info(port)
            if (info.get("cluster_state") != "ok" or info.get("cluster_slots_assigned") != "16384"
                    or info.get("cluster_slots_ok") != "16384"
                    or info.get("cluster_known_nodes") != str(expected_nodes)):
                return False
            report = self.redis_exec(port, "--cluster", "check", f"redis-{port}:{port}", check=False)
            return "[OK] All 16384 slots covered." in report and "[ERR]" not in report

        wait_for(f"{expected_nodes} cluster nodes to agree on all 16,384 slots", nodes_agree)

    def pause(self, port):
        run("docker", "pause", self.nodes[port])
        self.paused.add(port)

    def resume(self, port):
        run("docker", "unpause", self.nodes[port])
        self.paused.remove(port)

    def start(self):
        self.start_reference_cluster()

        self.extra_containers.append(self.postgres)
        run("docker", "run", "-d", "--name", self.postgres, "--network", self.network,
            "--network-alias", "postgres", "--tmpfs", "/var/lib/postgresql/data",
            "-e", "POSTGRES_PASSWORD=issue33-disposable", "postgres:16-alpine")
        wait_for("PostgreSQL TCP listener", lambda: self.pg("pg_isready", "-h", "127.0.0.1",
                                                             check=False).endswith("accepting connections"))
        self.start_api()

    def start_reference_cluster(self):
        self.compose("up", "-d", timeout=100)
        init = self.compose("ps", "-aq", "redis-cluster-init")
        if run("docker", "wait", init) != "0":
            raise RuntimeError(self.compose("logs", "redis-cluster-init"))
        self.check_slots(7000, 6)

    def start_api(self):
        modules = ("Catalog", "Customer", "Inventory", "Notification", "Order", "Payment",
                   "Pricing", "Shipment", "Store", "Subscription")
        for module in modules:
            self.pg("createdb", module.lower())

        def connection(module):
            return (f"Host=postgres;Database={module.lower()};Username=postgres;"
                    "Password=issue33-disposable;Timeout=3")

        seed = run("docker", "run", "--rm", "--network", self.network,
                   "-v", f"{PROBE_OUTPUT}:/probe:ro", "-e", f"ISSUE33_CATALOG_DB={connection('Catalog')}",
                   "-e", f"ISSUE33_ORDER_DB={connection('Order')}",
                   "-e", f"ISSUE33_PAYMENT_DB={connection('Payment')}",
                   "-e", f"ISSUE33_SHIPMENT_DB={connection('Shipment')}",
                   SDK_IMAGE, "dotnet", "/probe/RedisClusterReliability.dll", "seed", timeout=90)
        self.fixtures = json.loads(seed)
        api_env = {
            "ASPNETCORE_ENVIRONMENT": "RedisClusterTest",
            "ASPNETCORE_CONTENTROOT": "/api",
            "ASPNETCORE_URLS": "http://0.0.0.0:8080",
            "Jwt__Issuer": "redis-cluster-test",
            "Jwt__Secret": self.jwt_secret,
            "Messaging__RabbitMq__HostName": "unused",
            "Messaging__RabbitMq__UserName": "unused",
            "Messaging__RabbitMq__Password": "unused",
            "Caching__Redis__Enabled": "true",
            "Caching__Redis__Endpoints__0": "redis-7000:7000",
            "Caching__Redis__Endpoints__1": "redis-7001:7001",
            "Caching__Redis__Endpoints__2": "redis-7002:7002",
            "Caching__Redis__Password": self.password,
            "Caching__Redis__OperationTimeout": "00:00:01.500",
            "Caching__Policies__Catalog__CategoryTree__LocalExpiration": "00:00:00.250",
            "Caching__JitterPercentage": "0",
            **{f"Modules__{module}__Database__ConnectionString": connection(module) for module in modules},
        }
        self.extra_containers.append(self.api)
        run("docker", "run", "-d", "--name", self.api, "--network", self.network,
            "-p", "127.0.0.1::8080", "-v", f"{API_OUTPUT}:/api:ro",
            "-w", "/tmp", *(arg for key in api_env for arg in ("-e", key)),
            SDK_IMAGE, "dotnet", "/api/ECommerce.API.dll", env=dict(os.environ, **api_env))
        self.url = f"http://{run('docker', 'port', self.api, '8080/tcp')}"
        def live():
            if self.http("/health/live")[0] == 200:
                return True
            require(run("docker", "inspect", "-f", "{{.State.Running}}", self.api) == "true",
                    "The API exited during startup")
            return False

        wait_for("API liveness", live, timeout=80)
        require(self.http("/health/redis")[:2] == (200, "Healthy"), "Redis health did not initialize")
        require(self.http("/api/stores/me/categories/tree")[0] == 401, "Expected tenant authentication")
        self.started_at = run("docker", "inspect", "-f", "{{.State.StartedAt}}", self.api)

        probe_name = self.project + "-probe"
        self.extra_containers.append(probe_name)
        self.probe = subprocess.Popen(
            ["docker", "run", "-i", "--name", probe_name, "--network", self.network,
             "-v", f"{PROBE_OUTPUT}:/probe:ro", "-e", "REDISCLI_AUTH", SDK_IMAGE,
             "dotnet", "/probe/RedisClusterReliability.dll"],
            env=self.env, text=True, stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        require(self.probe_line() == "ready", "StackExchange.Redis probe did not initialize")

    def pg(self, *args, **kwargs):
        return run("docker", "exec", "-u", "postgres", self.postgres, *args, **kwargs)

    def probe_line(self):
        require(select.select([self.probe.stdout], [], [], 15)[0], "Redis probe did not respond")
        return self.probe.stdout.readline().strip()

    def probe_get(self, key):
        self.probe.stdin.write(key + "\n")
        self.probe.stdin.flush()
        line = self.probe_line()
        require(bool(line), "Redis probe exited without a response")
        return json.loads(line)

    def http(self, path, fixture=None):
        request = urllib.request.Request(self.url + path)
        if fixture:
            def encode(value):
                return base64.urlsafe_b64encode(value).decode().rstrip("=")

            header = encode(b'{"alg":"HS256","typ":"JWT"}')
            claims = encode(json.dumps({"iss": "redis-cluster-test", "aud": "tenant-api",
                                        "tenantId": str(fixture["tenantId"]), "role": "TenantAdmin",
                                        "exp": int(time.time()) + 600}).encode())
            payload = f"{header}.{claims}"
            signature = encode(hmac.digest(self.jwt_secret.encode(), payload.encode(), hashlib.sha256))
            request.add_header("Authorization", f"Bearer {payload}.{signature}")
        start = time.monotonic()
        try:
            with urllib.request.urlopen(request, timeout=5) as response:
                return response.status, response.read().decode(), timestamp(start)
        except urllib.error.HTTPError as error:
            return error.code, error.read().decode(), timestamp(start)
        except OSError as error:
            return 0, str(error), timestamp(start)

    def category(self, fixture):
        status, body, elapsed = self.http("/api/stores/me/categories/tree", fixture)
        if status != 200:
            return status, None, elapsed
        result = json.loads(body)
        require(len(result) == 1 and result[0]["id"] == fixture["categoryId"], "Wrong tenant category")
        return status, result[0]["name"], elapsed

    def add_node(self, port):
        name = f"{self.project}-redis-{port}"
        alias = f"redis-{port}"
        self.extra_containers.append(name)
        self.nodes[port] = name
        run("docker", "run", "-d", "--name", name, "--network", self.network, "--network-alias", alias,
            "--tmpfs", "/data", "-v", f"{ROOT}/infra/docker/redis/redis.conf:/redis.conf:ro",
            "-e", "REDISCLI_AUTH", REDIS_IMAGE, "sh", "-c",
            f'exec redis-server /redis.conf --bind 0.0.0.0 --port {port} '
            f'--cluster-announce-ip "$(hostname -i)" --cluster-announce-hostname {alias} '
            '--requirepass "$REDISCLI_AUTH" --masterauth "$REDISCLI_AUTH"', env=self.env)
        wait_for(f"{alias} to accept commands", lambda: self.local_ping(port))

    def local_ping(self, port):
        return run("docker", "exec", self.nodes[port], "redis-cli", "-p", str(port),
                   "PING", check=False) == "PONG"

    def close(self):
        if self.probe:
            self.probe.stdin.close()
        for port in sorted(self.paused):
            run("docker", "unpause", self.nodes[port], check=False)
        for container in reversed(self.extra_containers):
            run("docker", "rm", "-f", container, check=False)
        if self.probe:
            self.probe.wait(timeout=10)
            self.probe.stdout.close()
        self.compose("down", "--timeout", "2", timeout=75)


def owns(row, slot):
    for span in row[8:]:
        if span.startswith("["):
            continue
        limits = [int(bound) for bound in span.split("-")]
        if limits[0] <= slot <= limits[-1]:
            return True
    return False


def initial_fixtures(lab):
    nodes = lab.cluster_nodes(7000)
    primary = next(port for port, row in nodes.items() if port != 7000 and "master" in row[2])
    observer = next(port for port, row in nodes.items() if port != primary and "master" in row[2])
    replica = next(port for port, row in nodes.items() if row[3] == nodes[primary][0])
    fixtures = []
    for fixture in lab.fixtures:
        slot = int(lab.cli(observer, "CLUSTER", "KEYSLOT", fixture["key"]))
        if owns(nodes[primary], slot):
            fixtures.append((fixture, slot))
        if len(fixtures) == 3:
            return primary, observer, replica, fixtures
    raise RuntimeError("Could not choose three fixtures on the failing primary")


def failover(lab, primary, observer, replica, fixture):
    key = fixture["key"]
    require(lab.category(fixture)[:2] == (200, fixture["Name"]), "Could not prime cache")
    wait_for("category L2 cache entry", lambda: lab.cli(primary, "EXISTS", key) == "1")
    stable = f"issue33:{{{key}}}:replicated"
    marker = f"issue33:{{{key}}}:acknowledged"
    require(lab.cli(primary, "SET", stable, "replicated") == "OK", "Could not seed replication marker")

    def caught_up():
        info = fields(lab.cli(primary, "INFO", "replication"))
        slave = fields(info["slave0"].replace(",", "\n").replace("=", ":"))
        return int(slave["offset"]) >= int(info["master_repl_offset"])

    wait_for("replica offset to catch up", caught_up)
    require(lab.probe_get(stable).get("Value") == "replicated", "Probe failed before fault")
    lab.pg("psql", "-v", "ON_ERROR_STOP=1", "-d", "catalog", "-c",
           f"""UPDATE "Categories" SET "Name" = 'Database fallback' WHERE "Id" = '{fixture["categoryId"]}'""")
    lab.pause(replica)
    info_before = fields(lab.cli(primary, "INFO", "replication"))
    last_replica_offset = int(fields(info_before["slave0"].replace(",", "\n").replace("=", ":"))["offset"])
    # Pausing alone leaves the replica's TCP receive buffer intact. Close the
    # replication link before the marker so it cannot arrive after resuming.
    require(lab.cli(primary, "CLIENT", "KILL", "TYPE", "REPLICA") == "1",
            "Could not close the paused replica's replication connection")
    require(lab.cli(primary, "SET", marker, "acknowledged") == "OK", "Primary did not acknowledge test write")
    info = fields(lab.cli(primary, "INFO", "replication"))
    offset_gap = int(info["master_repl_offset"]) - last_replica_offset
    require(info["connected_slaves"] == "0" and offset_gap > 0,
            "Expected an unreplicated write with a positive offset gap")

    start = time.monotonic()
    lab.pause(primary)
    lab.resume(replica)
    samples = []

    def promoted():
        row = lab.cluster_nodes(observer)[replica]
        return "master" in row[2] and row[8:]

    def sample_until_promoted():
        samples.append(lab.category(fixture))
        return promoted()

    wait_for("automatic promotion with primary majority", sample_until_promoted, timeout=45)
    promotion = timestamp(start)
    require(all(sample[0] == 200 and sample[1] in (fixture["Name"], "Database fallback") for sample in samples),
            f"Unexpected API result during failover: {samples}")
    require(lab.cli(replica, "GET", stable) == "replicated", "Replicated marker was lost")
    require(lab.cli(replica, "EXISTS", marker) == "0", "Expected intentionally unreplicated write to be lost")

    # A fallback can repopulate L2 during recovery. Change only the fixture database
    # and let L1 expire to distinguish a Redis hit from another database read.
    lab.pg("psql", "-v", "ON_ERROR_STOP=1", "-d", "catalog", "-c",
           f"""UPDATE "Categories" SET "Name" = 'After recovery' WHERE "Id" = '{fixture["categoryId"]}'""")
    time.sleep(0.3)

    def redis_backed_read():
        result = lab.category(fixture)
        return result if result[0] == 200 and result[1] in (fixture["Name"], "Database fallback") else None

    recovery = wait_for("API Redis-backed category read", redis_backed_read, timeout=35)
    recovery_at = timestamp(start)
    wait_for("same .NET client to discover the promoted replica",
             lambda: lab.probe_get(stable).get("Value") == "replicated", timeout=65)
    lab.resume(primary)
    wait_for("former primary to become replica", lambda: lab.cluster_nodes(observer)[primary][3]
             == lab.cluster_nodes(observer)[replica][0])
    lab.check_slots(observer, 6)
    print(f"Failover: old={primary} promoted={replica}, promotion <= {promotion:.3f}s, "
          f"API L2 recovery <= {recovery_at:.3f}s (HTTP {recovery[2]:.3f}s), offset gap={offset_gap} bytes, "
          f"replicated marker survived, deliberately unreplicated acknowledged marker lost, "
          f"during failover HTTP statuses={sorted({sample[0] for sample in samples})}", flush=True)


def reshard(lab, source, observer, fixture, slot):
    lab.add_node(7006)
    lab.add_node(7007)
    lab.redis_exec(observer, "--cluster", "add-node", "redis-7006:7006", f"redis-{observer}:{observer}")
    lab.check_slots(observer, 7)
    destination_id = lab.cli(7006, "CLUSTER", "MYID")
    lab.redis_exec(observer, "--cluster", "add-node", "redis-7007:7007", f"redis-{observer}:{observer}",
                   "--cluster-slave", "--cluster-master-id", destination_id)
    wait_for("new replica and primary membership", lambda: lab.cluster_nodes(observer).get(7007, ["", "", "", ""])[3]
             == destination_id)
    lab.check_slots(observer, 8)
    source_id = lab.cli(source, "CLUSTER", "MYID")

    key = fixture["key"]
    marker = f"issue33:{{{key}}}:move"
    require(lab.category(fixture)[:2] == (200, fixture["Name"]), "Could not prime migration fixture")
    wait_for("fixture in Redis L2", lambda: lab.cli(source, "EXISTS", key) == "1")
    require(lab.cli(source, "SET", marker, "migrated") == "OK", "Could not prime redirect marker")
    require(lab.probe_get(marker).get("Value") == "migrated", "Probe did not route to original owner")

    traffic = []
    stop = threading.Event()

    def read_traffic():
        while not stop.is_set():
            traffic.append(lab.category(fixture))
            stop.wait(0.1)

    pool = ThreadPoolExecutor(max_workers=1)
    reader = pool.submit(read_traffic)
    try:
        wait_for("ongoing API traffic", lambda: traffic or None)
        require(lab.cli(7006, "CLUSTER", "SETSLOT", str(slot), "IMPORTING", source_id) == "OK",
                "Target could not mark slot importing")
        require(lab.cli(source, "CLUSTER", "SETSLOT", str(slot), "MIGRATING", destination_id) == "OK",
                "Source could not mark slot migrating")
        require(lab.cli(source, "MIGRATE", "redis-7006", "7006", "", "0", "5000", "AUTH", lab.password,
                        "KEYS", key, marker) == "OK", "MIGRATE failed")
        ask = lab.cli(source, "GET", marker)
        require(ask.startswith(f"ASK {slot} "), f"Expected ASK, got {ask}")
        start = time.monotonic()
        wait_for("the connected client to discover the new node and follow ASK",
                 lambda: lab.probe_get(marker).get("Value") == "migrated", timeout=75, interval=0.5)
        ask_recovery = timestamp(start)
        before = len(traffic)
        wait_for("HTTP traffic during ASK", lambda: len(traffic) >= before + 4)

        for port in (7006, source):
            require(lab.cli(port, "CLUSTER", "SETSLOT", str(slot), "NODE", destination_id) == "OK",
                    f"Could not finalize slot ownership at {port}")
        moved = lab.cli(source, "GET", marker)
        require(moved.startswith(f"MOVED {slot} "), f"Expected MOVED, got {moved}")
        redirect = lab.probe_get(marker)
        require(redirect.get("Value") == "migrated", "Client failed after MOVED")
        wait_for("all primaries to converge on the new owner", lambda: all(
            owns(lab.cluster_nodes(port)[7006], slot)
            for port in (observer, source, 7006)))
        start = time.monotonic()
        rebalance = lab.redis_exec(observer, "--cluster", "rebalance", f"redis-{observer}:{observer}",
                                   "--cluster-threshold", "1", "--cluster-yes")
        rebalance_elapsed = timestamp(start)
        require("[ERR]" not in rebalance and "Moving" in rebalance, rebalance)
    finally:
        stop.set()
        pool.shutdown()
    reader.result()
    require(traffic and all(sample[:2] == (200, fixture["Name"]) for sample in traffic),
            f"Unexpected HTTP responses during slot migration: {traffic}")
    lab.check_slots(observer, 8)
    counts = fields(lab.cli(observer, "CLUSTER", "INFO"))
    shards = json.loads(lab.redis_exec(observer, "-3", "--json", "-p", str(observer), "CLUSTER", "SHARDS"))
    sizes = [sum(end - start + 1 for start, end in zip(shard["slots"][::2], shard["slots"][1::2]))
             for shard in shards]
    require(sorted(sizes) == [4096] * 4 and counts["cluster_size"] == "4", f"Unbalanced slots: {sizes}")
    print(f"Resharding: slot={slot}, ASK and MOVED observed, same .NET connection succeeded "
          f"(ASK <= {ask_recovery:.3f}s, slot-moved events={redirect.get('SlotMoves')}), "
          f"{len(traffic)} HTTP 200 responses, "
          f"rebalance={rebalance_elapsed:.3f}s, slots per primary={sizes}", flush=True)


def partition(lab, observer, fixture):
    require(lab.cli(observer, "-c", "EXISTS", fixture["key"]) == "0", "Partition fixture must be cold")
    topology = lab.cluster_nodes(observer)
    primaries = [port for port, row in topology.items() if "master" in row[2]]
    isolated_primaries = [port for port in primaries if port != observer][:2]
    isolated_ids = {topology[port][0] for port in isolated_primaries}
    isolated = isolated_primaries + [port for port, row in topology.items() if row[3] in isolated_ids]
    connections = {}
    for port in isolated:
        ip = run("docker", "inspect", "-f", f'{{{{(index .NetworkSettings.Networks "{lab.network}").IPAddress}}}}',
                 lab.nodes[port])
        require(bool(ip), f"Redis {port} was not on the disposable network")
        connections[port] = ip
    try:
        start = time.monotonic()
        for port in isolated:
            run("docker", "network", "disconnect", lab.network, lab.nodes[port])
        wait_for("cluster to reject traffic after losing primary majority",
                 lambda: lab.cluster_info(observer).get("cluster_state") == "fail")
        quorum_failure = timestamp(start)
        reply = lab.cli(observer, "GET", fixture["key"])
        require(reply.startswith("CLUSTERDOWN"), f"Expected CLUSTERDOWN, got {reply}")
        require({row[0] for row in lab.cluster_nodes(observer).values() if "master" in row[2]}
                == {topology[port][0] for port in primaries}, "Unexpected promotion without a majority")
        result = lab.category(fixture)
        require(result[:2] == (200, fixture["Name"]), f"Cold PostgreSQL fallback failed: {result}")
        require(lab.http("/health/live")[0] == 200, "Liveness failed during quorum loss")
        print(f"Partition: isolated {len(isolated_primaries)} of {len(primaries)} primaries, "
              f"CLUSTERDOWN after <= {quorum_failure:.3f}s, no promotion, "
              f"cold HTTP 200 in {result[2]:.3f}s, Redis health={lab.http('/health/redis')[:2]}", flush=True)
    finally:
        for port in isolated:
            run("docker", "network", "connect", "--ip", connections[port], "--alias", f"redis-{port}",
                lab.network, lab.nodes[port])
    wait_for("all nodes to recover cluster state after rejoining", lambda: all(
        lab.cluster_info(port).get("cluster_state") == "ok" for port in lab.nodes))
    lab.check_slots(observer, len(lab.nodes))


def outage(lab, observer, fixture):
    wait_for("a reachable Redis shard and an absent cold fixture",
             lambda: lab.cli(observer, "-c", "EXISTS", fixture["key"]) == "0")
    try:
        for port in lab.nodes:
            lab.pause(port)
        result = lab.category(fixture)
        require(result[:2] == (200, fixture["Name"]) and result[2] < 5,
                f"Cold response during complete Redis outage failed: {result}")
        live = lab.http("/health/live")
        health = lab.http("/health/redis")
        require(live[:2] == (200, "Healthy") and health[:2] == (200, "Degraded"),
                f"Unexpected liveness or dependency health: {live}, {health}")
        print(f"Redis outage: cold HTTP 200 in {result[2]:.3f}s, "
              f"liveness={live[:2]}, Redis health={health[:2]} in {health[2]:.3f}s", flush=True)
    finally:
        for port in sorted(lab.paused):
            lab.resume(port)
    wait_for("healthy application Redis ping", lambda: lab.http("/health/redis")[:2] == (200, "Healthy"))

    def l2_repopulated():
        lab.category(fixture)
        return lab.cli(observer, "-c", "EXISTS", fixture["key"]) == "1"

    wait_for("recovered API to populate Redis L2", l2_repopulated)
    require(lab.started_at == run("docker", "inspect", "-f", "{{.State.StartedAt}}", lab.api),
            "ECommerce.API restarted during the tests")
    lab.check_slots(observer, len(lab.nodes))


def main():
    for folder, assembly in ((API_OUTPUT, "ECommerce.API.dll"), (PROBE_OUTPUT, "RedisClusterReliability.dll")):
        require((folder / assembly).is_file(), f"Build {assembly} in Release before running the lab")

    lab = Lab()
    print(f"Disposable Compose project: {lab.project}", flush=True)
    try:
        lab.start()
        primary, observer, replica, fixtures = initial_fixtures(lab)
        failover(lab, primary, observer, replica, fixtures[0][0])
        reshard(lab, replica, observer, *fixtures[1])
        partition(lab, observer, fixtures[2][0])
        cold = next(item for item in lab.fixtures if item not in [fixture for fixture, _ in fixtures])
        outage(lab, observer, cold)
    except Exception:
        if lab.api in lab.extra_containers:
            print(run("docker", "logs", "--tail", "35", lab.api, check=False), flush=True)
        raise
    finally:
        lab.close()

    reference = Lab()
    try:
        reference.start_reference_cluster()
    finally:
        reference.close()
    print("All issue #33 lab checks passed. ECommerce.API stayed in the same process. "
          "The reference six-node topology was recreated and verified.", flush=True)


if __name__ == "__main__":
    main()
