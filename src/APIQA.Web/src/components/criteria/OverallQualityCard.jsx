import {
  CartesianGrid, Line, LineChart, PolarAngleAxis, PolarGrid, PolarRadiusAxis,
  Radar, RadarChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis
} from 'recharts';
import { fmt, gateTone, withProjectWeights } from '../../lib/quality';
import { contribution, deltas, gateReason, num, PASS, WARN } from '../../lib/criterion';
import { useEffect, useState } from 'react';
import { projectsApi } from '../../services/apiClient';
import { useLocale } from '../../i18n/LocaleContext';

function weekStart(value) {
  const date = new Date(value);
  const day = date.getDay();
  const shift = day === 0 ? -6 : 1 - day;
  const monday = new Date(date);
  monday.setHours(0, 0, 0, 0);
  monday.setDate(date.getDate() + shift);
  return monday;
}

function reportTrend(runs, locale) {
  return runs
    .filter((run) => run.status === 'completed' && num(run.score) != null)
    .map((run) => {
      const at = new Date(run.finishedAt || run.createdAt);
      return {
        ts: at.getTime(),
        q: num(run.score),
        date: at.toLocaleDateString(locale)
      };
    })
    .filter((row) => Number.isFinite(row.ts))
    .sort((a, b) => a.ts - b.ts);
}

function weekTicks(points) {
  if (!points.length) return [];
  const ticks = [];
  const end = points[points.length - 1].ts;
  for (let ts = weekStart(points[0].ts).getTime(); ts <= end; ts += 7 * 24 * 60 * 60 * 1000)
    ticks.push(ts);
  return ticks;
}

export default function OverallQualityCard({ ctx, afterContribution = null }) {
  const { t, locale } = useLocale();
  const [runs, setRuns] = useState([]);
  useEffect(() => {
    if (!ctx.projectId) {
      setRuns([]);
      return undefined;
    }
    let cancelled = false;
    projectsApi.listRuns(ctx.projectId, 500)
      .then(({ data }) => { if (!cancelled) setRuns(Array.isArray(data) ? data : []); })
      .catch(() => { if (!cancelled) setRuns([]); });
    return () => { cancelled = true; };
  }, [ctx.projectId, ctx.updatedAt]);
  const latest = ctx.latest;
  const averaged = ctx.summary?.scoredEndpoints ? ctx.summary.averageScores : null;
  const scores = averaged || latest?.scores;
  const q = num(ctx.summary?.scoredEndpoints ? ctx.summary.averageScore : latest?.overallScore);
  const rec = num(ctx.summary?.recommendedScore) ?? num(ctx.gate?.passThreshold) ?? 85;
  const tone = gateTone(ctx.summary?.verdict || latest?.status);
  const gateSecurity = num(ctx.summary?.gateSecurity);
  const reasonScores = averaged
    ? { ...averaged, security: gateSecurity ?? averaged.security }
    : latest?.scores;
  const reason = gateReason(
    averaged ? { overallScore: q, scores: reasonScores } : latest,
    ctx.gate,
    t
  );
  const chars = withProjectWeights(ctx.gate);
  const radar = chars.map((c) => ({ k: t(`char.${c.key}`), v: num(scores?.[c.key]) ?? 0, has: num(scores?.[c.key]) != null }));
  const contrib = scores ? chars.map((c) => ({
    k: t(`char.${c.key}`),
    v: contribution(c.weight, scores[c.key]),
    fill: c.color
  })) : [];
  const trend = reportTrend(runs, locale);
  const ticks = weekTicks(trend);
  const prev = ctx.history?.length > 1 ? ctx.history[ctx.history.length - 2] : null;
  const changed = deltas(latest, prev);
  const ring = q == null ? 0 : Math.max(0, Math.min(100, q));
  const ringColor = tone.tone === 'pass' ? '#10b981' : tone.tone === 'warn' ? '#f59e0b' : tone.tone === 'fail' ? '#ef4444' : '#cbd5e1';

  return (
    <section className="overall-card">
      <div className="overall-top">
        <div className="q-ring-wrap">
          <div className="q-ring" style={{ background: `conic-gradient(${ringColor} ${ring * 3.6}deg, #e5e7eb 0)` }}>
            <div>
              <strong>{q == null ? '—' : fmt(q, 1)}</strong>
              <span>Q / {fmt(rec, 0)}</span>
            </div>
          </div>
          <span className={`gate-pill ${tone.tone || 'na'}`}>
            {tone.label}
          </span>
        </div>
        <div className="overall-reason">
          <h2>{t('card.decision')}</h2>
          <p>{reason || t('card.noData')}</p>
        </div>
      </div>
      <article className="chart-card criteria-contrib">
          <h3>{t('card.contributionBar')}</h3>
          {contrib.length ? (
            <>
              <div className="contrib-bar" aria-label={t('card.contributionBar')}>
                {contrib.map((c) => (
                  <i key={c.k} title={`${c.k}: ${c.v == null ? '—' : fmt(c.v, 1)}`} style={{ width: `${Math.max(c.v || 0, 0)}%`, background: c.fill }} />
                ))}
              </div>
              <ul className="contrib-legend">
                {contrib.map((c) => (
                  <li key={c.k}><span style={{ background: c.fill }} />{c.k} · {c.v == null ? t('card.noData') : fmt(c.v, 1)}</li>
                ))}
              </ul>
            </>
          ) : <p className="empty-chart">{t('card.noData')}</p>}
        </article>
      {afterContribution}
      <div className="overall-grid">
        <article className="chart-card">
          <h3>{t('card.qTrend')}</h3>
          <div className="h-56">
            {trend.length ? (
              <ResponsiveContainer>
                <LineChart data={trend} margin={{ top: 8, right: 12, left: 8, bottom: 18 }}>
                  <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
                  <XAxis
                    dataKey="ts"
                    type="number"
                    domain={[ticks[0] ?? 'dataMin', 'dataMax']}
                    ticks={ticks}
                    tick={{ fontSize: 11 }}
                    tickFormatter={(ts) => new Date(ts).toLocaleDateString(locale)}
                    label={{ value: t('card.week'), position: 'insideBottom', offset: -12, fontSize: 11 }}
                  />
                  <YAxis domain={[0, 100]} label={{ value: 'Q', angle: -90, position: 'insideLeft', fontSize: 11 }} />
                  <Tooltip labelFormatter={(ts) => new Date(ts).toLocaleString(locale)} />
                  <ReferenceLine y={PASS} stroke="#10b981" strokeDasharray="4 4" />
                  <ReferenceLine y={WARN} stroke="#f59e0b" strokeDasharray="4 4" />
                  <Line type="monotone" dataKey="q" name="Q" stroke="#163f73" strokeWidth={2} dot={false} />
                </LineChart>
              </ResponsiveContainer>
            ) : <p className="empty-chart">{t('card.noData')}</p>}
          </div>
        </article>
      </div>
      <div className="overall-grid">
        <article className="chart-card">
          <h3>{t('card.changed')}</h3>
          {changed.length === 0 ? (
            <p className="empty-chart">{t('card.noPrev')}</p>
          ) : (
            <table className="delta-table">
              <thead>
                <tr>
                  <th>{t('criteria.name')}</th>
                  <th>{t('card.was')}</th>
                  <th>{t('card.now')}</th>
                  <th>Δ</th>
                </tr>
              </thead>
              <tbody>
                {changed.map((row) => (
                  <tr key={row.key}>
                    <td>{t(`char.${row.key}`)}</td>
                    <td>{fmt(row.was, 1)}</td>
                    <td>{fmt(row.now, 1)}</td>
                    <td className={row.delta < 0 ? 'down' : row.delta > 0 ? 'up' : ''}>
                      {row.delta > 0 ? '+' : ''}{fmt(row.delta, 1)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </article>
        <article className="chart-card radar-card">
          <h3>{t('charts.radar')}</h3>
          <div className="h-64">
            {radar.some((r) => r.has) ? (
              <ResponsiveContainer width="100%" height="100%">
                <RadarChart data={radar}>
                  <PolarGrid stroke="#E2E8F0" />
                  <PolarAngleAxis dataKey="k" tick={{ fontSize: 10, fill: '#64748B' }} />
                  <PolarRadiusAxis domain={[0, 100]} tick={false} axisLine={false} />
                  <Radar dataKey="v" stroke="#163f73" fill="#163f73" fillOpacity={0.28} />
                  <Tooltip />
                </RadarChart>
              </ResponsiveContainer>
            ) : <p className="empty-chart">{t('card.noData')}</p>}
          </div>
          <p className="chart-source">{t('footer')}</p>
        </article>
      </div>
    </section>
  );
}
