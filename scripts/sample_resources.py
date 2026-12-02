#!/usr/bin/env python3
"""CPU/RAM тестируемого контейнера 0..1 для options.cpuUsage / memoryUsage."""
import argparse
import json
import subprocess
import sys

ap = argparse.ArgumentParser()
ap.add_argument("--container", required=True)
a = ap.parse_args()
try:
    out = subprocess.check_output(
        ["docker", "stats", a.container, "--no-stream", "--format", "{{.CPUPerc}}\t{{.MemPerc}}"],
        text=True,
    ).strip()
    cpu_s, mem_s = out.split("\t")
    cpu = max(0.0, min(1.0, float(cpu_s.strip().rstrip("%")) / 100.0))
    mem = max(0.0, min(1.0, float(mem_s.strip().rstrip("%")) / 100.0))
    json.dump({"cpuUsage": round(cpu, 4), "memoryUsage": round(mem, 4)}, sys.stdout)
    print()
except Exception as e:
    print(f"sample_resources: {e}", file=sys.stderr)
    json.dump({"cpuUsage": 0.5, "memoryUsage": 0.5, "warning": str(e)}, sys.stdout)
    print()
    sys.exit(0)
