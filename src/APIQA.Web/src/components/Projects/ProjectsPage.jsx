import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { useSelector } from 'react-redux';
import { projectsApi, qualityThresholdsApi } from '../../services/apiClient';
import { fmt } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';
import { useQualityContext } from '../../hooks/useQualityContext';
import PageHeader from '../shell/PageHeader';

const dayStart = (value) => {
  const [year, month, day] = value.split('-').map(Number);
  return new Date(year, month - 1, day);
};

const dayEnd = (value) => {
  const start = dayStart(value);
  return new Date(start.getFullYear(), start.getMonth(), start.getDate(), 23, 59, 59, 999);
};

const unique = (items, key) => [...new Set(items.map((item) => item[key]).filter(Boolean))].sort((a, b) => a.localeCompare(b));

const isScanning = (project) => project.runStatus === 'queued' || project.runStatus === 'running';

export default function ProjectsPage() {
  const { t, locale } = useLocale();
  const role = useSelector((s) => s.auth.role);
  const canWrite = ['admin', 'ci', 'operator'].includes(role);
  const { selectProject } = useQualityContext();
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [environment, setEnvironment] = useState('');
  const [team, setTeam] = useState('');
  const [baseUrl, setBaseUrl] = useState('');
  const [openApiUrl, setOpenApiUrl] = useState('');
  const [sourceLocation, setSourceLocation] = useState('');
  const [passThreshold, setPassThreshold] = useState('');
  const [thresholds, setThresholds] = useState([]);
  const [error, setError] = useState(null);
  const [dateFrom, setDateFrom] = useState('');
  const [dateTo, setDateTo] = useState('');
  const [author, setAuthor] = useState('');
  const [teamFilter, setTeamFilter] = useState('');
  const [environmentFilter, setEnvironmentFilter] = useState('');

  const reload = async () => {
    const { data } = await projectsApi.overview();
    setItems(data.projects || []);
  };

  useEffect(() => {
    reload()
      .catch((e) => setError(e.response?.data?.error || e.message))
      .finally(() => setLoading(false));
    qualityThresholdsApi.list()
      .then(({ data }) => setThresholds(data || []))
      .catch(() => setThresholds([]));
  }, []);

  const anyScanning = items.some(isScanning);
  useEffect(() => {
    if (!anyScanning) return undefined;
    const timer = setInterval(() => { reload().catch(() => {}); }, 2000);
    return () => clearInterval(timer);
  }, [anyScanning]);

  const filtered = useMemo(() => items.filter((project) => {
    if (author && (project.author || '') !== author) return false;
    if (teamFilter && (project.team || '') !== teamFilter) return false;
    if (environmentFilter && (project.environment || '') !== environmentFilter) return false;
    if (dateFrom || dateTo) {
      if (!project.lastRunAt) return false;
      const at = new Date(project.lastRunAt);
      if (dateFrom && at < dayStart(dateFrom)) return false;
      if (dateTo && at > dayEnd(dateTo)) return false;
    }
    return true;
  }), [items, author, teamFilter, environmentFilter, dateFrom, dateTo]);

  const handleCreate = async (e) => {
    e.preventDefault();
    setError(null);
    try {
      const { data } = await projectsApi.create({
        name,
        description,
        environment: environment || null,
        team: team || null,
        baseUrl: baseUrl || null,
        openApiUrl: openApiUrl || null,
        sourceLocation: sourceLocation || null,
        qualityThresholdId: passThreshold || null
      });
      setName(''); setDescription(''); setEnvironment(''); setTeam(''); setBaseUrl(''); setOpenApiUrl(''); setSourceLocation(''); setPassThreshold('');
      await reload();
      if (data?.id) selectProject(data.id);
    } catch (err) {
      setError(err.response?.data?.error || err.message);
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader title={t('projects.title')} subtitle={t('projects.subtitle')} />
      {canWrite && (
        <form onSubmit={handleCreate} className="card p-4 grid md:grid-cols-3 gap-3">
          <input required placeholder={t('projects.name')} className="input" value={name} onChange={(e) => setName(e.target.value)} />
          <input placeholder={t('projects.description')} className="input" value={description} onChange={(e) => setDescription(e.target.value)} />
          <input placeholder={t('projects.environment')} className="input" value={environment} onChange={(e) => setEnvironment(e.target.value)} />
          <input placeholder={t('projects.team')} className="input" value={team} onChange={(e) => setTeam(e.target.value)} />
          <input placeholder={t('projects.baseUrl')} className="input" value={baseUrl} onChange={(e) => setBaseUrl(e.target.value)} />
          <input placeholder={t('projects.openApi')} className="input" value={openApiUrl} onChange={(e) => setOpenApiUrl(e.target.value)} />
          <input placeholder={t('projects.source')} className="input md:col-span-3" value={sourceLocation} onChange={(e) => setSourceLocation(e.target.value)} />
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.gatePick')}
            <select className="input mt-1" value={passThreshold} onChange={(e) => setPassThreshold(e.target.value)}>
              <option value="">{t('projects.gateNone')}</option>
              {thresholds.map((item) => (
                <option key={item.id} value={item.id}>{item.name}</option>
              ))}
            </select>
          </label>
          <button className="btn-primary">{t('projects.create')}</button>
        </form>
      )}
      {error && <p className="text-sm text-red-600">{error}</p>}
      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100">
          <h2 className="catalog-section-title">{t('projects.list')}</h2>
        </div>
        <div className="px-4 py-3 border-b border-slate-100 grid md:grid-cols-5 gap-3">
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.filterFrom')}
            <input className="input mt-1" type="date" value={dateFrom} onChange={(e) => setDateFrom(e.target.value)} />
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.filterTo')}
            <input className="input mt-1" type="date" value={dateTo} onChange={(e) => setDateTo(e.target.value)} />
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.filterAuthor')}
            <select className="input mt-1" value={author} onChange={(e) => setAuthor(e.target.value)}>
              <option value="">{t('projects.filterAll')}</option>
              {unique(items, 'author').map((value) => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.team')}
            <select className="input mt-1" value={teamFilter} onChange={(e) => setTeamFilter(e.target.value)}>
              <option value="">{t('projects.filterAll')}</option>
              {unique(items, 'team').map((value) => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.environment')}
            <select className="input mt-1" value={environmentFilter} onChange={(e) => setEnvironmentFilter(e.target.value)}>
              <option value="">{t('projects.filterAll')}</option>
              {unique(items, 'environment').map((value) => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
        </div>
        {loading ? (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.loading')}</p>
        ) : filtered.length === 0 ? (
          <p className="px-4 py-6 text-sm text-slate-400">{items.length === 0 ? t('projects.empty') : t('projects.filterEmpty')}</p>
        ) : (
          <table className="w-full table-fixed text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-center font-medium px-4 py-3">{t('projects.name')}</th>
                <th className="text-center font-medium px-4 py-3">{t('projects.author')}</th>
                <th className="text-center font-medium px-4 py-3">{t('overview.lastTest')}</th>
                <th className="text-center font-medium px-4 py-3">{t('projects.lastScore')}</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((project) => (
                <tr key={project.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 text-center">
                    <span className="inline-flex items-center justify-center gap-2">
                      <Link to={`/projects/${project.id}`} className="font-semibold text-navy-900 hover:text-navy-700">
                        {project.name}
                      </Link>
                      {isScanning(project) && (
                        <span
                          className="inline-block h-3.5 w-3.5 shrink-0 animate-spin rounded-full border-2 border-slate-200 border-t-navy-800"
                          role="status"
                          aria-label={t('projects.running')}
                        />
                      )}
                    </span>
                    <p className="text-xs text-slate-400 mt-0.5">{t('projects.apiCount', { n: project.apiCount ?? 0 })}</p>
                  </td>
                  <td className="px-4 py-3 text-center text-slate-500">{project.author || t('projects.none')}</td>
                  <td className="px-4 py-3 text-center text-slate-500">
                    {project.lastRunAt ? new Date(project.lastRunAt).toLocaleString(locale) : t('projects.none')}
                  </td>
                  <td className="px-4 py-3 text-center font-medium">
                    {project.score == null ? t('projects.none') : fmt(project.score, 1)}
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
