import { useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { NotificationManager } from 'react-notifications';
import { useSelector } from 'react-redux';
import { endpointsApi, projectsApi } from '../../services/apiClient';
import { useLocale } from '../../i18n/LocaleContext';
import { verdictText } from '../../lib/quality';
import PageHeader from '../shell/PageHeader';
import MenuSelect from '../shell/MenuSelect';

function failureOf(err) {
  const data = err.response?.data;
  const message = data?.error || err.message;
  let log = data?.log || '';
  if (!log && data && data.error == null) {
    log = typeof data === 'string' ? data : JSON.stringify(data, null, 2);
  }
  if (err.response) {
    const head = `HTTP ${err.response.status}${err.response.statusText ? ` ${err.response.statusText}` : ''}`;
    log = log ? `${head}\n${log}` : head;
  }
  return { message, log };
}

function splitStoredError(text) {
  if (!text) return { message: '', log: '' };
  const breakAt = text.indexOf('\n');
  if (breakAt < 0) return { message: text, log: '' };
  return { message: text.slice(0, breakAt), log: text.slice(breakAt + 1) };
}

function ResponseLog({ message, log, onDelete }) {
  const { t } = useLocale();
  if (!message) return null;
  if (!log) return <p className="text-sm text-red-600">{message}</p>;
  return (
    <details className="log-disclosure rounded border border-red-200 bg-red-50 text-sm">
      <summary className="cursor-pointer px-3 py-2 text-red-700">
        <span className="min-w-0 flex-1">{message}</span>
        {onDelete && (
          <button
            type="button"
            className="log-delete"
            onClick={(e) => {
              e.preventDefault();
              e.stopPropagation();
              onDelete();
            }}
          >
            {t('projects.deleteLog')}
          </button>
        )}
      </summary>
      <div className="border-t border-red-200 px-3 py-2">
        <p className="mb-1 text-xs font-semibold text-navy-900">{t('projects.responseLog')}</p>
        <pre className="max-h-64 overflow-auto whitespace-pre-wrap text-xs text-slate-800">{log}</pre>
      </div>
    </details>
  );
}

export default function ProjectDetail() {
  const { t } = useLocale();
  const { id } = useParams();
  const role = useSelector((s) => s.auth.role);
  const canWrite = ['admin', 'ci', 'operator'].includes(role);
  const isAdmin = role === 'admin';
  const [project, setProject] = useState(null);
  const [endpoints, setEndpoints] = useState([]);
  const [form, setForm] = useState({ name: '', url: '', method: 'GET', description: '' });
  const [scan, setScan] = useState({ openApiUrl: '', baseUrl: '' });
  const [sourceLocation, setSourceLocation] = useState('');
  const [localSourcePath, setLocalSourcePath] = useState('');
  const [gitlabUsername, setGitlabUsername] = useState('');
  const [gitlabPassword, setGitlabPassword] = useState('');
  const [hasGitlabPassword, setHasGitlabPassword] = useState(false);
  const [secondBaseUrl, setSecondBaseUrl] = useState('');
  const [allowHttp, setAllowHttp] = useState(false);
  const [targetServer, setTargetServer] = useState('');
  const [serverMemory, setServerMemory] = useState('');
  const [serverRam, setServerRam] = useState('');
  const [serverOs, setServerOs] = useState('');
  const [testIin, setTestIin] = useState('');
  const [sshHost, setSshHost] = useState('');
  const [sshUsername, setSshUsername] = useState('');
  const [sshPassword, setSshPassword] = useState('');
  const [hasSshPassword, setHasSshPassword] = useState(false);
  const [sshLinux, setSshLinux] = useState('');
  const [sshWindows, setSshWindows] = useState('');
  const [auth, setAuth] = useState({ username: '', password: '', staticToken: '', loginPath: '' });
  const [authMeta, setAuthMeta] = useState(null);
  const [run, setRun] = useState(null);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState(null);
  const [errorLog, setErrorLog] = useState('');
  const [logs, setLogs] = useState([]);
  const [notice, setNotice] = useState(null);

  const showError = async (err) => {
    const { message, log } = failureOf(err);
    setError(message);
    setErrorLog(log);
    try {
      const { data } = await projectsApi.listLogs(id);
      setLogs(Array.isArray(data) ? data : []);
    } catch {
      /* плашка ошибки уже показана */
    }
  };
  const clearError = () => { setError(null); setErrorLog(''); };

  const reload = async () => {
    const [{ data: p }, { data: eps }, authRes, runsRes, logsRes] = await Promise.all([
      projectsApi.get(id), endpointsApi.list(id),
      projectsApi.getAuth(id).catch(() => ({ data: null })),
      projectsApi.listRuns(id).catch(() => ({ data: [] })),
      projectsApi.listLogs(id).catch(() => ({ data: [] }))
    ]);
    setProject(p); setEndpoints(eps); setSourceLocation(p.sourceLocation || ''); setLocalSourcePath(p.localSourcePath || ''); setSecondBaseUrl(p.secondBaseUrl || ''); setAllowHttp(!!p.allowHttp);
    setGitlabUsername(p.gitlabUsername || ''); setHasGitlabPassword(!!p.hasGitlabPassword); setGitlabPassword('');
    setTargetServer(p.targetServer || '');
    setServerMemory(p.serverMemory || '');
    setServerRam(p.serverRam || '');
    setServerOs(p.serverOs || '');
    setTestIin(p.testIin || '');
    setSshHost(p.sshHost || '');
    setSshUsername(p.sshUsername || '');
    setHasSshPassword(!!p.hasSshPassword);
    setSshPassword('');
    setSshLinux(p.sshLinuxCommand || '');
    setSshWindows(p.sshWindowsCommand || '');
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
    setLogs(Array.isArray(logsRes.data) ? logsRes.data : []);
  };

  useEffect(() => {
    reload().catch((e) => {
      const failed = failureOf(e);
      setError(failed.message);
      setErrorLog(failed.log);
    });
  }, [id]);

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
        if (data.status !== 'completed' && data.status !== 'incompleted' && data.status !== 'failed' && data.status !== 'cancelled') return;
        if (alertedRun.current !== data.runId) {
          alertedRun.current = data.runId;
          const ok = data.status === 'completed';
          const text = data.status === 'cancelled'
            ? t('projects.stopped')
            : data.status === 'incompleted'
              ? 'incompleted'
              : ok
                ? t('projects.runFinishedNamed', { name: project?.name || '' })
                : splitStoredError(data.error).message || data.status;
          if (data.status === 'failed') NotificationManager.error(text, t('error'));
          else if (data.status === 'incompleted') NotificationManager.warning(text, t('projects.lastRun'));
          else NotificationManager.success(text, t('success'));
        }
        await reload();
      } catch {
        /* прогон ещё может быть недоступен */
      }
    }, 2000);
    return () => { stop = true; clearInterval(timer); };
  }, [scanning, run?.runId, project?.name, t]);

  const handleDeleteLog = async (logId) => {
    if (scanning) return;
    const removed = logs.find((item) => item.id === logId);
    try {
      await projectsApi.deleteLog(id, logId);
      if (removed && removed.message === error) clearError();
      await reload();
    } catch (err) {
      showError(err);
    }
  };

  const handleAdd = async (e) => {
    e.preventDefault();
    if (run?.status === 'queued' || run?.status === 'running') return;
    try {
      await endpointsApi.create(id, { ...form, isActive: true });
      setForm({ name: '', url: '', method: 'GET', description: '' });
      await reload();
    } catch (err) {
      showError(err);
    }
  };

  if (!project) {
    return (
      <div className="space-y-4">
        <ResponseLog message={error} log={errorLog} />
        {!error && <p className="text-slate-500">{t('projects.loading')}</p>}
      </div>
    );
  }

  return (
    <div className="space-y-4">
      <PageHeader title={project.name} subtitle={project.description}>
        <Link to="/projects" className="text-sm text-navy-700">{t('projects.back')}</Link>
      </PageHeader>
      {!logs.some((item) => item.message === error) && <ResponseLog message={error} log={errorLog} />}
      {logs.some((item) => item.runId !== run?.runId) && (
        <section className="space-y-2">
          <h2 className="text-sm font-semibold text-navy-900">{t('projects.savedLogs')}</h2>
          {logs.filter((item) => item.runId !== run?.runId).map((item) => (
            <ResponseLog
              key={item.id}
              message={item.message}
              log={item.body || ''}
              onDelete={canWrite ? () => handleDeleteLog(item.id) : undefined}
            />
          ))}
        </section>
      )}
      {scanning && <p className="text-sm text-navy-800">{t('projects.scanLocked')}</p>}

      <form
        className="card p-4 space-y-3"
        onSubmit={async (e) => {
          e.preventDefault();
          if (!canWrite || scanning) return;
          clearError(); setNotice(null);
          try {
            const { data } = await projectsApi.update(id, {
              targetServer,
              serverMemory,
              serverRam,
              serverOs,
              testIin
            });
            setTargetServer(data.targetServer || '');
            setServerMemory(data.serverMemory || '');
            setServerRam(data.serverRam || '');
            setServerOs(data.serverOs || '');
            setTestIin(data.testIin || '');
            setNotice(t('projects.serverSaved'));
          } catch (err) {
            showError(err);
          }
        }}
      >
        <fieldset disabled={!canWrite || scanning} className="space-y-3 border-0 p-0 m-0 min-w-0">
          <legend className="text-sm font-medium text-navy-900">{t('projects.serverTitle')}</legend>
          <p className="text-xs text-slate-500">{t('projects.serverNote')}</p>
          <div className="grid gap-3 md:grid-cols-2">
            <input className="input" placeholder={t('projects.serverHost')} value={targetServer} onChange={(e) => setTargetServer(e.target.value)} />
            <input className="input" placeholder={t('projects.serverOs')} value={serverOs} onChange={(e) => setServerOs(e.target.value)} />
            <input className="input" placeholder={t('projects.serverMemory')} value={serverMemory} onChange={(e) => setServerMemory(e.target.value)} />
            <input className="input" placeholder={t('projects.serverRam')} value={serverRam} onChange={(e) => setServerRam(e.target.value)} />
            <input className="input" placeholder={t('projects.testIin')} value={testIin} onChange={(e) => setTestIin(e.target.value)} inputMode="numeric" autoComplete="off" maxLength={32} />
          </div>
          {canWrite && <button className="btn-primary" disabled={scanning}>{t('projects.serverSave')}</button>}
        </fieldset>
      </form>

      {canWrite && (
        <form
          className="card p-4 space-y-3"
          autoComplete="off"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            clearError(); setNotice(null);
            try {
              const { data } = await projectsApi.update(id, {
                sshHost,
                sshUsername,
                ...(sshPassword ? { sshPassword } : {})
              });
              setSshHost(data.sshHost || '');
              setSshUsername(data.sshUsername || '');
              setHasSshPassword(!!data.hasSshPassword);
              setSshPassword('');
              setNotice(t('projects.sshSaved'));
            } catch (err) {
              showError(err);
            }
          }}
        >
          <fieldset disabled={scanning} className="space-y-3 border-0 p-0 m-0 min-w-0">
            <legend className="text-sm font-medium text-navy-900">{t('projects.sshTitle')}</legend>
            <p className="text-xs text-slate-500">{t('projects.sshNote')}</p>
            <div className="grid gap-3 md:grid-cols-3">
              <input className="input" autoComplete="off" placeholder={t('projects.sshHost')} value={sshHost} onChange={(e) => setSshHost(e.target.value)} />
              <input className="input" autoComplete="off" placeholder={t('projects.sshUser')} value={sshUsername} onChange={(e) => setSshUsername(e.target.value)} />
              <input className="input" autoComplete="new-password" type="password" placeholder={hasSshPassword ? t('projects.secretKept') : t('projects.sshPassword')} value={sshPassword} onChange={(e) => setSshPassword(e.target.value)} />
            </div>
            <button className="btn-primary" disabled={scanning}>{t('projects.saveAuth')}</button>
          </fieldset>
        </form>
      )}

      {canWrite && (
        <form
          className="card p-4 grid md:grid-cols-2 gap-3"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            clearError(); setNotice(null);
            try {
              await projectsApi.update(id, {
                name: project.name,
                description: project.description,
                environment: project.environment,
                team: project.team,
                baseUrl: project.baseUrl,
                secondBaseUrl,
                allowHttp,
                openApiUrl: project.openApiUrl,
                sourceLocation,
                localSourcePath,
                gitlabUsername,
                ...(gitlabPassword ? { gitlabPassword } : {})
              });
              setNotice(t('projects.sourceSaved'));
              await reload();
            } catch (err) {
              showError(err);
            }
          }}
        >
          <fieldset disabled={scanning} className="md:col-span-2 rounded-lg border border-slate-200 p-3">
            <legend className="px-1 text-sm font-medium text-navy-900">{t('projects.gitlabTitle')}</legend>
            <div className="grid gap-3 md:grid-cols-2">
              <input className="input md:col-span-2" placeholder={t('projects.source')} value={sourceLocation} onChange={(e) => setSourceLocation(e.target.value)} />
              <input className="input md:col-span-2" placeholder={t('projects.localSource')} value={localSourcePath} onChange={(e) => setLocalSourcePath(e.target.value)} />
              <input className="input" autoComplete="off" placeholder={t('projects.gitlabUser')} value={gitlabUsername} onChange={(e) => setGitlabUsername(e.target.value)} />
              <input className="input" autoComplete="new-password" type="password" placeholder={hasGitlabPassword ? t('projects.secretKept') : t('projects.gitlabPassword')} value={gitlabPassword} onChange={(e) => setGitlabPassword(e.target.value)} />
              <label className="md:col-span-2 flex items-start gap-2 text-sm text-navy-900">
                <input type="checkbox" className="mt-1" checked={allowHttp} onChange={(e) => setAllowHttp(e.target.checked)} />
                <span>
                  <span className="font-medium">{t('projects.allowHttp')}</span>
                  <span className="block text-xs text-slate-500">{t('projects.allowHttpNote')}</span>
                </span>
              </label>
            </div>
          </fieldset>
          <input className="input md:col-span-2" placeholder={t('projects.secondBaseUrl')} value={secondBaseUrl} onChange={(e) => setSecondBaseUrl(e.target.value)} disabled={scanning} />
          <button className="btn-primary" disabled={scanning}>{t('projects.saveSource')}</button>
        </form>
      )}

      {isAdmin && (
        <form
          className="card p-4 space-y-3"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            clearError(); setNotice(null);
            try {
              const { data } = await projectsApi.updateSshCommands(id, {
                linuxCommand: sshLinux,
                windowsCommand: sshWindows
              });
              setSshLinux(data.sshLinuxCommand || '');
              setSshWindows(data.sshWindowsCommand || '');
              setNotice(t('projects.sshScriptSaved'));
            } catch (err) {
              showError(err);
            }
          }}
        >
          <fieldset disabled={scanning} className="space-y-3 border-0 p-0 m-0 min-w-0">
            <h2 className="font-semibold text-navy-900">{t('projects.sshScriptTitle')}</h2>
            <p className="text-xs text-slate-500">{t('projects.sshScriptNote')}</p>
            <label className="block text-xs font-medium text-navy-900">
              {t('projects.sshLinux')}
              <textarea className="input mt-1 min-h-24 font-mono text-xs" value={sshLinux} onChange={(e) => setSshLinux(e.target.value)} />
            </label>
            <label className="block text-xs font-medium text-navy-900">
              {t('projects.sshWindows')}
              <textarea className="input mt-1 min-h-24 font-mono text-xs" value={sshWindows} onChange={(e) => setSshWindows(e.target.value)} />
            </label>
            <button className="btn-primary" disabled={scanning}>{t('projects.sshScriptSave')}</button>
          </fieldset>
        </form>
      )}

      {canWrite && (
        <form
          className="card p-4"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            clearError(); setNotice(null); setBusy('scan');
            try {
              const { data } = await projectsApi.discover(id, scan);
              setNotice(t('projects.found', { n: data.length }));
              await reload();
            } catch (err) {
              showError(err);
            } finally { setBusy(''); }
          }}
        >
          <fieldset disabled={scanning} className="grid md:grid-cols-2 gap-3 border-0 p-0 m-0 min-w-0">
          <input className="input" placeholder={t('projects.openApi')} value={scan.openApiUrl} onChange={(e) => setScan({ ...scan, openApiUrl: e.target.value })} />
          <input className="input" placeholder={t('projects.baseUrl')} value={scan.baseUrl} onChange={(e) => setScan({ ...scan, baseUrl: e.target.value })} />
          </fieldset>
          <div className="mt-3 flex flex-wrap gap-3">
          <button className="btn-ghost" disabled={busy || scanning}>{busy === 'scan' ? t('projects.scanning') : t('projects.scan')}</button>
          <button
            type="button"
            className="btn-primary"
            disabled={busy === 'run' || scanning}
            onClick={async () => {
              clearError(); setNotice(null); setBusy('run');
              try {
                const { data } = await projectsApi.startRun(id, { failOnWarn: true });
                setRun(data);
                setNotice(t('projects.runQueued'));
                NotificationManager.success(t('projects.runQueued'), t('success'));
              } catch (err) {
                const { message, log } = failureOf(err);
                setError(message);
                setErrorLog(log);
                NotificationManager.error(message, t('error'));
              } finally { setBusy(''); }
            }}
          >
            {busy === 'run' || scanning ? t('projects.running') : t('projects.run')}
          </button>
          <button
              type="button"
              className="btn-stop"
              disabled={!scanning || busy === 'stop'}
              onClick={async () => {
                if (!run?.runId) return;
                clearError(); setBusy('stop');
                try {
                  const { data } = await projectsApi.stopRun(run.runId);
                  setRun(data);
                  setNotice(t('projects.stopping'));
                } catch (err) {
                  const { message, log } = failureOf(err);
                  setError(message);
                  setErrorLog(log);
                  NotificationManager.error(message, t('error'));
                } finally { setBusy(''); }
              }}
            >
              {busy === 'stop' ? t('projects.stopping') : t('projects.stop')}
            </button>
          </div>
        </form>
      )}
      {canWrite && (
        <form
          className="card p-4"
          autoComplete="off"
          onSubmit={async (e) => {
            e.preventDefault();
            if (scanning) return;
            clearError(); setNotice(null);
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
              showError(err);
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
          <p>{run.status === 'cancelled' ? t('projects.stopped') : (verdictText(run.verdict || run.status) || run.status)} · {run.score ?? '—'} / {run.threshold} ({run.thresholdSource})</p>
          {run.status === 'running' || run.status === 'queued' ? <p>{t('projects.progress')}: {run.progress}%</p> : null}
          {Array.isArray(run.notMeasured) && run.notMeasured.length > 0 && (
            <p className="text-slate-500">{t('projects.notMeasured')}: {run.notMeasured.join(', ')}</p>
          )}
          <ResponseLog
            message={splitStoredError(run.error).message}
            log={run.log || splitStoredError(run.error).log}
            onDelete={canWrite && logs.some((item) => item.runId === run.runId)
              ? () => handleDeleteLog(logs.find((item) => item.runId === run.runId).id)
              : undefined}
          />
        </section>
      )}
      {notice && <p className="text-sm text-emerald-700">{notice}</p>}

      {canWrite && (
        <form onSubmit={handleAdd} className="card p-4">
          <fieldset disabled={scanning} className="grid md:grid-cols-5 gap-3 border-0 p-0 m-0 min-w-0">
          <input required placeholder={t('projects.endpointName')} className="input" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          <input required placeholder="https://api.example.com/v1/x" className="md:col-span-2 input" value={form.url} onChange={(e) => setForm({ ...form, url: e.target.value })} />
          <MenuSelect
            ariaLabel={form.method}
            value={form.method}
            onChange={(method) => setForm({ ...form, method })}
            options={['GET', 'POST', 'PUT', 'DELETE', 'PATCH'].map((method) => ({ value: method, label: method }))}
          />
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
