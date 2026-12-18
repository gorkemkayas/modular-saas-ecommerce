#!/usr/bin/env python3
"""Verify replicated and unreplicated leases in a disposable Redis Cluster."""
import binascii
import os
from pathlib import Path
import secrets
import subprocess
import time
import uuid

ROOT = Path(__file__).resolve().parents[2]
PROBE = Path(__file__).resolve().parent / "bin/Debug/net10.0"
SDK_IMAGE = "mcr.microsoft.com/dotnet/sdk:10.0"


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def wait_for(description, check, timeout=15):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if result := check():
            return result
        time.sleep(0.2)
    raise RuntimeError(f"Timed out waiting for {description}")


def fields(output):
    return dict(line.split(":", 1) for line in output.splitlines() if ":" in line)


def owns(row, slot):
    return any(int(span.split("-")[0]) <= slot <= int(span.split("-")[-1])
               for span in row[8:] if not span.startswith("["))


def main():
    require((PROBE / "RedisClusterLocking.dll").is_file(), "Build the Debug probe before running this check.")
    project = f"ecommerce-issue36-failover-{secrets.token_hex(5)}"
    env = dict(os.environ, REDIS_PASSWORD=secrets.token_hex(16))
    compose = ("docker", "compose", "--project-directory", ".", "-p", project,
               "-f", "infra/docker/compose/redis-cluster.yml",
               "-f", "infra/docker/compose/redis-cluster.test.yml")
    paused = set()
    owners = []

    def run(*args, timeout=25, check=True, input_text=None):
        result = subprocess.run(args, cwd=ROOT, env=env, text=True, capture_output=True,
                                timeout=timeout, input=input_text)
        if check and result.returncode:
            raise RuntimeError(f"{' '.join(args[:3])} failed: {result.stderr.strip()} {result.stdout.strip()}")
        return result.stdout.strip()

    def node(port):
        return f"{project}-redis-{port}-1"

    def cli(port, *args, input_text=None):
        return run("docker", "exec", "-i", node(port), "redis-cli", "--raw", "-e", "-p", str(port),
                   *args, input_text=input_text)

    def nodes(port):
        return {int(row[1].split("@", 1)[0].rsplit(":", 1)[1]): row
                for row in map(str.split, cli(port, "CLUSTER", "NODES").splitlines())}

    def probe(*args, name=None):
        detach = ("-d", "--name", name) if name else ()
        return run("docker", "run", "--rm", *detach, "--network", f"{project}_redis-cluster",
                   "-e", "REDIS_PASSWORD", "-v", f"{PROBE}:/probe:ro", SDK_IMAGE,
                   "dotnet", "/probe/RedisClusterLocking.dll", *args)

    def pause(port):
        run("docker", "pause", node(port))
        paused.add(port)

    def resume(port):
        run("docker", "unpause", node(port))
        paused.remove(port)

    print(f"Disposable Compose project: {project}", flush=True)
    try:
        run(*compose, "up", "-d", timeout=90)
        initializer = run(*compose, "ps", "-aq", "redis-cluster-init")
        require(run("docker", "wait", initializer, timeout=60) == "0",
                "Redis Cluster initialization failed.")
        info = fields(cli(7000, "CLUSTER", "INFO"))
        require(info.get("cluster_state") == "ok" and info.get("cluster_slots_ok") == "16384"
                and info.get("cluster_known_nodes") == "6", "Expected a healthy six-node Redis Cluster.")
        topology = nodes(7000)
        primary = next(port for port, row in topology.items() if port != 7000 and "master" in row[2])
        replica = next(port for port, row in topology.items() if row[3] == topology[primary][0])
        observer = 7000
        tenant = str(uuid.uuid4())

        def new_lease(scenario):
            for _ in range(100):
                resource = str(uuid.uuid4())
                key = f"ecommerce:cluster-smoke:lock:catalog:tenant:{tenant}:failover:{resource}"
                slot = binascii.crc_hqx(key.encode(), 0) % 16384
                if owns(topology[primary], slot):
                    break
            else:
                raise RuntimeError("Could not generate a key for the primary under test.")

            owner = f"{project}-{scenario}"
            owners.append(owner)
            probe("hold-failover", f"redis-{observer}:{observer}", tenant, resource, name=owner)
            wait_for(f"{scenario} owner to acquire", lambda: "READY" in run("docker", "logs", owner))
            token = cli(primary, "GET", key)
            expiry = int(cli(primary, "PEXPIRETIME", key))
            require(token and expiry > 0, "Primary did not retain the acknowledged lease.")
            return resource, key, token, expiry

        stable_resource, stable_key, stable_token, stable_expiry = new_lease("replicated")

        def replica_has_stable_lease():
            result = cli(replica, input_text=f"READONLY\nGET {stable_key}\nPEXPIRETIME {stable_key}\n")
            return result.splitlines() == ["OK", stable_token, str(stable_expiry)]

        wait_for("replica to hold the stable lease and its original expiry", replica_has_stable_lease)
        pause(replica)
        master_info = fields(cli(primary, "INFO", "replication"))
        replica_offset = int(dict(part.split("=", 1) for part in master_info["slave0"].split(","))["offset"])
        # Close the stream before acquisition so buffered replication cannot deliver the new lease.
        require(cli(primary, "CLIENT", "KILL", "TYPE", "REPLICA") == "1",
                "Could not disconnect the paused replica.")
        lost_resource, lost_key, _, lost_expiry = new_lease("unreplicated")
        master_info = fields(cli(primary, "INFO", "replication"))
        offset_gap = int(master_info["master_repl_offset"]) - replica_offset
        require(master_info["connected_slaves"] == "0" and offset_gap > 0,
                "Expected an acknowledged lease with no connected replica.")

        started = time.monotonic()
        pause(primary)
        resume(replica)

        def promoted():
            current = nodes(observer)
            row = current[replica]
            return ("master" in row[2] and row[8:] == topology[primary][8:]
                    and fields(cli(observer, "CLUSTER", "INFO")).get("cluster_state") == "ok")

        wait_for("automatic promotion and healthy slot routing", promoted, timeout=35)
        promotion_seconds = time.monotonic() - started
        require(cli(replica, "GET", stable_key) == stable_token
                and int(cli(replica, "PEXPIRETIME", stable_key)) == stable_expiry,
                "The promoted node did not preserve the replicated token and expiry.")
        require(cli(replica, "EXISTS", lost_key) == "0", "The intentionally unreplicated lease survived.")
        seconds, micros = map(int, cli(replica, "TIME").splitlines())
        require(seconds * 1000 + micros // 1000 < lost_expiry, "The lost lease had already expired.")

        print(probe("check-failover", f"redis-{replica}:{replica}", tenant, stable_resource, lost_resource),
              flush=True)
        seconds, micros = map(int, cli(replica, "TIME").splitlines())
        remaining = lost_expiry - (seconds * 1000 + micros // 1000)
        require(remaining > 0, "The observer finished after the original lease expiry.")
        require(all(run("docker", "inspect", "-f", "{{.State.Running}}", owner) == "true"
                    for owner in owners), "The original lock owner processes must still be alive.")
        print(f"PASS automatic promotion {primary} -> {replica} in {promotion_seconds:.3f} s; "
              f"replication offset gap {offset_gap} bytes; reacquisition confirmed with "
              f"{remaining} ms remaining on the original lease clock.", flush=True)
    finally:
        for port in sorted(paused):
            run("docker", "unpause", node(port), check=False)
        for owner in reversed(owners):
            run("docker", "stop", "--time", "1", owner, check=False)
        run(*compose, "down", "--timeout", "2", timeout=75)


if __name__ == "__main__":
    main()
