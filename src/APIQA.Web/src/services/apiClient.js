import axios from 'axios';

const api = axios.create({
  baseURL: import.meta.env.VITE_API_URL || ''
});

api.interceptors.request.use((config) => {
  const token = localStorage.getItem('token');
  if (token) config.headers.Authorization = `Bearer ${token}`;
  return config;
});

api.interceptors.response.use(
  (r) => r,
  (err) => {
    if (err.response?.status === 401) {
      localStorage.removeItem('token');
      if (!window.location.pathname.startsWith('/login')) {
        window.location.href = '/login';
      }
    }
    return Promise.reject(err);
  }
);

export const authApi = {
  login: (username, password) => api.post('/api/auth/login', { username, password })
};

export const criteriaApi = {
  list: () => api.get('/api/criteria'),
  setVisible: (key, visible) => api.put(`/api/criteria/${key}`, { visible })
};

export const projectsApi = {
  list: () => api.get('/api/projects'),
  get: (id) => api.get(`/api/projects/${id}`),
  create: (body) => api.post('/api/projects', body),
  update: (id, body) => api.put(`/api/projects/${id}`, body),
  updateSshCommands: (id, body) => api.put(`/api/projects/${id}/ssh-commands`, body),
  remove: (id) => api.delete(`/api/projects/${id}`),
  quality: (id) => api.get(`/api/projects/${id}/quality`),
  getGate: (id) => api.get(`/api/projects/${id}/gate-config`),
  putGate: (id, body) => api.put(`/api/projects/${id}/gate-config`, body),
  deleteGate: (id) => api.delete(`/api/projects/${id}/gate-config`),
  discover: (id, body) => api.post(`/api/projects/${id}/scan`, body),
  evaluate: (id, body) => api.post(`/api/projects/${id}/evaluate`, body),
  overview: () => api.get('/api/overview'),
  getAuth: (id) => api.get(`/api/projects/${id}/target-auth`),
  putAuth: (id, body) => api.put(`/api/projects/${id}/target-auth`, body),
  startRun: (id, body) => api.post(`/api/projects/${id}/runs`, body),
  listRuns: (id, limit) => api.get(`/api/projects/${id}/runs`, { params: limit ? { limit } : undefined }),
  listLogs: (id) => api.get(`/api/projects/${id}/response-logs`),
  deleteLog: (id, logId) => api.delete(`/api/projects/${id}/response-logs/${logId}`),
  getRun: (runId) => api.get(`/api/runs/${runId}`),
  stopRun: (runId) => api.post(`/api/runs/${runId}/stop`)
};

export const qualityScoresApi = {
  list: () => api.get('/api/quality-scores'),
  create: (body) => api.post('/api/quality-scores', body),
  update: (id, body) => api.put(`/api/quality-scores/${id}`, body),
  remove: (id) => api.delete(`/api/quality-scores/${id}`),
  assign: (projectId, qualityScoreId) => api.put(`/api/projects/${projectId}/quality-score`, { qualityScoreId })
};

export const qualityThresholdsApi = {
  list: () => api.get('/api/quality-thresholds'),
  create: (body) => api.post('/api/quality-thresholds', body),
  update: (id, body) => api.put(`/api/quality-thresholds/${id}`, body),
  remove: (id) => api.delete(`/api/quality-thresholds/${id}`),
  assign: (projectId, qualityThresholdId) => api.put(`/api/projects/${projectId}/quality-threshold`, { qualityThresholdId })
};

export const endpointsApi = {
  list: (projectId) => api.get(`/api/projects/${projectId}/endpoints`),
  create: (projectId, body) => api.post(`/api/projects/${projectId}/endpoints`, body),
  remove: (id) => api.delete(`/api/endpoints/${id}`)
};

export const qualityApi = {
  history: (endpointId) => api.get(`/api/quality/results/${endpointId}`),
  latest: (endpointId) => api.get(`/api/quality/latest/${endpointId}`)
};

export const securityApi = {
  history: (endpointId) => api.get(`/api/security/results/${endpointId}`),
  alerts: (resultId) => api.get(`/api/security/alerts/${resultId}`),
  scan: (endpointId) => api.post(`/api/security/scan/${endpointId}`, { scanType: 'full' })
};

export default api;
