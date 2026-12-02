#!/usr/bin/env python3
"""Кусок для CI: логин+пароль тестовой учётки APIQA → балл и рекомендуемый порог.

Код выхода 1 (сборка false), только если полученный балл НИЖЕ рекомендуемого.
По умолчанию рекомендуемый = 85; если у проекта задан порог, backend вернёт его.

Пример:
  python3 scripts/pipeline_evaluate.py \\
    --url http://localhost:8080 \\
    --username user1 --password User123! \\
    --project-id 00000000-0000-0000-0000-000000000001 \\
    --openapi https://target/swagger/v1/swagger.json \\
    --target-user demo --target-password secret
"""
import argparse
import json
import sys
import urllib.error
import urllib.request

ap = argparse.ArgumentParser()
ap.add_argument("--url", required=True, help="Gateway или API (без /api)")
ap.add_argument("--username", required=True, help="Логин тестовой учётки APIQA")
ap.add_argument("--password", required=True)
ap.add_argument("--project-id")
ap.add_argument("--project-name")
ap.add_argument("--openapi")
ap.add_argument("--base-url")
ap.add_argument("--target-user")
ap.add_argument("--target-password")
a = ap.parse_args()

body = {
    "username": a.username,
    "password": a.password,
    "projectId": a.project_id or None,
    "projectName": a.project_name or None,
    "openApiUrl": a.openapi or None,
    "baseUrl": a.base_url or None,
    "targetUsername": a.target_user or None,
    "targetPassword": a.target_password or None,
}
req = urllib.request.Request(
    a.url.rstrip("/") + "/api/quality/evaluate",
    data=json.dumps({k: v for k, v in body.items() if v}).encode(),
    headers={"Content-Type": "application/json"},
    method="POST",
)
try:
    with urllib.request.urlopen(req, timeout=120) as resp:
        data = json.loads(resp.read().decode())
except urllib.error.HTTPError as e:
    print(e.read().decode(), file=sys.stderr)
    sys.exit(2)

print(f"Q={data.get('overallScore')} recommended={data.get('recommendedScore')} → {data.get('verdict')}")
print(json.dumps(data, ensure_ascii=False, indent=2))
sys.exit(0 if data.get("passed") else 1)
