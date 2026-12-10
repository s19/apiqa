#!/usr/bin/env python3
import json
import os
import shutil
import subprocess
import tempfile
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlparse, urlunparse

ROOT = os.path.abspath(os.environ.get("SOURCE_ROOT", "/sources"))
HOST_PREFIX = os.environ.get("SOURCE_HOST_PREFIX", "C:/Projects").replace("\\", "/").rstrip("/")
SKIP = {"node_modules", ".git", "bin", "obj", "dist", ".vs", "packages"}
SPEC_NAMES = {
    "openapi.json", "openapi.yaml", "openapi.yml",
    "swagger.json", "swagger.yaml", "swagger.yml",
}


class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        if self.path != "/health":
            self.send_error(404)
            return
        self._json(200, {"ok": True})

    def do_POST(self):
        if self.path != "/analyze":
            self.send_error(404)
            return
        try:
            body = json.loads(self._read_body() or b"{}")
        except json.JSONDecodeError:
            self._json(400, {"error": "некорректный JSON"})
            return
        source = str(body.get("source") or "").strip()
        if not source:
            self._json(400, {"error": "не указан путь или GitLab"})
            return
        try:
            self._json(200, analyze(source, str(body.get("token") or ""), str(body.get("openApiUrl") or "")))
        except Exception as ex:
            self._json(502, {"error": str(ex).replace(str(body.get("token") or "___"), "")[:400]})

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
        raw = json.dumps(payload, ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)


def analyze(source, token, open_api_url):
    warnings = []
    cleanup = None
    if source.startswith("http://") or source.startswith("https://"):
        repo, cleanup = clone_repo(source, token)
    else:
        repo = local_dir(source)
    try:
        spec = None
        spectral = None
        diff = None
        secrets = None
        try:
            spec = find_spec(repo)
            if spec is None and open_api_url.startswith("http"):
                spec = download_spec(open_api_url, repo)
                warnings.append("Spectral: файл спецификации в исходниках не найден, взят OpenAPI URL")
            if spec is None:
                warnings.append("Spectral: OpenAPI файл не найден")
            elif spec:
                spectral = lint(spec)
        except Exception as ex:
            warnings.append("Spectral: " + str(ex)[:300])
        try:
            diff = breaking(repo, spec) if spec else None
            if spec and diff is None:
                warnings.append("oasdiff: нет предыдущей версии спецификации")
        except Exception as ex:
            warnings.append("oasdiff: " + str(ex)[:300])
        try:
            secrets = scan_secrets(repo)
            if secrets is None:
                warnings.append("semgrep: проверка секретов не выполнена")
        except Exception as ex:
            warnings.append("semgrep: " + str(ex)[:300])
        return {
            "spectral": spectral,
            "oasdiff": diff,
            "semgrep": secrets,
            "changelog": 1 if has_changelog(repo) else 0,
            "readme": 1 if has_readme(repo) else 0,
            "warnings": warnings,
        }
    finally:
        if cleanup:
            shutil.rmtree(cleanup, ignore_errors=True)


def local_dir(source):
    raw = source.replace("\\", "/")
    prefix = HOST_PREFIX.lower()
    if raw.lower().startswith(prefix):
        rel = raw[len(HOST_PREFIX):].lstrip("/")
        full = os.path.abspath(os.path.join(ROOT, rel))
    elif raw.startswith("/sources"):
        full = os.path.abspath(raw)
    else:
        raise RuntimeError("путь должен быть внутри смонтированного каталога исходников")
    if os.path.commonpath([ROOT, full]) != ROOT:
        raise RuntimeError("путь выходит за каталог исходников")
    if not os.path.isdir(full):
        raise RuntimeError("каталог исходников не найден")
    return full


def clone_repo(source, token):
    url = source.split("/-/")[0].rstrip("/")
    if not url.endswith(".git"):
        url += ".git"
    parsed = urlparse(url)
    if token and parsed.hostname:
        netloc = f"oauth2:{token}@{parsed.hostname}"
        if parsed.port:
            netloc += f":{parsed.port}"
        url = urlunparse(parsed._replace(netloc=netloc))
    dest = tempfile.mkdtemp(prefix="src-")
    try:
        run(["git", "clone", "--depth", "2", url, dest], timeout=90)
    except Exception:
        shutil.rmtree(dest, ignore_errors=True)
        raise RuntimeError("не удалось клонировать GitLab")
    return dest, dest


def find_spec(root):
    depth_root = root.rstrip(os.sep).count(os.sep)
    for dirpath, dirs, files in os.walk(root):
        if dirpath.count(os.sep) - depth_root > 4:
            dirs.clear()
            continue
        dirs[:] = [d for d in dirs if d not in SKIP]
        for name in files:
            if name.lower() in SPEC_NAMES:
                return os.path.join(dirpath, name)
    return None


def download_spec(url, root):
    dest = os.path.join(tempfile.mkdtemp(prefix="spec-"), "openapi.downloaded.json")
    urllib.request.urlretrieve(url, dest)
    return dest


def lint(spec):
    proc = run(["spectral", "lint", spec, "--ruleset", "spectral:oas", "-f", "json"], timeout=60, check=False)
    if proc.returncode not in (0, 1) or not (proc.stdout or "").strip():
        raise RuntimeError((proc.stderr or "Spectral не выполнился").strip()[-300:])
    try:
        data = json.loads(proc.stdout)
    except json.JSONDecodeError:
        raise RuntimeError("Spectral не вернул JSON")
    if isinstance(data, dict):
        data = data.get("results", data.get("issues", []))
    errors = sum(1 for item in data if item.get("severity") == 0)
    warns = sum(1 for item in data if item.get("severity") == 1)
    ops = max(1, count_ops(spec))
    compliance = round(1 - min(1.0, (errors + 0.25 * warns) / ops), 4)
    return {"errors": errors, "warnings": warns, "compliance": compliance}


def count_ops(spec):
    try:
        with open(spec, encoding="utf-8") as handle:
            text = handle.read()
        if text.lstrip().startswith("{"):
            doc = json.loads(text)
            return sum(1 for item in (doc.get("paths") or {}).values() if isinstance(item, dict) for key in item if key.lower() in {"get", "post", "put", "patch", "delete", "head", "options"})
    except Exception:
        return 1
    return max(1, text.count("\n  /"))


def breaking(repo, spec):
    if not os.path.isdir(os.path.join(repo, ".git")):
        return None
    rel = os.path.relpath(spec, repo).replace("\\", "/")
    prev = run(["git", "-C", repo, "show", f"HEAD~1:{rel}"], timeout=20, check=False)
    if prev.returncode != 0 or not prev.stdout.strip():
        return None
    baseline = os.path.join(tempfile.mkdtemp(prefix="diff-"), "baseline")
    with open(baseline, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(prev.stdout)
    proc = run(["oasdiff", "breaking", baseline, spec, "-f", "json"], timeout=30, check=False)
    if proc.returncode not in (0, 1) or not (proc.stdout or "").strip():
        return None
    try:
        data = json.loads(proc.stdout)
    except json.JSONDecodeError:
        return None
    if isinstance(data, dict):
        data = data.get("changes", [])
    changes = []
    breaking_count = 0
    for item in data:
        level = str(item.get("level", "")).lower()
        if level in {"3", "err", "error"}:
            breaking_count += 1
        changes.append({
            "method": item.get("method") or item.get("operation"),
            "path": item.get("path") or item.get("id"),
            "text": item.get("text") or item.get("description") or item.get("section"),
        })
    ops = max(1, count_ops(spec))
    compatibility = 1.0 if breaking_count == 0 else round(max(0.0, 1 - breaking_count / ops), 4)
    return {"breaking": breaking_count, "compatibility": compatibility, "changes": changes[:40]}


def scan_secrets(root):
    proc = run([
        "semgrep", "--config", "p/secrets", "--json", "--quiet", "--metrics=off",
        "--timeout", "20", "--exclude", "node_modules", "--exclude", ".git", "--exclude", "bin", "--exclude", "obj", root
    ], timeout=120, check=False)
    if proc.returncode not in (0, 1) or not proc.stdout.strip():
        return None
    try:
        data = json.loads(proc.stdout)
    except json.JSONDecodeError:
        return None
    findings = []
    for item in (data.get("results") or [])[:40]:
        path = item.get("path") or ""
        if path.startswith(root):
            path = os.path.relpath(path, root)
        findings.append({"file": path.replace("\\", "/"), "line": (item.get("start") or {}).get("line")})
    return {"count": len(data.get("results") or []), "files": count_files(root), "findings": findings}


def count_files(root):
    total = 0
    depth_root = root.rstrip(os.sep).count(os.sep)
    for dirpath, dirs, files in os.walk(root):
        if dirpath.count(os.sep) - depth_root > 6:
            dirs.clear()
            continue
        dirs[:] = [d for d in dirs if d not in SKIP]
        total += len(files)
        if total > 5000:
            return total
    return max(1, total)


def has_named_file(root, names):
    wanted = {name.lower() for name in names}
    try:
        entries = os.listdir(root)
    except OSError:
        return False
    for entry in entries:
        if entry.lower() not in wanted:
            continue
        path = os.path.join(root, entry)
        if os.path.isfile(path) and os.path.getsize(path) > 0:
            return True
    return False


def has_changelog(root):
    return has_named_file(root, ("CHANGELOG.md", "CHANGELOG", "CHANGES.md", "HISTORY.md"))


def has_readme(root):
    return has_named_file(root, ("README.md", "README", "readme.md"))


def run(args, timeout, check=True):
    proc = subprocess.run(args, capture_output=True, text=True, timeout=timeout)
    if check and proc.returncode != 0:
        detail = (proc.stderr or proc.stdout or "команда завершилась с ошибкой").strip()
        raise RuntimeError(detail[-300:])
    return proc


if __name__ == "__main__":
    ThreadingHTTPServer(("0.0.0.0", 6570), Handler).serve_forever()
