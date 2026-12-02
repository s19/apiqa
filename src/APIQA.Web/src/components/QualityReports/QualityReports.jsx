import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { PolarAngleAxis, PolarGrid, PolarRadiusAxis, Radar, RadarChart, ResponsiveContainer, Tooltip } from 'recharts';
import { qualityApi, securityApi } from '../../services/apiClient';
import { CHAR_LABELS, fmt, gateTone } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';

export default function QualityReports() {
  const { t } = useLocale();
  const { endpointId } = useParams();
  const [history, setHistory] = useState([]);
  const [scans, setScans] = useState([]);
  const [error, setError] = useState(null);

  useEffect(() => {
    Promise.all([
      qualityApi.history(endpointId).then((r) => setHistory(r.data)).catch(() => setHistory([])),
      securityApi.history(endpointId).then((r) => setScans(r.data)).catch(() => setScans([]))
    ]).catch((e) => setError(e.message));
  }, [endpointId]);

  const latest = history[0];
  const tone = gateTone(latest?.status);
  const radar = latest ? CHAR_LABELS.map((c) => ({ k: t(`char.${c.key}`), v: latest.scores?.[c.key] ?? 0 })) : [];

  return (
    <div className="space-y-4">
      <PageHeader title={t('reports.title')}>
        <Link to="/projects" className="text-sm text-navy-700">{t('projects.back')}</Link>
      </PageHeader>
      {error && <p className="text-red-600 text-sm">{error}</p>}
      {!latest && <p className="text-slate-500">{t('reports.empty')}</p>}
      {latest && (
        <div className="grid md:grid-cols-2 gap-3">
          <div className="card p-6">
            <p className="text-slate-500 text-sm">Overall Score</p>
            <p className="text-4xl font-semibold text-navy-900 mt-1">{fmt(latest.overallScore, 1)}</p>
            <span className={`mt-3 inline-flex pill ${tone.bg} ${tone.text} ${tone.border}`}>{tone.label}</span>
          </div>
          <div className="card p-4">
            <div className="h-72">
              <ResponsiveContainer>
                <RadarChart data={radar}>
                  <PolarGrid stroke="#E2E8F0" />
                  <PolarAngleAxis dataKey="k" tick={{ fontSize: 10, fill: '#64748B' }} />
                  <PolarRadiusAxis domain={[0, 100]} tick={false} axisLine={false} />
                  <Radar dataKey="v" stroke="#2563EB" fill="#2563EB" fillOpacity={0.35} />
                  <Tooltip />
                </RadarChart>
              </ResponsiveContainer>
            </div>
            <p className="chart-source">{t('footer')}</p>
          </div>
        </div>
      )}
      <section className="card p-4">
        <h2 className="font-semibold text-navy-900 mb-2">{t('reports.history')}</h2>
        <ul className="text-sm divide-y divide-slate-100">
          {history.map((h) => {
            const statusTone = gateTone(h.status);
            return (
              <li key={h.id} className="flex justify-between py-2">
                <span className="text-slate-500">{new Date(h.measuredAt).toLocaleString()}</span>
                <span className={statusTone.text}>{fmt(h.overallScore, 1)} · {statusTone.label}</span>
              </li>
            );
          })}
        </ul>
      </section>
      <section className="card p-4">
        <h2 className="font-semibold text-navy-900 mb-2">{t('reports.scans')}</h2>
        <ul className="text-sm divide-y divide-slate-100">
          {scans.map((s) => (
            <li key={s.id} className="flex justify-between py-2">
              <span className="text-slate-500">{new Date(s.scanDate).toLocaleString()}</span>
              <span>Sec {fmt(s.securityScore, 1)} · H{s.countHigh}/M{s.countMedium}/L{s.countLow}</span>
            </li>
          ))}
          {scans.length === 0 && <li className="text-slate-400 py-2">{t('reports.noScans')}</li>}
        </ul>
      </section>
    </div>
  );
}
