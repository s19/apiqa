import http from 'k6/http';
import exec from 'k6/execution';
import { Counter, Rate, Trend } from 'k6/metrics';

const url = __ENV.TARGET_URL;
const method = (__ENV.METHOD || 'GET').toUpperCase();
const phase = __ENV.PHASE || 'latency';
const auth = __ENV.AUTHORIZATION || '';
const samples = Math.max(5, Number(__ENV.LATENCY_SAMPLES || 20));
const iterations = Math.max(8, Number(__ENV.ITERATIONS || 40));
const vus = Math.max(1, Number(__ENV.VUS || 8));
const load = phase === 'load';
const func = phase === 'func';
const stages = phase === 'stages';
const stageSeconds = 6;

const EXPECTED = (__ENV.EXPECTED_STATUSES || '200')
  .split(',').map((s) => parseInt(s.trim(), 10)).filter((n) => !Number.isNaN(n));
const DOCUMENTED = (__ENV.DOCUMENTED_STATUSES || '200,201,204,400,401,403,404,405,406,409,415,429')
  .split(',').map((s) => parseInt(s.trim(), 10)).filter((n) => !Number.isNaN(n));
const REQUIRED = (__ENV.REQUIRED_FIELDS || '')
  .split(',').map((s) => s.trim()).filter(Boolean);

const mDoc = new Rate('m_documented_status');
const mCorrect = new Rate('m_correct');
const mContract = new Rate('m_contract');
const mHttp = new Rate('m_http_compliance');
const mIdem = new Rate('m_idempotency');
const stageLow = new Trend('stage_low');
const stageMid = new Trend('stage_mid');
const stageHigh = new Trend('stage_high');
const stageLowReqs = new Counter('stage_low_reqs');
const stageMidReqs = new Counter('stage_mid_reqs');
const stageHighReqs = new Counter('stage_high_reqs');

const stageTail = 10;
const stageStep = stageSeconds + stageTail;

export const options = stages ? {
  scenarios: {
    low: { executor: 'constant-vus', vus: 1, duration: stageSeconds + 's', startTime: '0s', gracefulStop: stageTail + 's', tags: { stage: 'low' } },
    mid: { executor: 'constant-vus', vus: 4, duration: stageSeconds + 's', startTime: stageStep + 's', gracefulStop: stageTail + 's', tags: { stage: 'mid' } },
    high: { executor: 'constant-vus', vus: 8, duration: stageSeconds + 's', startTime: (stageStep * 2) + 's', gracefulStop: stageTail + 's', tags: { stage: 'high' } }
  },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'avg', 'min', 'max']
} : {
  scenarios: {
    run: {
      executor: 'shared-iterations',
      vus: func ? 1 : (load ? vus : 1),
      iterations: func ? 1 : (load ? iterations : samples),
      maxDuration: func ? '25s' : '40s',
      gracefulStop: '5s'
    }
  },
  summaryTrendStats: ['med', 'p(95)', 'p(99)', 'avg', 'min', 'max']
};

function request(methodName, target, extraHeaders) {
  const headers = Object.assign({ Accept: 'application/json' }, extraHeaders || {});
  if (auth) headers.Authorization = auth;
  let body = null;
  if (methodName === 'POST') {
    headers['Content-Type'] = headers['Content-Type'] || 'application/json';
    body = '{}';
  }
  return http.request(methodName, target, body, { headers, timeout: stages ? '8s' : '30s' });
}

function isJson(res) {
  return /json/i.test(res.headers['Content-Type'] || '');
}

function contractOk(res) {
  let body;
  try { body = res.json(); } catch (e) { return false; }
  if (!REQUIRED.length) return true;
  const first = Array.isArray(body) ? body[0] : body;
  if (first === undefined) return true;
  return REQUIRED.every((field) => first && typeof first === 'object' && field in first);
}

function recordMain(res) {
  mDoc.add(DOCUMENTED.includes(res.status));
  mCorrect.add(EXPECTED.includes(res.status));
  mHttp.add(!!res.headers['Content-Type'] || res.status === 204);
  if (EXPECTED.includes(res.status) && res.status !== 204 && method !== 'DELETE') {
    mContract.add(isJson(res) && contractOk(res));
  }
}

function probes() {
  const wrongMethod = method === 'GET' ? 'DELETE' : 'GET';
  const missing = request('GET', url.replace(/\/?$/, '') + '/__apiqa_missing');
  mHttp.add(missing.status === 404);
  mDoc.add(DOCUMENTED.includes(missing.status));

  const wrong = request(wrongMethod, url);
  mHttp.add(wrong.status === 405 && !!wrong.headers['Allow']);
  mDoc.add(DOCUMENTED.includes(wrong.status));

  if (method === 'GET') {
    const get = request('GET', url);
    const head = request('HEAD', url);
    mHttp.add(head.status === get.status && (head.body === null || head.body === '' || head.body === undefined));
  }

  const idemHeaders = method === 'POST' ? { 'Idempotency-Key': 'apiqa-k6' } : {};
  const first = request(method, url, idemHeaders);
  const second = request(method, url, idemHeaders);
  mIdem.add(first.status === second.status && (method === 'DELETE' || first.body === second.body));
}

export default function () {
  if (stages) {
    const name = exec.scenario.name;
    const res = request(method, url);
    if (name === 'low') { stageLow.add(res.timings.duration); stageLowReqs.add(1); }
    else if (name === 'mid') { stageMid.add(res.timings.duration); stageMidReqs.add(1); }
    else if (name === 'high') { stageHigh.add(res.timings.duration); stageHighReqs.add(1); }
    return;
  }
  if (func) {
    recordMain(request(method, url));
    probes();
    return;
  }
  const res = request(method, url);
  if (load) recordMain(res);
}
