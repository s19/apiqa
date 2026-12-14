// tests/load_test.js — k6-тест для оценки API по ТЗ.
// 8 групп ISO 25010: Perf, Rel, Scal, Func, Sec, Comp, Doc, Port.
// Этот сценарий собирает нагрузку для Perf/Rel/Scal/Func/Comp; Sec/Doc/Port — ZAP и collect_metrics.
//
// Запуск:
//   k6 run -e TARGET_URL=https://api.example.com/v1/users -e REQUIRED_FIELDS=id,name tests/load_test.js
//
// Параметры (env):
//   TARGET_URL          (обяз.) полный URL проверяемого эндпоинта
//   METHOD              GET | POST | PUT | DELETE (по умолчанию GET)
//   REQUEST_BODY        JSON-тело для POST/PUT
//   EXPECTED_STATUSES   ожидаемые успешные статусы, через запятую (по умолчанию 200)
//   DOCUMENTED_STATUSES статусы, описанные в OpenAPI (по умолчанию 200,201,204,400,401,403,404,405,406,409,415,429)
//   TARGET_AUTH_HEADER  заголовок авторизации ПРОВЕРЯЕМОГО API, формат "Name: value" (не ключ backend!)
//   SCHEMA_FILE         путь к JSON Schema ответа (простое подмножество: type/properties/required/items/enum)
//   REQUIRED_FIELDS     альтернатива SCHEMA_FILE: обязательные поля ответа через запятую
//   VUS_LOW / VUS_MID / VUS_HIGH   число VU на ступенях (5 / 15 / 30)
//   STAGE_SEC           длительность каждой ступени в секундах (20)
//   SLA_P95_MS          порог p95 для thresholds (500)
//   SUMMARY_FILE        куда писать JSON для scripts/collect_metrics.py (k6_summary.json)
//
// Код возврата k6 = 99 при нарушении thresholds — это информация, решение принимает Quality Gate.

import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate } from 'k6/metrics';

const env = (k, d) => (__ENV[k] !== undefined && __ENV[k] !== '' ? __ENV[k] : d);
const TARGET_URL = env('TARGET_URL', '');
if (!TARGET_URL) throw new Error('Не задан TARGET_URL');
const METHOD = env('METHOD', 'GET').toUpperCase();
const BODY = env('REQUEST_BODY', null);
const EXPECTED = env('EXPECTED_STATUSES', '200').split(',').map(s => parseInt(s.trim(), 10));
const DOCUMENTED = env('DOCUMENTED_STATUSES', '200,201,204,400,401,403,404,405,406,409,415,429')
  .split(',').map(s => parseInt(s.trim(), 10)).concat(EXPECTED);
const VUS = { low: +env('VUS_LOW', 5), mid: +env('VUS_MID', 15), high: +env('VUS_HIGH', 30) };
const STAGE = +env('STAGE_SEC', 20);
const SLA_P95 = +env('SLA_P95_MS', 500);
const SUMMARY_FILE = env('SUMMARY_FILE', 'k6_summary.json');
const SCHEMA = env('SCHEMA_FILE', '') ? JSON.parse(open(env('SCHEMA_FILE', ''))) : null;
const REQUIRED = env('REQUIRED_FIELDS', '') ? env('REQUIRED_FIELDS', '').split(',').map(s => s.trim()) : [];
if (!SCHEMA && REQUIRED.length === 0) {
  throw new Error('Для Func.contractConformance задайте SCHEMA_FILE или REQUIRED_FIELDS');
}

const baseHeaders = { Accept: 'application/json' };
if (BODY) baseHeaders['Content-Type'] = 'application/json';
const authLine = env('TARGET_AUTH_HEADER', '');
if (authLine.includes(':')) {
  const i = authLine.indexOf(':');
  baseHeaders[authLine.slice(0, i).trim()] = authLine.slice(i + 1).trim();
}

// Rate-метрики → поля метрик ТЗ
const mAvail = new Rate('m_availability');       // Rel.availability
const mDoc = new Rate('m_documented_status');    // Func.completeness
const mCorrect = new Rate('m_correct');          // Func.correctness
const mContract = new Rate('m_contract');        // Func.contractConformance
const mHttp = new Rate('m_http_compliance');     // Func.httpCompliance
const mIdem = new Rate('m_idempotency');         // Func.idempotency
const mInterop = new Rate('m_interop');          // Comp.interoperability
const mNego = new Rate('m_content_negotiation'); // Comp.contentNegotiation
const mFault = new Rate('m_fault_tolerance');    // Rel.faultTolerance
const mIntegrity = new Rate('m_data_integrity'); // Rel.dataIntegrity

http.setResponseCallback(http.expectedStatuses({ min: 200, max: 399 }));

const loadScenario = (name, vus, start) => ({
  executor: 'constant-vus', vus, duration: `${STAGE}s`, startTime: `${start}s`, gracefulStop: '5s',
  exec: 'load', tags: { phase: 'load', stage: name },
});
export const options = {
  scenarios: {
    probes: { executor: 'shared-iterations', vus: 1, iterations: 1, exec: 'probes', tags: { phase: 'probe' } },
    load_low: loadScenario('low', VUS.low, 4),
    load_mid: loadScenario('mid', VUS.mid, 4 + STAGE + 6),
    load_high: loadScenario('high', VUS.high, 4 + 2 * (STAGE + 6)),
  },
  thresholds: {
    'http_req_duration{phase:load}': [`p(95)<${SLA_P95}`],
    'http_req_failed{phase:load}': ['rate<0.01'],
    // пустые thresholds нужны, чтобы k6 вывел подметрики по ступеням в summary
    'http_req_duration{stage:low}': ['max>=0'], 'http_req_duration{stage:mid}': ['max>=0'], 'http_req_duration{stage:high}': ['max>=0'],
    'http_reqs{stage:low}': ['count>=0'], 'http_reqs{stage:mid}': ['count>=0'], 'http_reqs{stage:high}': ['count>=0'],
    'http_req_waiting{phase:load}': ['max>=0'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'max', 'p(90)', 'p(95)', 'p(99)'],
};

// ── Мини-валидатор JSON Schema ───────────────────────────────────────────
function validate(schema, v) {
  if (!schema || typeof schema !== 'object') return true;
  if (schema.enum && !schema.enum.includes(v)) return false;
  const t = schema.type;
  if (v === null) return t === 'null' || schema.nullable === true || (Array.isArray(t) && t.includes('null'));
  const types = Array.isArray(t) ? t : (t ? [t] : []);
  const actual = Array.isArray(v) ? 'array' : (Number.isInteger(v) ? 'integer' : typeof v);
  if (types.length && !types.some(x => x === actual || (x === 'number' && actual === 'integer'))) return false;
  if (actual === 'object') {
    for (const r of schema.required || []) if (!(r in v)) return false;
    for (const [k, s] of Object.entries(schema.properties || {})) if (k in v && !validate(s, v[k])) return false;
  }
  if (actual === 'array' && schema.items) return v.every(x => validate(schema.items, x));
  return true;
}

function contractOk(res) {
  let body;
  try { body = res.json(); } catch (e) { return false; }
  if (SCHEMA) return validate(SCHEMA, body);
  const first = Array.isArray(body) ? body[0] : body;
  if (first === undefined) return true; // пустой список допустим
  return REQUIRED.every(f => first && typeof first === 'object' && f in first);
}

const call = (method, url, body, headers, tags) =>
  http.request(method, url, body, { headers: Object.assign({}, baseHeaders, headers || {}), tags: tags || {}, timeout: '30s' });
const isJson = res => /json/i.test(res.headers['Content-Type'] || '');
const noSrv = res => res.status > 0 && res.status < 500;

// ── Нагрузочная ступень ──────────────────────────────────────────────────
export function load() {
  const res = call(METHOD, TARGET_URL, BODY);
  mAvail.add(noSrv(res));
  mDoc.add(DOCUMENTED.includes(res.status));
  mCorrect.add(EXPECTED.includes(res.status));
  if (EXPECTED.includes(res.status) && res.status !== 204 && METHOD !== 'DELETE') {
    mContract.add(isJson(res) && contractOk(res));
    const cl = res.headers['Content-Length'];
    let parsed = true; try { res.json(); } catch (e) { parsed = false; }
    mIntegrity.add(parsed && (cl === undefined || +cl === res.body.length));
  }
  mHttp.add(!!res.headers['Content-Type'] || res.status === 204);
  check(res, { 'expected status': r => EXPECTED.includes(r.status) });
  sleep(0.1);
}

// ── Одиночные проверки (Func / Comp / Rel) ───────────────────────────────
export function probes() {
  const P = { phase: 'probe' };
  const wrongMethod = METHOD === 'GET' ? 'DELETE' : 'GET';

  // Func.httpCompliance: 404 на несуществующем пути, 405 на неподдерживаемом методе, HEAD
  const nf = call('GET', TARGET_URL.replace(/\/?$/, '') + '/__no_such_route__', null, null, P);
  mHttp.add(nf.status === 404); mDoc.add(DOCUMENTED.includes(nf.status)); mAvail.add(noSrv(nf));
  const wm = call(wrongMethod, TARGET_URL, null, null, P);
  mHttp.add(wm.status === 405 && !!wm.headers['Allow']); mDoc.add(DOCUMENTED.includes(wm.status)); mAvail.add(noSrv(wm));
  if (METHOD === 'GET') {
    const g = call('GET', TARGET_URL, null, null, P);
    const h = call('HEAD', TARGET_URL, null, null, P);
    mHttp.add(h.status === g.status && (h.body === null || h.body === '' || h.body === undefined));
  }

  // Func.idempotency: повтор запроса → тот же статус и тело (POST — с Idempotency-Key)
  const idemHeaders = METHOD === 'POST' ? { 'Idempotency-Key': 'k6-probe-' + Date.now() } : {};
  const a = call(METHOD, TARGET_URL, BODY, idemHeaders, P);
  const b = call(METHOD, TARGET_URL, BODY, idemHeaders, P);
  mIdem.add(a.status === b.status && (METHOD === 'DELETE' || a.body === b.body));

  // Comp.contentNegotiation: json → json; неподдерживаемый тип → 406/415 или JSON-фолбэк, но не 5xx
  const j = call(METHOD, TARGET_URL, BODY, { Accept: 'application/json' }, P);
  mNego.add(EXPECTED.includes(j.status) && (isJson(j) || j.status === 204));
  const x = call(METHOD, TARGET_URL, BODY, { Accept: 'application/x-unsupported' }, P);
  mNego.add([406, 415].includes(x.status) || (EXPECTED.includes(x.status) && isJson(x)));

  // Comp.interoperability: разные клиенты/Accept дают тот же класс статуса и валидный Content-Type
  for (const h of [{ Accept: '*/*' }, { 'User-Agent': 'curl/8.0' }, { 'User-Agent': 'Mozilla/5.0', Accept: 'application/json, text/plain, */*' }]) {
    const r = call(METHOD, TARGET_URL, BODY, h, P);
    mInterop.add(EXPECTED.includes(r.status) && (!!r.headers['Content-Type'] || r.status === 204));
  }

  // Rel.faultTolerance: некорректный ввод → 4xx (не 5xx), и сервис продолжает отвечать
  const bad = (METHOD === 'POST' || METHOD === 'PUT')
    ? call(METHOD, TARGET_URL, '{"broken":', { 'Content-Type': 'application/json' }, P)
    : call(METHOD, TARGET_URL + (TARGET_URL.includes('?') ? '&' : '?') + 'q=%E0%A4%A&limit=-1', null, null, P);
  const after = call(METHOD, TARGET_URL, BODY, null, P);
  mFault.add(bad.status >= 400 && bad.status < 500 || EXPECTED.includes(bad.status));
  mFault.add(EXPECTED.includes(after.status));
  mDoc.add(DOCUMENTED.includes(bad.status)); mAvail.add(noSrv(bad));
}

// ── Итоговый JSON для scripts/collect_metrics.py ─────────────────────────
const rate = (d, n) => {
  const m = d.metrics[n]; if (!m) return null;
  const t = (m.values.passes || 0) + (m.values.fails || 0);
  return t === 0 ? null : m.values.rate;
};
const sub = (d, n) => d.metrics[n] ? d.metrics[n].values : null;

export function handleSummary(d) {
  const st = k => ({
    vus: VUS[k], rps: (sub(d, `http_reqs{stage:${k}}`) || { count: 0 }).count / STAGE,
    p50: (sub(d, `http_req_duration{stage:${k}}`) || {}).med, p95: (sub(d, `http_req_duration{stage:${k}}`) || {})['p(95)'],
  });
  const stages = { low: st('low'), mid: st('mid'), high: st('high') };
  const dur = sub(d, 'http_req_duration{phase:load}') || {};
  const failed = sub(d, 'http_req_failed{phase:load}');
  const cl = x => (x === null || x === undefined || isNaN(x)) ? null : Math.max(0, Math.min(1, x));
  const out = {
    target: TARGET_URL, method: METHOD,
    perf: {
      errorRate: failed ? failed.rate : null, p95Ms: dur['p(95)'], p50Ms: dur.med,
      actualRps: Math.max(stages.low.rps, stages.mid.rps, stages.high.rps),
      ttfbMs: (sub(d, 'http_req_waiting{phase:load}') || {}).avg,
    },
    rel: { availability: rate(d, 'm_availability'), errorRate: failed ? failed.rate : null,
           faultTolerance: rate(d, 'm_fault_tolerance'), dataIntegrity: rate(d, 'm_data_integrity') },
    scal: {
      throughputScaling: stages.low.rps > 0 ? cl((stages.high.rps / stages.low.rps) / (VUS.high / VUS.low)) : null,
      latencyDegradation: stages.low.p95 > 0 ? cl((stages.high.p95 - stages.low.p95) / stages.low.p95) : null,
    },
    func: { completeness: rate(d, 'm_documented_status'), correctness: rate(d, 'm_correct'),
            contractConformance: rate(d, 'm_contract'), httpCompliance: rate(d, 'm_http_compliance'),
            idempotency: rate(d, 'm_idempotency') },
    comp: { interoperability: rate(d, 'm_interop'), contentNegotiation: rate(d, 'm_content_negotiation') },
    stages,
  };
  return { [SUMMARY_FILE]: JSON.stringify(out, null, 2), stdout: `\nk6: сводка записана в ${SUMMARY_FILE}\n` };
}
