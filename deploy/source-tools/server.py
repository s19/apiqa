#!/usr/bin/env python3
import hashlib
import json
import os
import re
import shutil
import subprocess
import tempfile
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import quote, urlparse, urlunparse

ROOT = os.path.abspath(os.environ.get("SOURCE_ROOT", "/sources"))
SPEC_CACHE = os.path.abspath(os.environ.get("SPEC_CACHE", "/var/spec-cache"))
RULESET = os.path.join(os.path.dirname(os.path.abspath(__file__)), ".spectral.yaml")
HOST_PREFIX = os.environ.get("SOURCE_HOST_PREFIX", "C:/Projects").replace("\\", "/").rstrip("/")
EXTRA_PREFIX = os.environ.get("SOURCE_EXTRA_PREFIX", "").replace("\\", "/").rstrip("/")
EXTRA_ROOT = os.path.abspath(os.environ.get("SOURCE_EXTRA_ROOT", "/sources-extra"))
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
            self._json(200, analyze(
                source,
                str(body.get("username") or body.get("token") or ""),
                str(body.get("password") or ""),
                str(body.get("openApiUrl") or ""),
                str(body.get("localSource") or "")))
        except Exception as ex:
            self._json(502, {"error": redact(str(ex), body)[:400]})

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


def redact(text, body):
    for key in ("password", "token", "username"):
        raw = str(body.get(key) or "")
        if raw:
            text = text.replace(raw, "")
            text = text.replace(quote(raw, safe=""), "")
    return text


def analyze(source, username, password, open_api_url, local_source=""):
    warnings = []
    cleanup = None
    local_source = (local_source or "").strip()
    if source.startswith("http://") or source.startswith("https://"):
        try:
            repo, cleanup = clone_repo(source, username, password)
        except Exception:
            fallback = ready_local(local_source)
            if fallback:
                warnings.append("исходники: не удалось клонировать GitLab, взят локальный каталог")
                repo = fallback
            elif local_source:
                raise RuntimeError("не удалось клонировать GitLab, локальный каталог пуст или недоступен")
            else:
                raise RuntimeError("не удалось клонировать GitLab")
    else:
        repo = local_dir(source)
    try:
        spec = None
        spectral = None
        diff = None
        diff_failed = False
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
            diff = breaking(repo, spec, open_api_url or source) if spec else None
            if spec and diff is None:
                warnings.append("oasdiff: нет предыдущей версии спецификации")
        except Exception as ex:
            diff_failed = True
            warnings.append("oasdiff: " + str(ex)[:300])
        try:
            secrets = scan_secrets(repo)
            if secrets.get("fallback"):
                warnings.append("semgrep: проверка не завершилась, секреты посчитаны по исходникам")
        except Exception as ex:
            warnings.append("semgrep: " + str(ex)[:300])
        portable = replaceability(repo)
        return {
            "spectral": spectral,
            "oasdiff": diff,
            "oasdiffFailed": diff_failed,
            "semgrep": secrets,
            "changelog": 1 if has_changelog(repo) else 0,
            "readme": 1 if has_readme(repo) else 0,
            "replaceability": portable["score"],
            "replaceabilityChecks": portable["checks"],
            "installability": 1 if has_compose(repo) else 0,
            "adaptability": adaptability(repo),
            "warnings": warnings,
        }
    finally:
        if cleanup:
            shutil.rmtree(cleanup, ignore_errors=True)


def ready_local(source):
    if not source:
        return None
    try:
        full = local_dir(source)
    except Exception:
        return None
    return full if has_files(full) else None


def has_files(root):
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP]
        if filenames:
            return True
    return False


def local_dir(source):
    raw = source.replace("\\", "/").rstrip("/")
    mounts = [(HOST_PREFIX, ROOT)]
    if EXTRA_PREFIX:
        mounts.append((EXTRA_PREFIX, EXTRA_ROOT))
    for prefix, root in mounts:
        if raw.lower() == prefix.lower() or raw.lower().startswith(prefix.lower() + "/"):
            rel = raw[len(prefix):].lstrip("/")
            full = os.path.abspath(os.path.join(root, rel))
            if os.path.commonpath([os.path.abspath(root), full]) != os.path.abspath(root):
                raise RuntimeError("путь выходит за каталог исходников")
            if not os.path.isdir(full):
                raise RuntimeError("каталог исходников не найден")
            return full
    if raw.startswith("/sources"):
        full = os.path.abspath(raw)
        if os.path.commonpath([ROOT, full]) != ROOT:
            raise RuntimeError("путь выходит за каталог исходников")
        if not os.path.isdir(full):
            raise RuntimeError("каталог исходников не найден")
        return full
    raise RuntimeError("путь должен быть внутри смонтированного каталога исходников")


def clone_repo(source, username, password):
    url = source.split("/-/")[0].rstrip("/")
    if not url.endswith(".git"):
        url += ".git"
    parsed = urlparse(url)
    user = (username or "").strip()
    if user and parsed.hostname:
        netloc = f"{quote(user, safe='')}:{quote(password or '', safe='')}@{parsed.hostname}"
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


def spectral_json(raw):
    start = raw.find("[")
    obj = raw.find("{")
    if obj >= 0 and (start < 0 or obj < start):
        start = obj
    end = max(raw.rfind("]"), raw.rfind("}"))
    if start < 0 or end < start:
        raise RuntimeError("Spectral не вернул JSON")
    return raw[start:end + 1]


def lint(spec):
    proc = run(["spectral", "lint", spec, "--ruleset", RULESET, "-f", "json"], timeout=120, check=False)
    raw = (proc.stdout or "").strip()
    if proc.returncode not in (0, 1) or not raw:
        raise RuntimeError((proc.stderr or "Spectral не выполнился").strip()[-300:])
    try:
        data = json.loads(spectral_json(raw))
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


def cache_file(key):
    os.makedirs(SPEC_CACHE, exist_ok=True)
    name = hashlib.sha256(key.encode("utf-8")).hexdigest()[:20]
    return os.path.join(SPEC_CACHE, name + ".json")


def remember_spec(key, spec):
    if not key:
        return
    dest = cache_file(key)
    if os.path.abspath(spec) == os.path.abspath(dest):
        return
    shutil.copyfile(spec, dest)


def git_baseline(repo, spec):
    if not os.path.isdir(os.path.join(repo, ".git")):
        return None
    try:
        rel = os.path.relpath(spec, repo).replace("\\", "/")
    except ValueError:
        return None
    if rel.startswith("../"):
        return None
    prev = run(["git", "-C", repo, "show", f"HEAD~1:{rel}"], timeout=20, check=False)
    if prev.returncode != 0 or not prev.stdout.strip():
        return None
    baseline = os.path.join(tempfile.mkdtemp(prefix="diff-"), "baseline")
    with open(baseline, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(prev.stdout)
    return baseline


def breaking(repo, spec, cache_key=""):
    baseline = git_baseline(repo, spec)
    if baseline is None and cache_key:
        previous = cache_file(cache_key)
        if os.path.isfile(previous):
            baseline = previous
    if baseline is None:
        remember_spec(cache_key, spec)
        return None
    try:
        return diff_specs(baseline, spec)
    finally:
        remember_spec(cache_key, spec)


BOUND_KEYS = {"maxLength", "minLength", "maxItems", "minItems", "maxProperties", "minProperties"}


def strip_negative_bounds(node):
    changed = False
    if isinstance(node, dict):
        for key in list(node):
            value = node[key]
            if key in BOUND_KEYS and isinstance(value, (int, float)) and value < 0:
                del node[key]
                changed = True
            elif strip_negative_bounds(value):
                changed = True
    elif isinstance(node, list):
        for item in node:
            if strip_negative_bounds(item):
                changed = True
    return changed


def soften_spec(spec):
    with open(spec, encoding="utf-8") as handle:
        doc = json.load(handle)
    if not strip_negative_bounds(doc):
        return spec
    dest = os.path.join(tempfile.mkdtemp(prefix="spec-soft-"), "openapi.json")
    with open(dest, "w", encoding="utf-8") as handle:
        json.dump(doc, handle)
    return dest


def diff_specs(baseline, spec):
    baseline = soften_spec(baseline)
    spec = soften_spec(spec)
    proc = run(["oasdiff", "breaking", baseline, spec, "-f", "json"], timeout=60, check=False)
    if proc.returncode not in (0, 1) or not (proc.stdout or "").strip():
        detail = (proc.stderr or proc.stdout or "oasdiff не сравнил спецификации").strip()
        raise RuntimeError(detail[-300:])
    try:
        data = json.loads(proc.stdout)
    except json.JSONDecodeError as ex:
        raise RuntimeError(f"oasdiff не вернул JSON: {ex}") from ex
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


def parse_json_object(raw):
    text = (raw or "").strip()
    if not text:
        return None
    decoder = json.JSONDecoder()
    index = 0
    first = None
    while True:
        start = text.find("{", index)
        if start < 0:
            return first
        try:
            data, end = decoder.raw_decode(text[start:])
        except json.JSONDecodeError:
            index = start + 1
            continue
        if isinstance(data, dict):
            if "results" in data:
                return data
            first = first or data
        index = start + max(end, 1)


SECRET_RE = re.compile(
    r"(?i)(password|passwd|secret|api[_-]?key|access[_-]?token|private[_-]?key)\s*[:=]\s*['\"][^'\"]{8,}['\"]"
)
CODE_EXT = {".cs", ".js", ".ts", ".tsx", ".jsx", ".json", ".yml", ".yaml", ".env", ".xml", ".config", ".properties", ".py", ".java", ".php"}


def semgrep_report(raw):
    data = parse_json_object(raw)
    return data if isinstance(data, dict) and "results" in data else None


def scan_secrets(root):
    proc = run([
        "semgrep", "--config", "p/secrets", "--json", "--quiet", "--metrics=off",
        "--timeout", "0", "--timeout-threshold", "0",
        "--exclude", "node_modules", "--exclude", ".git", "--exclude", "bin", "--exclude", "obj",
        "--exclude", "tests", "--exclude", "test", root
    ], timeout=None, check=False)
    data = semgrep_report(proc.stdout) or semgrep_report(proc.stderr)
    if data is not None and "results" in data:
        findings = []
        for item in (data.get("results") or [])[:40]:
            path = item.get("path") or ""
            if path.startswith(root):
                path = os.path.relpath(path, root)
            findings.append({"file": path.replace("\\", "/"), "line": (item.get("start") or {}).get("line")})
        return {"count": len(data.get("results") or []), "files": count_files(root), "findings": findings}
    return local_secrets(root)


def is_test_dir(name):
    low = name.lower()
    return low in {"test", "tests", "__tests__"} or low.endswith("tests")


def is_test_file(name):
    low = name.lower()
    return low.endswith("tests.cs") or low.endswith("test.cs") or ".test." in low or ".spec." in low


def local_secrets(root):
    findings = []
    files = 0
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP and not is_test_dir(d)]
        for name in filenames:
            if os.path.splitext(name)[1].lower() not in CODE_EXT or is_test_file(name):
                continue
            path = os.path.join(dirpath, name)
            try:
                if os.path.getsize(path) > 200000:
                    continue
                with open(path, encoding="utf-8", errors="ignore") as handle:
                    text = handle.read()
            except OSError:
                continue
            files += 1
            for number, line in enumerate(text.splitlines(), 1):
                if not SECRET_RE.search(line):
                    continue
                findings.append({"file": os.path.relpath(path, root).replace("\\", "/"), "line": number})
                break
    return {"count": len(findings), "files": max(1, files), "findings": findings[:40], "fallback": True}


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


FROM_RE = re.compile(r"(?im)^\s*FROM\s+(?!--)(\S+)")
STAGE_RE = re.compile(r"(?im)^\s*FROM\s+(?!--)\S+(?:\s+AS\s+(\S+))?")
IMAGE_RE = re.compile(r"(?im)^\s*image:\s*['\"]?([^'\"\s#]+)")


def is_migrate_image(ref):
    name = (ref or "").strip().split("@", 1)[0]
    repo = name.rsplit("/", 1)[-1].split(":", 1)[0].lower()
    return "-migrate" in repo


def pin_ok(ref):
    ref = (ref or "").strip()
    if not ref or ref.lower() == "scratch":
        return True
    if "@sha256:" in ref.lower():
        return True
    last = ref.split("@", 1)[0].rsplit("/", 1)[-1]
    if ":" not in last:
        return False
    tag = last.rsplit(":", 1)[-1].lower()
    if "$" in tag or "{" in tag or tag == "latest":
        return True
    if tag in ("main", "master"):
        return False
    return True


def adaptability(root):
    refs = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP]
        for name in filenames:
            low = name.lower()
            path = os.path.join(dirpath, name)
            if low == "dockerfile" or low.startswith("dockerfile."):
                kind = "docker"
            elif low in ("docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml") or low.startswith("docker-compose."):
                kind = "compose"
            else:
                continue
            try:
                if os.path.getsize(path) > 400000:
                    continue
                with open(path, encoding="utf-8", errors="ignore") as handle:
                    text = handle.read()
            except OSError:
                continue
            if kind == "docker":
                stages = {match.group(1).lower() for match in STAGE_RE.finditer(text) if match.group(1)}
                refs.extend((match.group(1), match.group(1).lower() in stages or pin_ok(match.group(1))) for match in FROM_RE.finditer(text))
            else:
                refs.extend((match.group(1), pin_ok(match.group(1))) for match in IMAGE_RE.finditer(text))
    refs = [item for item in refs if not is_migrate_image(item[0])]
    if not refs:
        return None
    items = [{"name": ref, "ok": ok} for ref, ok in refs[:24]]
    score = round(sum(1 for _, ok in refs if ok) / len(refs), 4)
    return {"score": score, "images": items}


def replaceability(root):
    names = set()
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP]
        for name in filenames:
            low = name.lower()
            if low in (".env.example", ".env.sample", "dockerfile", "docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml"):
                names.add(low)
    checks = {
        "envExample": ".env.example" in names or ".env.sample" in names,
        "docker": any(item == "dockerfile" or item.startswith("docker-compose") or item.startswith("compose.") for item in names),
    }
    return {
        "score": round(sum(1 for item in checks.values() if item) / len(checks), 4),
        "checks": checks,
    }


def has_compose(root):
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP]
        for name in filenames:
            low = name.lower()
            if low not in ("docker-compose.yml", "docker-compose.yaml", "compose.yml", "compose.yaml") and not low.startswith("docker-compose."):
                continue
            path = os.path.join(dirpath, name)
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
