#!/usr/bin/env python3
"""Читает JSON GET /api/projects/{id}/endpoints из stdin, печатает TSV: id<TAB>METHOD<TAB>effectiveUrl.
Только активные эндпоинты; --only ID оставляет один. Код 3, если подходящих эндпоинтов нет."""
import json
import sys

only = None
if len(sys.argv) > 2 and sys.argv[1] == "--only" and sys.argv[2].strip():
    only = sys.argv[2].strip()
try:
    data = json.load(sys.stdin)
except json.JSONDecodeError as e:
    sys.exit(f"list_endpoints: ответ backend не является JSON: {e}")
rows = [e for e in data if e.get("isActive") and (only is None or str(e["id"]) == only)]
if not rows:
    print("list_endpoints: нет подходящих активных эндпоинтов", file=sys.stderr)
    sys.exit(3)
for e in rows:
    url = e.get("effectiveUrl") or e.get("url") or ""
    print(f'{e["id"]}\t{e["method"].upper()}\t{url}')
