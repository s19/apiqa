import { useEffect, useState } from 'react';
import Swal from 'sweetalert2';
import { useSelector } from 'react-redux';
import { projectsApi, qualityScoresApi } from '../../services/apiClient';
import { useLocale } from '../../i18n/LocaleContext';
import { useCriteriaVisibility } from '../../i18n/CriteriaVisibilityContext';
import { useQualityContext } from '../../hooks/useQualityContext';
import PageHeader from '../shell/PageHeader';
import MenuSelect from '../shell/MenuSelect';

const blankWeights = (criteria) => Object.fromEntries(
  criteria.map((c) => [c.key, Math.round(c.weight * 100)])
);

const weightsFromScore = (score, criteria) => Object.fromEntries(
  criteria.map((c) => [c.key, Math.round(((score?.weights?.[c.key] ?? c.weight) || 0) * 100)])
);

export default function CriteriaCatalogPage() {
  const { t } = useLocale();
  const role = useSelector((s) => s.auth.role);
  const canWrite = ['admin', 'ci', 'operator'].includes(role);
  const isAdmin = role === 'admin';
  const { items: criteria, isVisible, setVisible } = useCriteriaVisibility();
  const { reload: reloadQuality } = useQualityContext();
  const [scores, setScores] = useState([]);
  const [projects, setProjects] = useState([]);
  const [draft, setDraft] = useState(null);
  const [error, setError] = useState(null);
  const [saving, setSaving] = useState(false);

  const load = async () => {
    const [scoreRes, projectRes, overview] = await Promise.all([
      qualityScoresApi.list(),
      projectsApi.list(),
      projectsApi.overview()
    ]);
    const status = new Map((overview.data.projects || []).map((p) => [p.id, p.runStatus]));
    setScores(scoreRes.data || []);
    setProjects((projectRes.data || []).map((p) => ({ ...p, runStatus: status.get(p.id) || null })));
  };

  useEffect(() => { load().catch((e) => setError(e.response?.data?.error || e.message)); }, []);

  const anyScanning = projects.some((p) => p.runStatus === 'queued' || p.runStatus === 'running');
  useEffect(() => {
    if (!anyScanning) return undefined;
    const timer = setInterval(() => { load().catch(() => {}); }, 2000);
    return () => clearInterval(timer);
  }, [anyScanning]);

  const weightSum = draft
    ? criteria.reduce((sum, c) => sum + Number(draft.weights[c.key] ?? 0), 0)
    : 0;

  const payload = () => ({
    name: draft.name,
    weights: Object.fromEntries(criteria.map((c) => [c.key, Number(draft.weights[c.key] || 0) / 100]))
  });

  const handleSave = async (e) => {
    e.preventDefault();
    if (!draft || weightSum !== 100) return;
    setError(null);
    setSaving(true);
    try {
      if (draft.id) await qualityScoresApi.update(draft.id, payload());
      else await qualityScoresApi.create(payload());
      setDraft(null);
      await load();
      await reloadQuality();
    } catch (err) {
      setError(err.response?.data?.error || err.message);
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async (score) => {
    const result = await Swal.fire({
      icon: 'warning',
      title: t('projects.scoreDeleteTitle'),
      text: t('projects.scoreDeleteText'),
      showCancelButton: true,
      confirmButtonText: t('projects.scoreDelete'),
      cancelButtonText: t('projects.scoreCancel')
    });
    if (!result.isConfirmed) return;
    setError(null);
    try {
      await qualityScoresApi.remove(score.id);
      if (draft?.id === score.id) setDraft(null);
      await load();
      await reloadQuality();
    } catch (err) {
      setError(err.response?.data?.error || err.message);
    }
  };

  const handleAssign = async (projectId, qualityScoreId) => {
    if (projects.some((p) => p.id === projectId && (p.runStatus === 'queued' || p.runStatus === 'running'))) return;
    setError(null);
    setProjects((current) => current.map((p) => (
      p.id === projectId ? { ...p, qualityScoreId: qualityScoreId || null } : p
    )));
    try {
      await qualityScoresApi.assign(projectId, qualityScoreId || null);
      await reloadQuality();
    } catch (err) {
      setError(err.response?.data?.error || err.message);
      await load();
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader title={t('projects.criteria')} subtitle={t('projects.scoresHint')} />
      {error && <p className="text-sm text-red-600">{error}</p>}

      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100 flex items-center justify-between gap-3">
          <h2 className="catalog-section-title">{t('projects.scoresTitle')}</h2>
          {canWrite && !draft && (
            <button
              type="button"
              className="btn-primary"
              onClick={() => setDraft({ id: null, name: '', weights: blankWeights(criteria) })}
            >
              {t('projects.scoreCreate')}
            </button>
          )}
        </div>
        {scores.length === 0 && !draft && (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.scoreEmpty')}</p>
        )}
        {scores.length > 0 && (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-left font-medium px-4 py-3">{t('projects.scoreName')}</th>
                <th className="text-left font-medium px-4 py-3">{t('criteria.weight')}</th>
                {canWrite && <th className="px-4 py-3" />}
              </tr>
            </thead>
            <tbody>
              {scores.map((score) => (
                <tr key={score.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-medium text-navy-900">{score.name}</td>
                  <td className="px-4 py-3 text-slate-500">
                    {criteria.map((c) => `${t(`char.${c.key}`)} ${Math.round((score.weights?.[c.key] || 0) * 100)}%`).join(' · ')}
                  </td>
                  {canWrite && (
                    <td className="px-4 py-3 text-right whitespace-nowrap">
                      <button
                        type="button"
                        className="text-navy-700 font-medium mr-3"
                        onClick={() => setDraft({
                          id: score.id,
                          name: score.name,
                          weights: weightsFromScore(score, criteria)
                        })}
                      >
                        {t('projects.scoreEdit')}
                      </button>
                      <button
                        type="button"
                        className="text-red-600 font-medium"
                        onClick={() => handleDelete(score)}
                      >
                        {t('projects.scoreDelete')}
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
              placeholder={t('projects.scoreName')}
              value={draft.name}
              onChange={(e) => setDraft({ ...draft, name: e.target.value })}
            />
            <div className="grid md:grid-cols-4 gap-3">
              {criteria.map((c) => (
                <label key={c.key} className="text-sm text-slate-600">
                  {t(`char.${c.key}`)}
                  <input
                    type="number"
                    min="0"
                    max="100"
                    className="input mt-1"
                    value={draft.weights[c.key] ?? 0}
                    onChange={(e) => setDraft({
                      ...draft,
                      weights: {
                        ...draft.weights,
                        [c.key]: e.target.value === '' ? 0 : Number(e.target.value)
                      }
                    })}
                  />
                </label>
              ))}
            </div>
            <div className="flex items-center justify-between gap-3">
              <p className={`text-xs ${weightSum === 100 ? 'text-slate-500' : 'text-red-600'}`}>
                {t('projects.weightsSum', { n: weightSum })}
              </p>
              <div className="flex gap-2">
                <button type="button" className="btn-ghost" onClick={() => setDraft(null)}>{t('projects.scoreCancel')}</button>
                <button className="btn-primary" disabled={weightSum !== 100 || saving}>{t('projects.scoreSave')}</button>
              </div>
            </div>
          </form>
        )}
      </section>

      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100">
          <h2 className="catalog-section-title">{t('projects.scoreProjects')}</h2>
        </div>
        {projects.length === 0 ? (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.empty')}</p>
        ) : (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-left font-medium px-4 py-3">{t('projects.name')}</th>
                <th className="assign-col text-left font-medium px-4 py-3">{t('projects.scoreAssign')}</th>
              </tr>
            </thead>
            <tbody>
              {projects.map((project) => (
                <tr key={project.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-medium text-navy-900">{project.name}</td>
                  <td className="assign-col px-4 py-3">
                    <MenuSelect
                      ariaLabel={t('projects.scoreAssign')}
                      disabled={!canWrite || project.runStatus === 'queued' || project.runStatus === 'running'}
                      value={project.qualityScoreId || ''}
                      onChange={(value) => handleAssign(project.id, value)}
                      options={[
                        { value: '', label: t('projects.scoreNone') },
                        ...scores.map((score) => ({ value: score.id, label: score.name }))
                      ]}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100">
          <h2 className="catalog-section-title">{t('projects.visibility')}</h2>
          {!isAdmin && <p className="text-xs text-slate-400 mt-1">{t('projects.adminOnly')}</p>}
        </div>
        <table className="w-full text-sm">
          <thead className="bg-slate-50 text-slate-500">
            <tr>
              <th className="text-left font-medium px-4 py-3">{t('criteria.name')}</th>
              <th className="text-center font-medium px-4 py-3">{t('projects.visibility')}</th>
            </tr>
          </thead>
          <tbody>
            {criteria.map((c) => (
              <tr key={c.key} className="border-t border-slate-100">
                <td className="px-4 py-3">
                  <span className="inline-block w-2 h-2 rounded-full mr-2" style={{ background: c.color }} />
                  {t(`char.${c.key}`)}
                </td>
                <td className="px-4 py-3 text-center">
                  <input
                    type="checkbox"
                    className="visibility-switch"
                    checked={isVisible(c.key)}
                    disabled={!isAdmin}
                    aria-label={t('projects.visibility')}
                    onChange={(e) => setVisible(c.key, e.target.checked)}
                  />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </div>
  );
}
