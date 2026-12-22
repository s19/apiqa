import { useEffect, useMemo, useRef, useState } from 'react';
import { NotificationManager } from 'react-notifications';
import { Link } from 'react-router-dom';
import { useSelector } from 'react-redux';
import { projectsApi, qualityThresholdsApi } from '../../services/apiClient';
import { fmt, formatDateTime } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';
import { useQualityContext } from '../../hooks/useQualityContext';
import PageHeader from '../shell/PageHeader';
import MenuSelect from '../shell/MenuSelect';

const dayStart = (value) => {
  const [year, month, day] = value.split('-').map(Number);
  return new Date(year, month - 1, day);
};

const dayEnd = (value) => {
  const start = dayStart(value);
  return new Date(start.getFullYear(), start.getMonth(), start.getDate(), 23, 59, 59, 999);
};

const isScanning = (project) => project.runStatus === 'queued' || project.runStatus === 'running';

export default function ProjectsPage() {
  const { t, lang } = useLocale();
  const role = useSelector((s) => s.auth.role);
  const canWrite = ['admin', 'ci', 'operator'].includes(role);
  const { selectProject } = useQualityContext();
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [environment, setEnvironment] = useState('');
  const [baseUrl, setBaseUrl] = useState('');
  const [secondBaseUrl, setSecondBaseUrl] = useState('');
  const [allowHttp, setAllowHttp] = useState(false);
  const [openApiUrl, setOpenApiUrl] = useState('');
  const [sourceLocation, setSourceLocation] = useState('');
  const [localSourcePath, setLocalSourcePath] = useState('');
  const [gitlabUsername, setGitlabUsername] = useState('');
  const [gitlabPassword, setGitlabPassword] = useState('');
  const [targetServer, setTargetServer] = useState('');
  const [serverMemory, setServerMemory] = useState('');
  const [serverRam, setServerRam] = useState('');
  const [serverOs, setServerOs] = useState('');
  const [testIin, setTestIin] = useState('');
  const [sshHost, setSshHost] = useState('');
  const [sshUsername, setSshUsername] = useState('');
  const [sshPassword, setSshPassword] = useState('');
  const [passThreshold, setPassThreshold] = useState('');
  const [thresholds, setThresholds] = useState([]);
  const [error, setError] = useState(null);
  const [dateFrom, setDateFrom] = useState('');
  const [dateTo, setDateTo] = useState('');
  const [author, setAuthor] = useState('');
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

  const scanState = useRef(null);
  useEffect(() => {
    const next = new Map(items.map((project) => [project.id, project.runStatus]));
    if (scanState.current) {
      for (const project of items) {
        const before = scanState.current.get(project.id);
        const wasScanning = before === 'queued' || before === 'running';
        if (wasScanning && project.runStatus === 'incompleted') {
          NotificationManager.warning('incompleted', project.name);
        } else if (wasScanning && !isScanning(project) && project.runStatus !== 'failed') {
          NotificationManager.success(t('projects.runFinishedNamed', { name: project.name }), t('success'));
        }
      }
    }
    scanState.current = next;
  }, [items, t]);

  const anyScanning = items.some(isScanning);
  useEffect(() => {
    if (!anyScanning) return undefined;
    const timer = setInterval(() => { reload().catch(() => {}); }, 2000);
    return () => clearInterval(timer);
  }, [anyScanning]);

  const authorName = (project) => (lang === 'KZ' ? project.authorShortKz : project.authorShortRu) || project.author || '';

  const filtered = useMemo(() => items.filter((project) => {
    if (author && authorName(project) !== author) return false;
    if (environmentFilter && (project.environment || '') !== environmentFilter) return false;
    if (dateFrom || dateTo) {
      if (!project.lastRunAt) return false;
      const at = new Date(project.lastRunAt);
      if (dateFrom && at < dayStart(dateFrom)) return false;
      if (dateTo && at > dayEnd(dateTo)) return false;
    }
    return true;
  }), [items, author, environmentFilter, dateFrom, dateTo, lang]);

  const handleCreate = async (e) => {
    e.preventDefault();
    setError(null);
    try {
      const { data } = await projectsApi.create({
        name,
        description,
        environment: environment || null,
        baseUrl: baseUrl || null,
        secondBaseUrl: secondBaseUrl || null,
        allowHttp,
        openApiUrl: openApiUrl || null,
        sourceLocation: sourceLocation || null,
        localSourcePath: localSourcePath || null,
        gitlabUsername: gitlabUsername || null,
        gitlabPassword: gitlabPassword || null,
        qualityThresholdId: passThreshold || null,
        sshHost: sshHost || null,
        sshUsername: sshUsername || null,
        sshPassword: sshPassword || null,
        targetServer: targetServer || null,
        serverMemory: serverMemory || null,
        serverRam: serverRam || null,
        serverOs: serverOs || null,
        testIin: testIin || null
      });
      setName(''); setDescription(''); setEnvironment(''); setBaseUrl(''); setSecondBaseUrl(''); setAllowHttp(false); setOpenApiUrl(''); setSourceLocation(''); setLocalSourcePath(''); setGitlabUsername(''); setGitlabPassword(''); setPassThreshold('');
      setTargetServer(''); setServerMemory(''); setServerRam(''); setServerOs(''); setTestIin('');
      setSshHost(''); setSshUsername(''); setSshPassword('');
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
          <MenuSelect
            ariaLabel={t('projects.environment')}
            value={environment}
            onChange={setEnvironment}
            options={[
              { value: '', label: t('projects.environment') },
              { value: 'internal', label: t('projects.envInternal') },
              { value: 'external', label: t('projects.envExternal') }
            ]}
          />
          <input placeholder={t('projects.baseUrl')} className="input" value={baseUrl} onChange={(e) => setBaseUrl(e.target.value)} />
          <input placeholder={t('projects.secondBaseUrl')} className="input" value={secondBaseUrl} onChange={(e) => setSecondBaseUrl(e.target.value)} />
          <input placeholder={t('projects.openApi')} className="input" value={openApiUrl} onChange={(e) => setOpenApiUrl(e.target.value)} />
          <fieldset className="md:col-span-3 rounded-lg border border-slate-200 p-3">
            <legend className="px-1 text-sm font-medium text-navy-900">{t('projects.gitlabTitle')}</legend>
            <div className="grid gap-3 md:grid-cols-2">
              <input placeholder={t('projects.source')} className="input md:col-span-2" value={sourceLocation} onChange={(e) => setSourceLocation(e.target.value)} />
              <input placeholder={t('projects.localSource')} className="input md:col-span-2" value={localSourcePath} onChange={(e) => setLocalSourcePath(e.target.value)} />
              <input placeholder={t('projects.gitlabUser')} className="input" autoComplete="off" value={gitlabUsername} onChange={(e) => setGitlabUsername(e.target.value)} />
              <input placeholder={t('projects.gitlabPassword')} className="input" type="password" autoComplete="new-password" value={gitlabPassword} onChange={(e) => setGitlabPassword(e.target.value)} />
              <label className="md:col-span-2 flex items-start gap-2 text-sm text-navy-900">
                <input type="checkbox" className="mt-1" checked={allowHttp} onChange={(e) => setAllowHttp(e.target.checked)} />
                <span>
                  <span className="font-medium">{t('projects.allowHttp')}</span>
                  <span className="block text-xs text-slate-500">{t('projects.allowHttpNote')}</span>
                </span>
              </label>
            </div>
          </fieldset>
          <fieldset className="md:col-span-3 rounded-lg border border-slate-200 p-3">
            <legend className="px-1 text-sm font-medium text-navy-900">{t('projects.serverTitle')}</legend>
            <p className="mb-3 text-xs text-slate-500">{t('projects.serverNote')}</p>
            <div className="grid gap-3 md:grid-cols-2">
              <input placeholder={t('projects.serverHost')} className="input" value={targetServer} onChange={(e) => setTargetServer(e.target.value)} />
              <input placeholder={t('projects.serverOs')} className="input" value={serverOs} onChange={(e) => setServerOs(e.target.value)} />
              <input placeholder={t('projects.serverMemory')} className="input" value={serverMemory} onChange={(e) => setServerMemory(e.target.value)} />
              <input placeholder={t('projects.serverRam')} className="input" value={serverRam} onChange={(e) => setServerRam(e.target.value)} />
              <input placeholder={t('projects.testIin')} className="input" value={testIin} onChange={(e) => setTestIin(e.target.value)} inputMode="numeric" autoComplete="off" maxLength={32} />
            </div>
          </fieldset>
          <fieldset className="md:col-span-3 rounded-lg border border-slate-200 p-3">
            <legend className="px-1 text-sm font-medium text-navy-900">{t('projects.sshTitle')}</legend>
            <p className="mb-3 text-xs text-slate-500">{t('projects.sshNote')}</p>
            <div className="grid gap-3 md:grid-cols-3">
              <input placeholder={t('projects.sshHost')} className="input" value={sshHost} onChange={(e) => setSshHost(e.target.value)} autoComplete="off" />
              <input placeholder={t('projects.sshUser')} className="input" value={sshUsername} onChange={(e) => setSshUsername(e.target.value)} autoComplete="off" />
              <input placeholder={t('projects.sshPassword')} className="input" type="password" value={sshPassword} onChange={(e) => setSshPassword(e.target.value)} autoComplete="new-password" />
            </div>
          </fieldset>
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.gatePick')}
            <MenuSelect
              className="mt-1"
              ariaLabel={t('projects.gatePick')}
              value={passThreshold}
              onChange={setPassThreshold}
              options={[
                { value: '', label: t('projects.gateNone') },
                ...thresholds.map((item) => ({ value: item.id, label: item.name }))
              ]}
            />
          </label>
          <button className="btn-primary">{t('projects.create')}</button>
        </form>
      )}
      {error && <p className="text-sm text-red-600">{error}</p>}
      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100">
          <h2 className="catalog-section-title">{t('projects.list')}</h2>
        </div>
        <div className="px-4 py-3 border-b border-slate-100 grid md:grid-cols-4 gap-3">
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
            <MenuSelect
              className="mt-1"
              ariaLabel={t('projects.filterAuthor')}
              value={author}
              onChange={setAuthor}
              options={[
                { value: '', label: t('projects.filterAll') },
                ...[...new Set(items.map(authorName).filter(Boolean))].sort((a, b) => a.localeCompare(b)).map((value) => ({ value, label: value }))
              ]}
            />
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('projects.environment')}
            <MenuSelect
              className="mt-1"
              ariaLabel={t('projects.environment')}
              value={environmentFilter}
              onChange={setEnvironmentFilter}
              options={[
                { value: '', label: t('projects.filterAll') },
                { value: 'internal', label: t('projects.envInternal') },
                { value: 'external', label: t('projects.envExternal') }
              ]}
            />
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
                          className="inline-block h-10 w-10 shrink-0 animate-spin rounded-full border-4 border-slate-200 border-t-navy-800"
                          role="status"
                          aria-label={t('projects.running')}
                        />
                      )}
                    </span>
                    <p className="text-xs text-slate-400 mt-0.5">{t('projects.apiCount', { n: project.apiCount ?? 0 })}</p>
                  </td>
                  <td className="px-4 py-3 text-center text-slate-500">{authorName(project) || t('projects.none')}</td>
                  <td className="px-4 py-3 text-center text-slate-500">
                    {project.lastRunAt ? formatDateTime(project.lastRunAt) : t('projects.none')}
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
