#!/usr/bin/env python3
"""Quality Gate по ответу GET /api/quality/latest/{endpointId}.
Коды выхода: 0 — PASS; 10 — WARN (не критично); 1 — FAIL (или WARN при --fail-on-warn); 2 — ошибка данных."""
import argparse
import json
import sys

ap = argparse.ArgumentParser()
ap.add_argument("file")
ap.add_argument("--fail-on-warn", action="store_true")
a = ap.parse_args()
try:
    r = json.load(open(a.file, encoding="utf-8"))
    status, score, s = r["status"], r["overallScore"], r["scores"]
except (OSError, ValueError, KeyError) as e:
    print(f"gate_check: некорректный ответ backend: {e}", file=sys.stderr)
    sys.exit(2)
print(f"Endpoint {r.get('endpointId')}: Q={score:.1f} → {status}")
print("  " + ", ".join(f"{k}={v:.1f}" for k, v in s.items()))
if status in ("FAIL", "Failed"):
    sys.exit(1)
if status in ("WARN", "Warning"):
    sys.exit(1 if a.fail_on_warn else 10)
sys.exit(0)
