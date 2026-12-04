import { useEffect, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { DocumentArrowDownIcon } from '@heroicons/react/24/outline';
import { projectsApi } from '../../services/apiClient';
import { fmt, gateTone } from '../../lib/quality';
import { num } from '../../lib/criterion';
import { downloadQualityReport } from '../../lib/qualityReport';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';
import OverallQualityCard from '../criteria/OverallQualityCard';
import CriteriaTabs from '../criteria/CriteriaTabs';
import { useQualityContext } from '../../hooks/useQualityContext';
import { buildHomeDemo } from '../../demo/homeFixtures';

export default function Dashboard() {
  const { t, locale } = useLocale();
  const qualityLive = useQualityContext();
  const [params] = useSearchParams();
  const demoVariant = params.get('demo');
  const demo = useMemo(
    () => (demoVariant ? buildHomeDemo(demoVariant) : null),
    [demoVariant]
  );
  const quality = demo?.quality || qualityLive;

  const [projects, setProjects] = useState([]);
  const [tested, setTested] = useState([]);
  const [loading, setLoading] = useState(!demo);
  const [error, setError] = useState(null);
  const [reportError, setReportError] = useState(null);
  const [reportBusy, setReportBusy] = useState(false);

  useEffect(() => {
    if (demo) {
      const list = demo.overview.projects || [];
      setProjects(list);
      setTested(
        list
          .filter((p) => p.lastRunAt)
          .sort((a, b) => new Date(b.lastRunAt) - new Date(a.lastRunAt))
          .map((p) => ({
            project: { id: p.id, name: p.name, endpointCount: p.apiCount ?? 0 },
            quality: {
              averageScore: p.score,
              recommendedScore: p.threshold,
              verdict: p.verdict,
              thresholdIsDefault: p.thresholdIsDefault
            },
            last: { measuredAt: p.lastRunAt, endpointName: p.trigger }
          }))
      );
      setLoading(false);
      setError(null);
      return undefined;
    }

    let cancelled = false;
    (async () => {
      try {
        const { data: overview } = await projectsApi.overview();
        if (cancelled) return;
        const list = overview.projects || [];
        setProjects(list);
        setTested(
          list
            .filter((p) => p.lastRunAt)
            .sort((a, b) => new Date(b.lastRunAt) - new Date(a.lastRunAt))
            .map((p) => ({
              project: { id: p.id, name: p.name, endpointCount: p.apiCount ?? p.endpointCount ?? 0 },
              quality: {
                averageScore: p.score,
                recommendedScore: p.threshold,
                verdict: p.verdict,
                thresholdIsDefault: p.thresholdIsDefault
              },
              last: { measuredAt: p.lastRunAt, endpointName: p.trigger }
            }))
        );
      } catch (e) {
        if (!cancelled) setError(e.response?.data?.error || e.message);
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => { cancelled = true; };
  }, [demo]);

  const apiCount = projects.reduce((sum, p) => sum + (p.apiCount || p.endpointCount || 0), 0);
  const obtained = quality.summary?.scoredEndpoints
    ? num(quality.summary.averageScore)
    : num(quality.latest?.overallScore);
  const threshold = num(quality.summary?.recommendedScore) ?? num(quality.gate?.passThreshold) ?? 85;
  const tone = gateTone(quality.summary?.verdict || quality.latest?.status);
  const scoreClass = tone.tone === 'pass' ? 'success' : tone.tone === 'warn' ? 'warning' : tone.tone === 'fail' ? 'failed' : 'na';

  const handleReport = async () => {
    if (!quality.latest) return;
    setReportBusy(true);
    setReportError(null);
    try {
      await downloadQualityReport(quality, t, locale);
    } catch (e) {
      setReportError(e.message || t('error'));
    } finally {
      setReportBusy(false);
    }
  };

  return (
    <div className="space-y-4">
      <PageHeader title={t('overview.title')} subtitle={t('overview.subtitle')} />
      <section className={`hero-score ${scoreClass}`}>
        <div>
          <p>{t('overview.score')}</p>
          <strong>{obtained == null ? '—' : fmt(obtained, 1)}</strong>
        </div>
        <div className="hero-threshold">
          <p>{t('overview.threshold')}</p>
          <b>{fmt(threshold, 0)}</b>
        </div>
        <div className="hero-verdict">
          <span className={`gate-pill ${tone.tone || 'na'}`}>
            {tone.label}
          </span>
          <button
            type="button"
            className={reportBusy ? 'report-icon is-busy' : 'report-icon'}
            disabled={!quality.latest || reportBusy}
            aria-label={reportBusy ? t('report.busy') : t('report.button')}
            title={quality.latest ? t('report.button') : t('report.empty')}
            onClick={handleReport}
          >
            <DocumentArrowDownIcon />
          </button>
          {reportError && <p className="login-error">{reportError}</p>}
        </div>
      </section>
      <OverallQualityCard ctx={quality} afterContribution={<CriteriaTabs ctx={quality} />} />
      {error && <p className="login-error">{error}</p>}
      <section className="overview-stats">
        <article className="stat-card">
          <p>{t('overview.projects')}</p>
          <strong>{loading ? '—' : projects.length}</strong>
        </article>
        <article className="stat-card">
          <p>{t('overview.apis')}</p>
          <strong>{loading ? '—' : apiCount}</strong>
        </article>
        <article className="stat-card">
          <p>{t('overview.testedCount')}</p>
          <strong>{loading ? '—' : tested.length}</strong>
        </article>
      </section>
      <section className="card overflow-hidden">
        <div className="px-4 py-3 border-b border-slate-100">
          <h2 className="catalog-section-title">{t('overview.tested')}</h2>
        </div>
        {loading ? (
          <p className="px-4 py-6 text-sm text-slate-400">{t('projects.loading')}</p>
        ) : tested.length === 0 ? (
          <p className="px-4 py-6 text-sm text-slate-400">{t('overview.empty')}</p>
        ) : (
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-slate-500">
              <tr>
                <th className="text-center font-medium px-4 py-3">{t('projects.name')}</th>
                <th className="text-center font-medium px-4 py-3">{t('overview.lastTest')}</th>
                <th className="text-center font-medium px-4 py-3">{t('overview.score')}</th>
                <th className="text-center font-medium px-4 py-3">{t('overview.recommended')}</th>
                <th className="text-center font-medium px-4 py-3">{t('projects.gate')}</th>
              </tr>
            </thead>
            <tbody>
              {tested.map(({ project, quality: qRow, last }) => {
                const rowTone = gateTone(qRow?.verdict || qRow?.projectGate);
                const selected = project.id === quality.projectId;
                return (
                  <tr key={project.id} className={selected ? 'border-t border-slate-100 bg-slate-50' : 'border-t border-slate-100'}>
                    <td className="px-4 py-3 text-center">
                      <button
                        type="button"
                        className="font-semibold text-navy-900 hover:text-navy-700"
                        onClick={() => quality.selectProject(project.id)}
                      >
                        {project.name}
                      </button>
                      <p className="text-xs text-slate-400 mt-0.5">{t('projects.apiCount', { n: project.endpointCount })}</p>
                    </td>
                    <td className="px-4 py-3 text-center text-slate-500">
                      {new Date(last.measuredAt).toLocaleString(locale)}
                      {last.endpointName ? <p className="text-xs text-slate-400 mt-0.5">{last.endpointName}</p> : null}
                    </td>
                    <td className="px-4 py-3 text-center font-medium">{fmt(qRow?.averageScore, 1)}</td>
                    <td className="px-4 py-3 text-center text-slate-500">{fmt(qRow?.recommendedScore ?? 85, 0)}</td>
                    <td className="px-4 py-3 text-center">
                      <span className={`inline-flex pill ${rowTone.bg} ${rowTone.text} ${rowTone.border}`}>{rowTone.label}</span>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        )}
      </section>
    </div>
  );
}
