import { createContext, createElement, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { endpointsApi, projectsApi, qualityApi } from '../services/apiClient';

const QualityContext = createContext(null);
const PROJECT_KEY = 'apiqa.projectId';

export function QualityProvider({ children }) {
  const [projects, setProjects] = useState([]);
  const [projectId, setProjectId] = useState('');
  const [summary, setSummary] = useState(null);
  const [gate, setGate] = useState(null);
  const [endpoints, setEndpoints] = useState([]);
  const [endpointId, setEndpointId] = useState('');
  const [latest, setLatest] = useState(null);
  const [history, setHistory] = useState([]);
  const [error, setError] = useState(null);
  const [loading, setLoading] = useState(true);
  const [updatedAt, setUpdatedAt] = useState(null);

  const load = useCallback(async (nextProjectId, nextEndpointId) => {
    setLoading(true);
    setError(null);
    try {
      const { data: list } = await projectsApi.list();
      setProjects(list);
      const saved = localStorage.getItem(PROJECT_KEY);
      const pid = nextProjectId || (list.some((p) => p.id === saved) ? saved : '') || list[0]?.id || '';
      setProjectId(pid);
      if (pid) localStorage.setItem(PROJECT_KEY, pid);
      if (!pid) {
        setSummary(null); setGate(null); setEndpoints([]); setLatest(null); setHistory([]);
        return;
      }
      const [{ data: q }, { data: g }, { data: eps }] = await Promise.all([
        projectsApi.quality(pid).catch(() => ({ data: null })),
        projectsApi.getGate(pid).catch(() => ({ data: null })),
        endpointsApi.list(pid)
      ]);
      setSummary(q);
      setGate(g);
      setEndpoints(eps);
      const scored = [...(q?.endpointSummaries || [])]
        .sort((a, b) => new Date(b.measuredAt) - new Date(a.measuredAt));
      const preferred = scored.find((s) => eps.some((e) => e.id === s.endpointId))?.endpointId;
      const eid = eps.some((e) => e.id === nextEndpointId)
        ? nextEndpointId
        : (preferred || eps[0]?.id || '');
      setEndpointId(eid);
      if (!eid) { setLatest(null); setHistory([]); return; }
      const [{ data: last }, { data: hist }] = await Promise.all([
        qualityApi.latest(eid).catch(() => ({ data: null })),
        qualityApi.history(eid).catch(() => ({ data: [] }))
      ]);
      setLatest(last);
      setHistory(Array.isArray(hist) ? [...hist].reverse() : []);
      setUpdatedAt(new Date());
    } catch (e) {
      setError(e.response?.data?.error || e.message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { load(); }, [load]);

  const selectedProject = useMemo(
    () => projects.find((p) => p.id === projectId),
    [projects, projectId]
  );
  const selectedEndpoint = useMemo(
    () => endpoints.find((e) => e.id === endpointId),
    [endpoints, endpointId]
  );

  const value = useMemo(() => ({
    projects, projectId, setProjectId, selectedProject,
    endpoints, endpointId, setEndpointId, selectedEndpoint,
    summary, gate, latest, history, error, loading, updatedAt,
    reload: () => load(projectId, endpointId),
    selectProject: (id) => load(id),
    selectEndpoint: (id) => load(projectId, id)
  }), [
    projects, projectId, selectedProject, endpoints, endpointId, selectedEndpoint,
    summary, gate, latest, history, error, loading, updatedAt, load
  ]);

  return createElement(QualityContext.Provider, { value }, children);
}

export function useQualityContext() {
  const ctx = useContext(QualityContext);
  if (!ctx) throw new Error('useQualityContext must be used within QualityProvider');
  return ctx;
}
