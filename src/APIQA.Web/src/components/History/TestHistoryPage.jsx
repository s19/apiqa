import { useEffect, useMemo, useState } from 'react';
import { DocumentArrowDownIcon } from '@heroicons/react/24/outline';
import { projectsApi } from '../../services/apiClient';
import { fmt, gateTone } from '../../lib/quality';
import { downloadRunReport } from '../../lib/qualityReport';
import { useLocale } from '../../i18n/LocaleContext';
import { useQualityContext } from '../../hooks/useQualityContext';
import PageHeader from '../shell/PageHeader';
import MenuSelect from '../shell/MenuSelect';

const PAGE_SIZE = 10;

function authorOf(run, locale) {
  const kazakh = String(locale || '').toLowerCase().startsWith('kk');
  const short = kazakh ? (run.testerShortKz || run.testerShortRu) : (run.testerShortRu || run.testerShortKz);
  return short || run.startedBy || '—';
}

function dayStart(value) {
  const [year, month, day] = value.split('-').map(Number);
  return new Date(year, month - 1, day);
}

function dayEnd(value) {
  const start = dayStart(value);
  return new Date(start.getFullYear(), start.getMonth(), start.getDate(), 23, 59, 59, 999);
}

function runTime(run) {
  const raw = run.finishedAt || run.createdAt;
  const time = raw ? new Date(raw).getTime() : 0;
  return Number.isFinite(time) ? time : 0;
}

function newestFirst(a, b) {
  return runTime(b) - runTime(a);
}

export default function TestHistoryPage() {
  const { t, locale } = useLocale();
  const { projects } = useQualityContext();
  const [runs, setRuns] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [busyId, setBusyId] = useState('');
  const [dateFrom, setDateFrom] = useState('');
  const [dateTo, setDateTo] = useState('');
  const [projectFilter, setProjectFilter] = useState('');
  const [author, setAuthor] = useState('');
  const [page, setPage] = useState(1);

  const projectKey = projects.map((item) => item.id).join(',');

  useEffect(() => {
    if (!projectKey) {
      setRuns([]);
      setLoading(false);
      return undefined;
    }
    let cancelled = false;
    setLoading(true);
    setError(null);
    Promise.all(projects.map(async (project) => {
      try {
        const { data } = await projectsApi.listRuns(project.id);
        return (Array.isArray(data) ? data : []).map((run) => ({ ...run, project }));
      } catch {
        return [];
      }
    }))
      .then((groups) => {
        if (cancelled) return;
        setRuns(groups.flat().sort(newestFirst));
      })
      .catch((e) => {
        if (!cancelled) setError(e.response?.data?.error || e.message);
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => { cancelled = true; };
  }, [projectKey, projects]);

  const authors = useMemo(() => {
    const names = runs.map((run) => authorOf(run, locale)).filter((name) => name && name !== '—');
    return [...new Set(names)].sort((a, b) => a.localeCompare(b, locale));
  }, [runs, locale]);

  const filtered = useMemo(() => runs.filter((run) => {
    if (projectFilter && run.projectId !== projectFilter) return false;
    if (author && authorOf(run, locale) !== author) return false;
    if (dateFrom || dateTo) {
      const at = new Date(run.finishedAt || run.createdAt);
      if (Number.isNaN(at.getTime())) return false;
      if (dateFrom && at < dayStart(dateFrom)) return false;
      if (dateTo && at > dayEnd(dateTo)) return false;
    }
    return true;
  }).sort(newestFirst), [runs, projectFilter, author, dateFrom, dateTo, locale]);

  const pageCount = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const currentPage = Math.min(page, pageCount);
  const visible = filtered.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);

  const changeFilter = (setter) => (event) => {
    setter(event.target.value);
    setPage(1);
  };

  const handleDownload = async (run) => {
    setBusyId(run.runId);
    setError(null);
    try {
      const { data: gate } = await projectsApi.getGate(run.projectId);
      await downloadRunReport(run, run.project, gate, t, locale);
    } catch (e) {
      setError(e.message || t('error'));
    } finally {
      setBusyId('');
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader title={t('history.title')} subtitle={t('history.subtitle')} />
      {error && <p className="login-error">{error}</p>}
      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100 grid md:grid-cols-4 gap-3">
          <label className="text-xs text-navy-900 font-medium">
            {t('history.from')}
            <input className="input mt-1" type="date" value={dateFrom} onChange={changeFilter(setDateFrom)} />
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('history.to')}
            <input className="input mt-1" type="date" value={dateTo} onChange={changeFilter(setDateTo)} />
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('history.project')}
            <MenuSelect
              className="mt-1"
              ariaLabel={t('history.project')}
              value={projectFilter}
              onChange={(value) => { setProjectFilter(value); setPage(1); }}
              options={[
                { value: '', label: t('history.all') },
                ...projects.map((project) => ({ value: project.id, label: project.name }))
              ]}
            />
          </label>
          <label className="text-xs text-navy-900 font-medium">
            {t('history.author')}
            <MenuSelect
              className="mt-1"
              ariaLabel={t('history.author')}
              value={author}
              onChange={(value) => { setAuthor(value); setPage(1); }}
              options={[
                { value: '', label: t('history.all') },
                ...authors.map((name) => ({ value: name, label: name }))
              ]}
            />
          </label>
        </div>
        {loading ? (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.loading')}</p>
        ) : visible.length === 0 ? (
          <p className="px-4 py-6 text-sm text-slate-400">{runs.length === 0 ? t('history.empty') : t('history.filterEmpty')}</p>
        ) : (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-center font-medium px-4 py-3">{t('history.test')}</th>
                <th className="text-center font-medium px-4 py-3">{t('history.project')}</th>
                <th className="text-center font-medium px-4 py-3">{t('history.date')}</th>
                <th className="text-center font-medium px-4 py-3">{t('history.author')}</th>
                <th className="text-center font-medium px-4 py-3">{t('history.score')}</th>
                <th className="text-center font-medium px-4 py-3">{t('history.threshold')}</th>
                <th className="text-center font-medium px-4 py-3">{t('history.download')}</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((run) => {
                const when = run.finishedAt || run.createdAt;
                const tone = gateTone(run.verdict || run.gateStatus || run.status);
                const canDownload = run.score != null;
                return (
                  <tr key={run.runId} className="border-t border-slate-100">
                    <td className="px-4 py-3 text-center">
                      <span className="font-medium text-navy-900">{run.testNumber || '—'}</span>
                      <p className="mt-1">
                        <span className={`inline-flex pill ${tone.bg} ${tone.text} ${tone.border}`}>{tone.label}</span>
                      </p>
                    </td>
                    <td className="px-4 py-3 text-center">{run.project?.name || '—'}</td>
                    <td className="px-4 py-3 text-center text-slate-500">
                      {when ? new Date(when).toLocaleString(locale) : '—'}
                    </td>
                    <td className="px-4 py-3 text-center">{authorOf(run, locale)}</td>
                    <td className="px-4 py-3 text-center font-medium">{fmt(run.score, 1)}</td>
                    <td className="px-4 py-3 text-center text-slate-500">{fmt(run.threshold, 0)}</td>
                    <td className="px-4 py-3 text-center">
                      <button
                        type="button"
                        className={busyId === run.runId ? 'report-icon is-busy' : 'report-icon'}
                        disabled={!canDownload || busyId === run.runId}
                        aria-label={t('history.download')}
                        title={t('history.download')}
                        onClick={() => handleDownload(run)}
                      >
                        <DocumentArrowDownIcon />
                      </button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        )}
        {!loading && filtered.length > 0 && (
          <div className="flex items-center justify-between gap-3 px-4 py-3 border-t border-slate-100">
            <span className="text-sm text-slate-500">{t('history.page', { n: currentPage, total: pageCount })}</span>
            <div className="flex gap-2">
              <button type="button" className="refresh" disabled={currentPage <= 1} onClick={() => setPage(currentPage - 1)}>
                {t('history.prev')}
              </button>
              <button type="button" className="refresh" disabled={currentPage >= pageCount} onClick={() => setPage(currentPage + 1)}>
                {t('history.next')}
              </button>
            </div>
          </div>
        )}
      </section>
    </div>
  );
}
