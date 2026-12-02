import http from 'k6/http';

const url = __ENV.TARGET_URL;
const method = (__ENV.METHOD || 'GET').toUpperCase();
const phase = __ENV.PHASE || 'latency';
const auth = __ENV.AUTHORIZATION || '';
const samples = Math.max(5, Number(__ENV.LATENCY_SAMPLES || 20));
const iterations = Math.max(8, Number(__ENV.ITERATIONS || 40));
const vus = Math.max(1, Number(__ENV.VUS || 8));
const load = phase === 'load';

export const options = {
  scenarios: {
    run: {
      executor: 'shared-iterations',
      vus: load ? vus : 1,
      iterations: load ? iterations : samples,
      maxDuration: '40s'
    }
  },
  summaryTrendStats: ['med', 'p(95)', 'avg', 'min', 'max']
};

export default function () {
  const headers = { Accept: 'application/json' };
  if (auth) headers.Authorization = auth;
  const params = { headers };
  if (method === 'POST') {
    headers['Content-Type'] = 'application/json';
    http.post(url, '{}', params);
    return;
  }
  http.request(method, url, null, params);
}
