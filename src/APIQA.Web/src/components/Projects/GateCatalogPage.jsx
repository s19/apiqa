import { useEffect, useState } from 'react';
import Swal from 'sweetalert2';
import { useSelector } from 'react-redux';
import { projectsApi, qualityThresholdsApi } from '../../services/apiClient';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';
import MenuSelect from '../shell/MenuSelect';

const FIELDS = [
  ['passThreshold', 'PASS ≥'],
  ['warnThreshold', 'WARN ≥'],
  ['minSecurityScore', 'Min security'],
  ['slaP95Ms', 'SLA p95, мс'],
  ['slaP50Ms', 'SLA p50, мс'],
  ['targetRps', 'Target RPS']
];

const blank = () => ({
  id: null,
  name: '',
  passThreshold: 85,
  warnThreshold: 70,
  minSecurityScore: 85,
  slaP95Ms: 500,
  slaP50Ms: 200,
  targetRps: 100
});

export default function GateCatalogPage() {
  const { t } = useLocale();
  const canWrite = ['admin', 'ci', 'operator'].includes(useSelector((s) => s.auth.role));
  const [items, setItems] = useState([]);
  const [projects, setProjects] = useState([]);
  const [draft, setDraft] = useState(null);
  const [error, setError] = useState(null);
  const [saving, setSaving] = useState(false);

  const load = async () => {
    const [gates, list, overview] = await Promise.all([
      qualityThresholdsApi.list(),
      projectsApi.list(),
      projectsApi.overview()
    ]);
    const status = new Map((overview.data.projects || []).map((p) => [p.id, p.runStatus]));
    setItems(gates.data || []);
    setProjects((list.data || []).map((p) => ({ ...p, runStatus: status.get(p.id) || null })));
  };

  useEffect(() => { load().catch((e) => setError(e.response?.data?.error || e.message)); }, []);

  const anyScanning = projects.some((p) => p.runStatus === 'queued' || p.runStatus === 'running');
  useEffect(() => {
    if (!anyScanning) return undefined;
    const timer = setInterval(() => { load().catch(() => {}); }, 2000);
    return () => clearInterval(timer);
  }, [anyScanning]);

  const payload = () => ({
    name: draft.name,
    passThreshold: Number(draft.passThreshold),
    warnThreshold: Number(draft.warnThreshold),
    minSecurityScore: Number(draft.minSecurityScore),
    slaP95Ms: Number(draft.slaP95Ms),
    slaP50Ms: Number(draft.slaP50Ms),
    targetRps: Number(draft.targetRps)
  });

  const handleSave = async (e) => {
    e.preventDefault();
    if (!draft) return;
    setError(null);
    setSaving(true);
    try {
      if (draft.id) await qualityThresholdsApi.update(draft.id, payload());
      else await qualityThresholdsApi.create(payload());
      setDraft(null);
      await load();
    } catch (err) {
      setError(err.response?.data?.error || err.message);
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async (item) => {
    const result = await Swal.fire({
      icon: 'warning',
      title: t('projects.gateDeleteTitle'),
      text: t('projects.gateDeleteText'),
      showCancelButton: true,
      confirmButtonText: t('projects.gateDelete'),
      cancelButtonText: t('projects.gateCancel')
    });
    if (!result.isConfirmed) return;
    setError(null);
    try {
      await qualityThresholdsApi.remove(item.id);
      if (draft?.id === item.id) setDraft(null);
      await load();
    } catch (err) {
      setError(err.response?.data?.error || err.message);
    }
  };

  const handleAssign = async (projectId, qualityThresholdId) => {
    if (projects.some((p) => p.id === projectId && (p.runStatus === 'queued' || p.runStatus === 'running'))) return;
    setError(null);
    setProjects((current) => current.map((p) => (
      p.id === projectId ? { ...p, qualityThresholdId: qualityThresholdId || null } : p
    )));
    try {
      await qualityThresholdsApi.assign(projectId, qualityThresholdId || null);
    } catch (err) {
      setError(err.response?.data?.error || err.message);
      await load();
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader title={t('projects.gate')} subtitle={t('projects.gateProjects')} />
      {error && <p className="text-sm text-red-600">{error}</p>}
      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100 flex items-center justify-between gap-3">
          <h2 className="catalog-section-title">{t('projects.gate')}</h2>
          {canWrite && !draft && (
            <button type="button" className="btn-primary" onClick={() => setDraft(blank())}>
              {t('projects.gateCreate')}
            </button>
          )}
        </div>
        {items.length === 0 && !draft && (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.gateEmpty')}</p>
        )}
        {items.length > 0 && (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-left font-medium px-4 py-3">{t('projects.gateName')}</th>
                <th className="text-left font-medium px-4 py-3">PASS / WARN</th>
                {canWrite && <th className="px-4 py-3" />}
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-medium text-navy-900">{item.name}</td>
                  <td className="px-4 py-3 text-slate-500">{item.passThreshold} / {item.warnThreshold}</td>
                  {canWrite && (
                    <td className="px-4 py-3 text-right whitespace-nowrap">
                      <button type="button" className="text-navy-700 font-medium mr-3" onClick={() => setDraft({ ...item })}>
                        {t('projects.gateEdit')}
                      </button>
                      <button type="button" className="text-red-600 font-medium" onClick={() => handleDelete(item)}>
                        {t('projects.gateDelete')}
                      </button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {draft && (
          <form onSubmit={handleSave} className="px-4 py-4 border-t border-slate-100 space-y-3">
            <input
              required
              className="input max-w-sm"
              placeholder={t('projects.gateName')}
              value={draft.name}
              onChange={(e) => setDraft({ ...draft, name: e.target.value })}
            />
            <div className="grid md:grid-cols-3 gap-3 text-sm">
              {FIELDS.map(([key, label]) => (
                <label key={key} className="block text-slate-600">
                  {label}
                  <input
                    type="number"
                    required
                    className="input mt-1"
                    value={draft[key] ?? ''}
                    onChange={(e) => {
                      const value = e.target.value;
                      if (key === 'passThreshold' && value !== '') {
                        const pass = Number(value);
                        setDraft({
                          ...draft,
                          passThreshold: value,
                          warnThreshold: Math.min(70, Math.max(50, pass - 1))
                        });
                        return;
                      }
                      setDraft({ ...draft, [key]: value });
                    }}
                  />
                </label>
              ))}
            </div>
            <div className="flex gap-2">
              <button type="button" className="btn-ghost" onClick={() => setDraft(null)}>{t('projects.gateCancel')}</button>
              <button className="btn-primary" disabled={saving}>{t('projects.gateSave')}</button>
            </div>
          </form>
        )}
      </section>
      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100">
          <h2 className="catalog-section-title">{t('projects.gateProjects')}</h2>
        </div>
        {projects.length === 0 ? (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.empty')}</p>
        ) : (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-left font-medium px-4 py-3">{t('projects.name')}</th>
                <th className="text-left font-medium px-4 py-3">{t('projects.gate')}</th>
              </tr>
            </thead>
            <tbody>
              {projects.map((project) => (
                <tr key={project.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-medium text-navy-900">{project.name}</td>
                  <td className="px-4 py-3">
                    <MenuSelect
                      className="max-w-xs"
                      ariaLabel={t('projects.gate')}
                      disabled={!canWrite || project.runStatus === 'queued' || project.runStatus === 'running'}
                      value={project.qualityThresholdId || ''}
                      onChange={(value) => handleAssign(project.id, value)}
                      options={[
                        { value: '', label: t('projects.gateNone') },
                        ...items.map((item) => ({ value: item.id, label: item.name }))
                      ]}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </div>
  );
}
