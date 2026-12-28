#!/usr/bin/env python3
import json
import os
import subprocess
import tempfile
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

SCRIPT = "/app/perf.js"
K6 = "/usr/local/bin/k6"
METHODS = {"GET", "HEAD", "OPTIONS", "POST"}


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path != "/health":
            self.send_error(404)
            return
        self._json(200, {"ok": True})

    def do_POST(self):
        if self.path != "/run":
            self.send_error(404)
            return
        try:
            body = json.loads(self._read_body() or b"{}")
        except json.JSONDecodeError:
            self._json(400, {"error": "некорректный JSON"})
            return
        url = str(body.get("url") or "")
        method = str(body.get("method") or "GET").upper()
        if not (url.startswith("http://") or url.startswith("https://")):
            self._json(400, {"error": "url должен быть http или https"})
            return
        if method not in METHODS:
            self._json(400, {"error": "метод не поддерживается"})
            return
        try:
            latency = run_k6("latency", url, method, body)
            load = run_k6("load", url, method, body)
            stages = run_k6("stages", url, method, body, 90)
            func = run_k6("func", url, method, body)
        except Exception as ex:
            self._json(502, {"error": str(ex)})
            return
        self._json(200, {
            "p50Ms": metric(latency, "http_req_duration", "med"),
            "p95Ms": metric(latency, "http_req_duration", "p(95)"),
            "p99Ms": metric_or_none(latency, "http_req_duration", "p(99)"),
            "ttfbMs": metric(latency, "http_req_waiting", "med"),
            "errorRate": error_rate(latency),
            "rps": metric(load, "http_reqs", "rate"),
            "stages": {
                "low": stage_point(stages, "low", 1),
                "mid": stage_point(stages, "mid", 4),
                "high": stage_point(stages, "high", 8),
            },
            "func": {
                "completeness": rate(load, "m_documented_status"),
                "correctness": rate(load, "m_correct"),
                "contractConformance": rate(load, "m_contract"),
                "httpCompliance": combined_rate(load, func, "m_http_compliance"),
                "idempotency": rate(func, "m_idempotency"),
            },
        })

    def log_message(self, fmt, *args):
        return

    def _read_body(self):
        length = self.headers.get("Content-Length")
        if length is not None:
            return self.rfile.read(int(length))
        if "chunked" not in (self.headers.get("Transfer-Encoding") or "").lower():
            return b""
        parts = []
        while True:
            line = self.rfile.readline()
            if not line:
                break
            size = int(line.split(b";", 1)[0].strip() or b"0", 16)
            if size == 0:
                while True:
                    trailer = self.rfile.readline()
                    if trailer in (b"\r\n", b"\n", b""):
                        break
                break
            parts.append(self.rfile.read(size))
            self.rfile.readline()
        return b"".join(parts)

    def _json(self, status, payload):
        raw = json.dumps(payload).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)


def run_k6(phase, url, method, body, timeout=60):
    env = os.environ.copy()
    env.update({
        "TARGET_URL": url,
        "METHOD": method,
        "PHASE": phase,
        "AUTHORIZATION": str(body.get("authorization") or ""),
        "LATENCY_SAMPLES": str(clamp(body.get("latencySamples"), 5, 40, 20)),
        "ITERATIONS": str(clamp(body.get("iterations"), 8, 200, 40)),
        "VUS": str(clamp(body.get("vus"), 1, 32, 8)),
    })
    with tempfile.TemporaryDirectory() as folder:
        summary = os.path.join(folder, "summary.json")
        proc = subprocess.run(
            [K6, "run", "--quiet", "--address", "127.0.0.1:0", "--summary-export", summary, SCRIPT],
            env=env,
            capture_output=True,
            text=True,
            timeout=timeout,
        )
        if proc.returncode not in (0, 99) or not os.path.exists(summary):
            detail = (proc.stderr or proc.stdout or "k6 завершился с ошибкой").strip()
            raise RuntimeError(detail[-400:])
        with open(summary, encoding="utf-8") as handle:
            return json.load(handle)


def samples(summary, name):
    values = summary.get("metrics", {}).get(name, {})
    if isinstance(values, dict) and "values" in values:
        values = values["values"]
    if not isinstance(values, dict):
        return 0, 0
    try:
        return int(values.get("passes") or 0), int(values.get("fails") or 0)
    except (TypeError, ValueError):
        return 0, 0


def ratio(passes, fails):
    total = passes + fails
    if total == 0:
        return None
    return passes / total


def rate(summary, name):
    return ratio(*samples(summary, name))


def combined_rate(left, right, name):
    left_passes, left_fails = samples(left, name)
    right_passes, right_fails = samples(right, name)
    return ratio(left_passes + right_passes, left_fails + right_fails)


def error_rate(summary):
    """Доля ошибок. В файле --summary-export k6 хранит долю под ключом value, а не rate.
    Отсутствие значения — ошибка замера, а не ноль ошибок."""
    value = metric_or_none(summary, "http_req_failed", "value")
    if value is None:
        raise RuntimeError("k6 не вернул долю ошибок http_req_failed")
    return value


def metric(summary, name, key):
    value = metric_or_none(summary, name, key)
    return 0.0 if value is None else value


def metric_or_none(summary, name, key):
    values = summary.get("metrics", {}).get(name, {})
    if isinstance(values, dict) and "values" in values:
        values = values["values"]
    if not isinstance(values, dict) or values.get(key) is None:
        return None
    try:
        return float(values.get(key))
    except (TypeError, ValueError):
        return None


def stage_point(summary, name, vus):
    count = metric_or_none(summary, f"stage_{name}_reqs", "count")
    p95 = metric_or_none(summary, f"stage_{name}", "p(95)")
    if count is None or p95 is None:
        return None
    return {"rps": count / 6.0, "p95Ms": p95, "vus": vus}


def clamp(value, low, high, default):
    try:
        number = int(value)
    except (TypeError, ValueError):
        number = default
    return min(high, max(low, number))


if __name__ == "__main__":
    ThreadingHTTPServer(("0.0.0.0", 6565), Handler).serve_forever()
