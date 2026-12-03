import { useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { NotificationManager } from 'react-notifications';
import { useSelector } from 'react-redux';
import { endpointsApi, projectsApi } from '../../services/apiClient';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';

export default function ProjectDetail() {
  const { t } = useLocale();
  const { id } = useParams();
  const canWrite = ['admin', 'ci', 'operator'].includes(useSelector((s) => s.auth.role));
  const [project, setProject] = useState(null);
  const [endpoints, setEndpoints] = useState([]);
  const [form, setForm] = useState({ name: '', url: '', method: 'GET', description: '' });
  const [scan, setScan] = useState({ openApiUrl: '', baseUrl: '' });
  const [sourceLocation, setSourceLocation] = useState('');
  const [auth, setAuth] = useState({ username: '', password: '', staticToken: '', loginPath: '' });
  const [authMeta, setAuthMeta] = useState(null);
  const [run, setRun] = useState(null);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState(null);
  const [notice, setNotice] = useState(null);

  const reload = async () => {
    const [{ data: p }, { data: eps }, authRes, runsRes] = await Promise.all([
      projectsApi.get(id), endpointsApi.list(id),
      projectsApi.getAuth(id).catch(() => ({ data: null })),
      projectsApi.listRuns(id).catch(() => ({ data: [] }))
    ]);
    setProject(p); setEndpoints(eps); setSourceLocation(p.sourceLocation || '');
    setScan((s) => ({ ...s, openApiUrl: p.openApiUrl || s.openApiUrl, baseUrl: p.baseUrl || s.baseUrl }));
    setAuthMeta(authRes.data);
    setAuth((prev) => ({
      username: authRes.data?.username || '',
      loginPath: authRes.data?.loginPath || '',
      password: prev.password,
      staticToken: prev.staticToken,
    }));
    const latest = Array.isArray(runsRes.data) ? runsRes.data[0] : null;
    if (latest) setRun(latest);
  };

  useEffect(() => { reload().catch((e) => setError(e.message)); }, [id]);

  const scanning = run?.status === 'queued' || run?.status === 'running';
  const alertedRun = useRef(null);
  useEffect(() => {
    if (!scanning || !run?.runId) return undefined;
    let stop = false;
    const timer = setInterval(async () => {
      try {
        const { data } = await projectsApi.getRun(run.runId);
        if (stop) return;
        setRun(data);
        if (data.status !== 'completed' && data.status !== 'failed') return;
        if (alertedRun.current !== data.runId) {
          alertedRun.current = data.runId;
          const ok = data.status === 'completed';
          const text = ok
            ? t('projects.runFinishedText', { verdict: data.verdict || data.status, score: data.score ?? '—' })
            : (data.error || data.status);
          if (ok) NotificationManager.success(text, t('success'));
          else NotificationManager.error(text, t('error'));
        }
        await reload();
      } catch {
        /* прогон ещё может быть недоступен */
      }
    }, 2000);
    return () => { stop = true; clearInterval(timer); };
  }, [scanning, run?.runId]);

  const handleAdd = async (e) => {
    e.preventDefault();
    if (run?.status === 'queued' || run?.status === 'running') return;
    try {
      await endpointsApi.create(id, { ...form, isActive: true });
      setForm({ name: '', url: '', method: 'GET', description: '' });
      await reload();
    } catch (err) {
      setError(err.response?.data?.error || err.message);
    }
  };

  if (!project) return <p className="text-slate-500">{t('projects.loading')}</p>;

  return (
    <div className="space-y-4">
      <PageHeader title={project.name} subtitle={project.description}>
        <Link to="/projects" className="text-sm text-navy-700">{t('projects.back')}</Link>
      </PageHeader>
      {error && <p className="text-sm text-red-600">{error}</p>}
      {scanning && <p className="text-sm text-navy-800">{t('projects.scanLocked')}</p>}

      {canWrite && (
        <form
          className="card p-4 grid md:grid-cols-2 gap-3"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            setError(null); setNotice(null);
            try {
              await projectsApi.update(id, {
                name: project.name,
                description: project.description,
                environment: project.environment,
                team: project.team,
                baseUrl: project.baseUrl,
                openApiUrl: project.openApiUrl,
                sourceLocation
              });
              setNotice(t('projects.sourceSaved'));
              await reload();
            } catch (err) {
              setError(err.response?.data?.error || err.message);
            }
          }}
        >
          <fieldset disabled={scanning} className="contents">
            <input className="input md:col-span-2" placeholder={t('projects.source')} value={sourceLocation} onChange={(e) => setSourceLocation(e.target.value)} />
            <button className="btn-primary" disabled={scanning}>{t('projects.saveSource')}</button>
          </fieldset>
        </form>
      )}

      {canWrite && (
        <form
          className="card p-4"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            setError(null); setNotice(null); setBusy('scan');
            try {
              const { data } = await projectsApi.discover(id, scan);
              setNotice(t('projects.found', { n: data.length }));
              await reload();
            } catch (err) {
              setError(err.response?.data?.error || err.message);
            } finally { setBusy(''); }
          }}
        >
          <fieldset disabled={scanning} className="grid md:grid-cols-2 gap-3 border-0 p-0 m-0 min-w-0">
          <input className="input" placeholder={t('projects.openApi')} value={scan.openApiUrl} onChange={(e) => setScan({ ...scan, openApiUrl: e.target.value })} />
          <input className="input" placeholder={t('projects.baseUrl')} value={scan.baseUrl} onChange={(e) => setScan({ ...scan, baseUrl: e.target.value })} />
          <button className="btn-ghost" disabled={busy || scanning}>{busy === 'scan' ? t('projects.scanning') : t('projects.scan')}</button>
          <button
            type="button"
            className="btn-primary"
            disabled={busy || scanning}
            onClick={async () => {
              setError(null); setNotice(null); setBusy('run');
              try {
                const { data } = await projectsApi.startRun(id, { failOnWarn: true });
                setRun(data);
                setNotice(t('projects.runQueued'));
                NotificationManager.success(t('projects.runQueued'), t('success'));
              } catch (err) {
                const message = err.response?.data?.error || err.message;
                setError(message);
                NotificationManager.error(message, t('error'));
              } finally { setBusy(''); }
            }}
          >
            {busy === 'run' || scanning ? t('projects.running') : t('projects.run')}
          </button>
          </fieldset>
        </form>
      )}
      {canWrite && (
        <form
          className="card p-4"
          autoComplete="off"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            setError(null); setNotice(null);
            try {
              const { data } = await projectsApi.putAuth(id, {
                username: auth.username,
                loginPath: auth.loginPath,
                ...(auth.password ? { password: auth.password } : {}),
                ...(auth.staticToken ? { staticToken: auth.staticToken } : {}),
              });
              setAuthMeta(data);
              setAuth({ username: data.username || '', password: '', staticToken: '', loginPath: data.loginPath || '' });
              setNotice(t('projects.authSaved'));
            } catch (err) {
              setError(err.response?.data?.error || err.message);
            }
          }}
        >
          <fieldset disabled={scanning} className="grid md:grid-cols-2 gap-3 border-0 p-0 m-0 min-w-0">
          <h2 className="md:col-span-2 font-semibold text-navy-900">{t('projects.targetAuth')}</h2>
          <input className="input" autoComplete="off" placeholder={t('projects.targetUser')} value={auth.username} onChange={(e) => setAuth({ ...auth, username: e.target.value })} />
          <input className="input" autoComplete="new-password" type="password" placeholder={authMeta?.hasPassword ? t('projects.secretKept') : t('projects.targetPass')} value={auth.password} onChange={(e) => setAuth({ ...auth, password: e.target.value })} />
          <input className="input" autoComplete="off" placeholder={t('projects.loginPath')} value={auth.loginPath} onChange={(e) => setAuth({ ...auth, loginPath: e.target.value })} />
          <input className="input" autoComplete="new-password" type="password" placeholder={authMeta?.hasToken ? t('projects.secretKept') : t('projects.staticToken')} value={auth.staticToken} onChange={(e) => setAuth({ ...auth, staticToken: e.target.value })} />
          <button className="btn-primary" disabled={scanning}>{t('projects.saveAuth')}</button>
          </fieldset>
        </form>
      )}
      {run && (
        <section className="card p-4 space-y-2 text-sm">
          <h2 className="font-semibold text-navy-900">{t('projects.lastRun')}</h2>
          <p>{run.verdict || run.status} · {run.score ?? '—'} / {run.threshold} ({run.thresholdSource})</p>
          {run.status === 'running' || run.status === 'queued' ? <p>{t('projects.progress')}: {run.progress}%</p> : null}
          {Array.isArray(run.notMeasured) && run.notMeasured.length > 0 && (
            <p className="text-slate-500">{t('projects.notMeasured')}: {run.notMeasured.join(', ')}</p>
          )}
          {run.error && <p className="text-red-600">{run.error}</p>}
        </section>
      )}
      {notice && <p className="text-sm text-emerald-700">{notice}</p>}

      {canWrite && (
        <form onSubmit={handleAdd} className="card p-4">
          <fieldset disabled={scanning} className="grid md:grid-cols-5 gap-3 border-0 p-0 m-0 min-w-0">
          <input required placeholder={t('projects.endpointName')} className="input" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          <input required placeholder="https://api.example.com/v1/x" className="md:col-span-2 input" value={form.url} onChange={(e) => setForm({ ...form, url: e.target.value })} />
          <select className="input" value={form.method} onChange={(e) => setForm({ ...form, method: e.target.value })}>
            {['GET', 'POST', 'PUT', 'DELETE', 'PATCH'].map((m) => <option key={m}>{m}</option>)}
          </select>
          <button className="btn-primary" disabled={scanning}>{t('projects.add')}</button>
          </fieldset>
        </form>
      )}

      <ul className="space-y-2">
        {endpoints.map((e) => (
          <li key={e.id} className="card p-4 flex justify-between items-center gap-3">
            <div>
              <span className="text-xs font-mono text-navy-700 mr-2">{e.method}</span>
              <span className="text-navy-900 font-medium">{e.name}</span>
              <p className="text-sm text-slate-500 break-all">{e.url}</p>
            </div>
            <Link to={`/endpoints/${e.id}/quality`} className="text-sm text-navy-700 font-medium">{t('reports.scores')}</Link>
          </li>
        ))}
      </ul>
    </div>
  );
}
