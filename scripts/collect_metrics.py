#!/usr/bin/env python3
"""
collect_metrics.py — сборка JSON метрик для POST /api/quality/assess/{endpointId}.

Преобразует сырые результаты инструментов (k6, Spectral, oasdiff, semgrep,
проверка файлов/конфигурации, матричная сборка, docker compose) в 8 групп ТЗ:
perf, rel, scal, func, comp, doc, port (+ sec — берётся бэкендом из ZAP).

Принципы:
  * только стандартная библиотека (PyYAML нужен лишь для OpenAPI в YAML);
  * никаких «молчаливых» констант: если для обязательного поля нет данных,
    скрипт завершается с кодом 2 и перечисляет недостающие поля;
  * осознанные допущения (--mttr-minutes по умолчанию, --resource-fallback)
    пишутся в файл предупреждений, а не скрываются.

Пример:
  python3 scripts/collect_metrics.py --k6 k6_summary.json --openapi openapi.yaml \
      --baseline-openapi baseline.yaml --spectral spectral.json --oasdiff oasdiff.json \
      --semgrep semgrep.json --repo . --matrix matrix_results.json \
      --compose-ok 1 --container my-api --out metrics.json
  # затем: curl -X POST -H "X-Api-Key: $KEY" -H "Content-Type: application/json" \
  #           --data @assess_request.json $BACKEND_URL/api/quality/assess/$ENDPOINT_ID
"""
import argparse
import json
import os
import re
import subprocess
import sys

HTTP_METHODS = ("get", "put", "post", "delete", "patch", "head", "options", "trace")


# ───────────────────────── утилиты ─────────────────────────
def clamp01(x):
    return max(0.0, min(1.0, float(x)))


def load_json(path, what):
    if not path:
        return None
    if not os.path.isfile(path):
        raise SystemExit(f"[collect_metrics] файл {what} не найден: {path}")
    with open(path, encoding="utf-8") as f:
        txt = f.read().strip()
    if not txt:
        return None
    try:
        return json.loads(txt)
    except json.JSONDecodeError as e:
        raise SystemExit(f"[collect_metrics] {what}: некорректный JSON ({e})")


def load_openapi(path):
    if not path:
        return None
    if not os.path.isfile(path):
        raise SystemExit(f"[collect_metrics] OpenAPI-файл не найден: {path}")
    with open(path, encoding="utf-8") as f:
        txt = f.read()
    if path.lower().endswith((".yaml", ".yml")):
        try:
            import yaml  # type: ignore
        except ImportError:
            raise SystemExit("[collect_metrics] для YAML нужен PyYAML (pip install pyyaml) "
                             "либо передайте OpenAPI в формате JSON")
        return yaml.safe_load(txt)
    return json.loads(txt)


def iter_operations(spec):
    for path, item in (spec.get("paths") or {}).items():
        if not isinstance(item, dict):
            continue
        for m in HTTP_METHODS:
            op = item.get(m)
            if isinstance(op, dict):
                yield path, m, op


# ───────────────────────── метрики ─────────────────────────
def doc_from_openapi(spec, repo):
    """doc.* по ТЗ 2.3.7: покрытие OpenAPI, полнота схем, коды ошибок, CHANGELOG."""
    ops = list(iter_operations(spec))
    n = len(ops)
    if n == 0:
        raise SystemExit("[collect_metrics] в OpenAPI нет операций (paths пуст)")
    described = 0
    with_schema = 0
    with_errors = 0
    for _, _, op in ops:
        responses = op.get("responses") or {}
        if op.get("summary") and op.get("description") and responses:
            described += 1
        # хотя бы один ответ 2xx/default с content-схемой (или 204 без тела — считаем полным)
        ok = False
        for code, r in responses.items():
            if not isinstance(r, dict):
                continue
            c = str(code)
            if c.startswith("2") or c == "default":
                content = r.get("content") or {}
                if c == "204" or any(isinstance(v, dict) and v.get("schema") for v in content.values()):
                    ok = True
        if ok:
            with_schema += 1
        if any(str(c).startswith(("4", "5")) or str(c) == "default" for c in responses):
            with_errors += 1
    def present(*names):
        wanted = {name.lower() for name in names}
        try:
            entries = os.listdir(repo)
        except OSError:
            return 0.0
        for entry in entries:
            if entry.lower() not in wanted:
                continue
            path = os.path.join(repo, entry)
            if os.path.isfile(path) and os.path.getsize(path) > 0:
                return 1.0
        return 0.0

    return {
        "openApiCoverage": round(described / n, 4),
        "schemaCompleteness": round(with_schema / n, 4),
        "errorCodesCoverage": round(with_errors / n, 4),
        "changelogPresence": present("CHANGELOG.md", "CHANGELOG", "CHANGES.md", "HISTORY.md"),
        "readmePresence": present("README.md", "README", "readme.md"),
    }, n


def spectral_score(data, n_ops):
    """comp.openApiCompliance = 1 - min(1, (errors + 0.25*warnings) / max(1, ops))."""
    if data is None:
        return None
    if isinstance(data, dict):  # некоторые версии оборачивают результат
        data = data.get("results", data.get("issues", []))
    errors = sum(1 for d in data if d.get("severity") == 0)
    warns = sum(1 for d in data if d.get("severity") == 1)
    return round(1 - min(1.0, (errors + 0.25 * warns) / max(1, n_ops)), 4), errors, warns


def oasdiff_score(data, n_ops):
    """comp.backwardCompatibility = 1, если breaking нет; иначе max(0, 1 - breaking/ops)."""
    if data is None:
        return 1.0, 0  # пустой вывод oasdiff = изменений, ломающих совместимость, нет
    if isinstance(data, dict):
        data = data.get("changes", [])
    def is_err(c):
        lv = c.get("level")
        return str(lv).lower() in ("3", "err", "error")
    breaking = sum(1 for c in data if is_err(c))
    if breaking == 0:
        return 1.0, 0
    return round(max(0.0, 1 - breaking / max(1, n_ops)), 4), breaking


def count_files(repo):
    n = 0
    skip = {".git", "node_modules", "bin", "obj", ".venv", "__pycache__"}
    for root, dirs, files in os.walk(repo):
        dirs[:] = [d for d in dirs if d not in skip]
        n += len(files)
    return n


def replaceability_checks(repo):
    """port.replaceability — доля из 6 проверок конфигурации (аудит файлов)."""
    def exists(*names):
        return any(os.path.isfile(os.path.join(repo, n)) for n in names)

    def read(*names):
        for n in names:
            p = os.path.join(repo, n)
            if os.path.isfile(p):
                with open(p, encoding="utf-8", errors="ignore") as f:
                    return f.read()
        return ""

    dockerfile = read("Dockerfile")
    compose = read("docker-compose.yml", "docker-compose.yaml", "compose.yml")
    checks = {
        "dockerfile": bool(dockerfile),
        "compose": bool(compose),
        "env_example": exists(".env.example", ".env.sample"),
        "healthcheck": "HEALTHCHECK" in dockerfile or "healthcheck:" in compose,
        "no_latest_tags": bool(dockerfile or compose)
        and not re.search(r"(?im)^\s*(from\s+\S+:latest\b|image:\s*\S+:latest\b)", dockerfile + "\n" + compose)
        and not re.search(r"(?im)^\s*from\s+[^\s:@]+(\s|$)", dockerfile),  # FROM без тега = latest
    }
    # нет жёстко зашитых абсолютных хостов в исходниках (localhost/127.0.0.1 допустимы в тестах/конфиге dev)
    hard = 0
    src = os.path.join(repo, "src")
    pat = re.compile(r"https?://(?!localhost|127\.0\.0\.1|0\.0\.0\.0|\+|\*|schemas\.|www\.w3\.org|json-schema\.org)[a-z0-9.-]+\.[a-z]{2,}", re.I)
    if os.path.isdir(src):
        for root, dirs, files in os.walk(src):
            dirs[:] = [d for d in dirs if d not in ("bin", "obj")]
            for fn in files:
                if fn.endswith((".cs", ".json")) and not fn.endswith(".csproj"):
                    try:
                        with open(os.path.join(root, fn), encoding="utf-8", errors="ignore") as f:
                            if pat.search(f.read()):
                                hard += 1
                    except OSError:
                        pass
    checks["no_hardcoded_hosts"] = hard == 0
    return checks


def docker_stats(container):
    """cpu/mem контейнера в долях 0..1 (mem — от лимита контейнера/хоста)."""
    try:
        out = subprocess.run(
            ["docker", "stats", "--no-stream", "--format", "{{.CPUPerc}}|{{.MemPerc}}", container],
            capture_output=True, text=True, timeout=30, check=True).stdout.strip()
        cpu, mem = out.split("|")
        return clamp01(float(cpu.strip("% ")) / 100), clamp01(float(mem.strip("% ")) / 100)
    except Exception as e:  # noqa: BLE001
        raise SystemExit(f"[collect_metrics] docker stats для '{container}' не удалось: {e}")


# ───────────────────────── main ─────────────────────────
def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--k6", required=True, help="k6_summary.json (tests/load_test.js)")
    ap.add_argument("--openapi", required=True, help="OpenAPI текущей версии (json/yaml)")
    ap.add_argument("--baseline-openapi", help="OpenAPI предыдущей версии (для oasdiff); без него backwardCompatibility не считается")
    ap.add_argument("--spectral", help="вывод `spectral lint -f json`")
    ap.add_argument("--oasdiff", help="вывод `oasdiff breaking -f json`")
    ap.add_argument("--semgrep", help="вывод `semgrep --json` (p/secrets)")
    ap.add_argument("--repo", default=".", help="корень проверяемого репозитория")
    ap.add_argument("--matrix", help="matrix_results.json {passed,total} (scripts/matrix_check.sh)")
    ap.add_argument("--compose-ok", choices=["0", "1"], help="результат docker compose config/build (1 — успешно)")
    ap.add_argument("--container", default=os.environ.get("TARGET_CONTAINER"), help="имя контейнера для docker stats")
    ap.add_argument("--cpu", type=float, help="доля CPU 0..1 (вручную)")
    ap.add_argument("--mem", type=float, help="доля памяти 0..1 (вручную)")
    ap.add_argument("--resource-fallback", type=float, help="явное значение cpu/mem, если замер невозможен (пишет предупреждение)")
    ap.add_argument("--mttr-minutes", type=float, default=(float(os.environ["MTTR_MINUTES"]) if os.environ.get("MTTR_MINUTES") else None))
    ap.add_argument("--out", default="metrics.json")
    ap.add_argument("--warnings-out", default="metrics_warnings.json")
    ap.add_argument("--assess-body-out", default="assess_request.json",
                    help="готовое тело POST /api/quality/assess/{id}: {includeSecurityScan, metrics}")
    ap.add_argument("--include-security-scan", action="store_true",
                    help="попросить backend запустить ZAP-скан в рамках оценки (includeSecurityScan=true)")
    a = ap.parse_args()

    warnings, missing = [], []
    extras = {"sources": {
        "perf": "k6", "rel": "k6", "scal": "k6", "func": "k6",
        "sec": "ZAP", "comp": "k6 / Spectral / oasdiff",
        "doc": "OpenAPI / репозиторий", "port": "репозиторий / semgrep / docker compose"
    }}
    k6 = load_json(a.k6, "k6")
    if not k6:
        raise SystemExit("[collect_metrics] k6-сводка пуста")
    spec = load_openapi(a.openapi)
    if k6.get("stages"):
        extras["stages"] = k6["stages"]

    # --- doc ---
    doc, n_ops = doc_from_openapi(spec, a.repo)

    # --- perf / rel / func / scal / comp из k6 ---
    perf = dict(k6.get("perf") or {})
    rel = dict(k6.get("rel") or {})
    func = dict(k6.get("func") or {})
    scal = dict(k6.get("scal") or {})
    comp = dict(k6.get("comp") or {})

    for grp, name, d in (("perf", "perf", perf), ("rel", "rel", rel), ("func", "func", func)):
        for k, v in list(d.items()):
            if v is None:
                missing.append(f"{name}.{k} (k6 не получил данных)")
    for k in ("throughputScaling", "latencyDegradation"):
        if scal.get(k) is None:
            missing.append(f"scal.{k} (k6 не получил данных)")

    # --- rel.mttrMinutes ---
    if a.mttr_minutes is None:
        rel["mttrMinutes"] = 0
        extras["mttrMeasured"] = False
        warnings.append("rel.mttrMinutes не задан (--mttr-minutes / MTTR_MINUTES): принят 0 — штраф за MTTR не применён")
    else:
        rel["mttrMinutes"] = a.mttr_minutes
        extras["mttrMeasured"] = True

    # --- scal.cpu / mem ---
    if a.cpu is not None and a.mem is not None:
        scal["cpuUsage"], scal["memoryUsage"] = clamp01(a.cpu), clamp01(a.mem)
        extras["resourceSource"] = "manual"
    elif a.container:
        scal["cpuUsage"], scal["memoryUsage"] = docker_stats(a.container)
        extras["resourceSource"] = "docker"
        extras["resourceContainer"] = a.container
    elif a.resource_fallback is not None:
        scal["cpuUsage"] = scal["memoryUsage"] = clamp01(a.resource_fallback)
        extras["resourceSource"] = "fallback"
        warnings.append(f"scal.cpuUsage/memoryUsage: замер недоступен, использовано явное значение --resource-fallback={a.resource_fallback}")
    else:
        missing.append("scal.cpuUsage / scal.memoryUsage (задайте --container, --cpu/--mem или --resource-fallback)")

    # --- comp ---
    if comp.get("interoperability") is None:
        missing.append("comp.interoperability (k6)")
    if comp.get("contentNegotiation") is None:
        missing.append("comp.contentNegotiation (k6)")
    if a.spectral:
        sp = spectral_score(load_json(a.spectral, "Spectral") or [], n_ops)
        comp["openApiCompliance"], sp_err, sp_warn = sp
        extras["spectral"] = {"errors": sp_err, "warnings": sp_warn}
        doc_note = f"Spectral: errors={sp_err}, warnings={sp_warn}"
        warnings.append("info: " + doc_note)
    else:
        missing.append("comp.openApiCompliance (нужен --spectral)")
    if a.baseline_openapi:
        oas = load_json(a.oasdiff, "oasdiff")
        comp["backwardCompatibility"], br = oasdiff_score(oas, n_ops)
        extras["oasdiff"] = {"breaking": br, "changes": oas if isinstance(oas, list) else (oas or {}).get("changes", [])}
        warnings.append(f"info: oasdiff breaking changes={br}")
    else:
        missing.append("comp.backwardCompatibility (нужен --baseline-openapi и --oasdiff)")

    # --- port ---
    port = {}
    if a.matrix:
        m = load_json(a.matrix, "matrix")
        if not m or not m.get("total"):
            missing.append("port.adaptability (matrix_results.json пуст)")
        else:
            port["adaptability"] = round(m["passed"] / m["total"], 4)
            extras["matrix"] = m
    else:
        missing.append("port.adaptability (нужен --matrix)")
    if a.compose_ok is not None:
        port["installability"] = float(a.compose_ok)
    else:
        missing.append("port.installability (нужен --compose-ok)")
    checks = replaceability_checks(a.repo)
    extras["replaceability"] = checks
    port["replaceability"] = round(sum(checks.values()) / len(checks), 4)
    failed = [k for k, v in checks.items() if not v]
    if failed:
        warnings.append("info: не пройдены проверки replaceability: " + ", ".join(failed))
    extras["readmePresent"] = bool(doc.get("readmePresence"))
    if a.semgrep:
        sg = load_json(a.semgrep, "semgrep") or {}
        findings = sg.get("results", [])
        port["hardcodedSecretsCount"] = len(findings)
        extras["secrets"] = [
            {"file": r.get("path"), "line": (r.get("start") or {}).get("line")}
            for r in findings[:80]
        ]
    else:
        missing.append("port.hardcodedSecretsCount (нужен --semgrep)")
    port["totalChecks"] = max(1, count_files(a.repo))

    if missing:
        print("[collect_metrics] ОШИБКА: нет данных для обязательных полей:", file=sys.stderr)
        for m in missing:
            print("  - " + m, file=sys.stderr)
        raise SystemExit(2)

    result = {"perf": perf, "rel": rel, "scal": scal, "func": func,
              "comp": comp, "doc": doc, "port": port}
    with open(a.out, "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, indent=2)
    with open(a.assess_body_out, "w", encoding="utf-8") as f:
        json.dump({
            "includeSecurityScan": a.include_security_scan,
            "metrics": result,
            "warnings": warnings,
            "extras": extras,
        }, f, ensure_ascii=False, indent=2)
    with open(a.warnings_out, "w", encoding="utf-8") as f:
        json.dump(warnings, f, ensure_ascii=False, indent=2)
    print(f"[collect_metrics] OK → {a.out}; операций в OpenAPI: {n_ops}; предупреждений/заметок: {len(warnings)}")
    for w in warnings:
        print("  * " + w)


if __name__ == "__main__":
    main()
