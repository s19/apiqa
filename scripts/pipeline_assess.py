#!/usr/bin/env python3
"""ТЗ §2.5.1: POST /api/pipeline/assess с ключом ci.

Коды выхода (ТЗ §2.5.3 / §9.5):
  0 — SUCCESS (PASS)
  1 — FAILURE (FAIL или WARN при failOnWarn)
  2 — ERROR (логин, сеть, цель недоступна)
"""
import argparse
import json
import os
import sys
import urllib.error
import urllib.request

ap = argparse.ArgumentParser()
ap.add_argument("--url", required=True, help="Gateway или API без /api")
ap.add_argument("--api-key", default=os.environ.get("QUALITY_API_KEY_CI", ""))
ap.add_argument("--project-id")
ap.add_argument("--project-name")
ap.add_argument("--base-url")
ap.add_argument("--openapi")
ap.add_argument("--target-user")
ap.add_argument("--target-password")
ap.add_argument("--target-token")
ap.add_argument("--login-path")
ap.add_argument("--fail-on-warn", action="store_true", default=True)
ap.add_argument("--no-fail-on-warn", action="store_true")
ap.add_argument("--metrics-file")
ap.add_argument("--cpu", type=float)
ap.add_argument("--memory", type=float)
a = ap.parse_args()
fail_on_warn = False if a.no_fail_on_warn else True

auth = {}
if a.target_user: auth["username"] = a.target_user
if a.target_password: auth["password"] = a.target_password
if a.target_token: auth["token"] = a.target_token
if a.login_path: auth["loginPath"] = a.login_path

options = {"allowUnsafeMethods": False}
if a.cpu is not None: options["cpuUsage"] = a.cpu
if a.memory is not None: options["memoryUsage"] = a.memory

body = {
    "projectId": a.project_id or None,
    "projectName": a.project_name or None,
    "baseUrl": a.base_url or None,
    "openApiUrl": a.openapi or None,
    "auth": auth or None,
    "options": options,
    "failOnWarn": fail_on_warn,
}
if a.metrics_file:
    with open(a.metrics_file, encoding="utf-8") as f:
        body["metrics"] = json.load(f)

headers = {"Content-Type": "application/json"}
if a.api_key:
    headers["X-Api-Key"] = a.api_key

req = urllib.request.Request(
    a.url.rstrip("/") + "/api/pipeline/assess",
    data=json.dumps({k: v for k, v in body.items() if v is not None}).encode(),
    headers=headers,
    method="POST",
)
try:
    with urllib.request.urlopen(req, timeout=180) as resp:
        data = json.loads(resp.read().decode())
except urllib.error.HTTPError as e:
    payload = e.read().decode()
    print(payload, file=sys.stderr)
    sys.exit(2)
except urllib.error.URLError as e:
    print(e, file=sys.stderr)
    sys.exit(2)

print(f"Q={data.get('score')} threshold={data.get('threshold')} → {data.get('status')} {data.get('buildResult')}")
print(json.dumps(data, ensure_ascii=False, indent=2))
result = (data.get("buildResult") or "").upper()
if result == "SUCCESS":
    sys.exit(0)
if result in ("FAILURE", "UNSTABLE"):
    sys.exit(1)
sys.exit(2)
