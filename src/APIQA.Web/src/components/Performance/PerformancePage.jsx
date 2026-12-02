import {
  Line, LineChart, ResponsiveContainer, Tooltip
} from 'recharts';
import QualityChrome from '../shell/QualityChrome';
import { useQualityContext } from '../../hooks/useQualityContext';
import { asPercent, fmt } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';

const A = '/assets';
const AXIS = ['13:00', '19:00', '01:00', '07:00'];

function sampleTicks(values, count = 4) {
  if (!values.length) return AXIS;
  if (values.length <= count) return values;
  const step = (values.length - 1) / (count - 1);
  return Array.from({ length: count }, (_, i) => values[Math.round(i * step)]);
}

function Card({ title, children, className = '' }) {
  return (
    <article className={`chart-card ${className}`}>
      <h3>{title}</h3>
      {children}
    </article>
  );
}

function clampPct(n) {
  return Math.max(0, Math.min(100, n));
}

export default function PerformancePage() {
  const { t, locale } = useLocale();
  const ctx = useQualityContext();
  const details = ctx.latest?.details || {};
  const gate = ctx.gate || {};
  const p50 = Number(details.p50Ms || 0);
  const p95 = Number(details.p95Ms || 0);
  const rps = Number(details.rps || 0);
  const errPct = asPercent(details.errorRate) ?? 0;
  const availPct = asPercent(details.availability) ?? 0;
  const slaP95 = gate.slaP95Ms ?? 200;
  const targetRps = gate.targetRps ?? 400;

  const series = ctx.history.map((h) => ({
    t: new Date(h.measuredAt).toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit' }),
    p50: h.details?.p50Ms ?? 0,
    p95: h.details?.p95Ms ?? 0,
    rps: h.details?.rps ?? 0
  }));

  const rtMax = 400;
  const rpsMax = 500;
  const slo = [
    {
      label: t('slo.response'),
      result: `${fmt(p95, 0)} ms / SLO <${slaP95} ms`,
      fill: clampPct((p95 / rtMax) * 100),
      marker: clampPct((slaP95 / rtMax) * 100),
      note: `0–${rtMax} ms · ${t('charts.lowerBetter')}`,
      miss: p95 > 0 && p95 >= slaP95
    },
    {
      label: t('slo.throughput'),
      result: `${fmt(rps, 0)} req/s / SLO >${targetRps} req/s`,
      fill: clampPct((rps / rpsMax) * 100),
      marker: clampPct((targetRps / rpsMax) * 100),
      note: `0–${rpsMax} req/s · ${t('charts.higherBetter')}`,
      miss: rps > 0 && rps < targetRps
    },
    {
      label: t('slo.errors'),
      result: `${fmt(errPct, 1)}% / SLO <1%`,
      fill: clampPct((errPct / 2) * 100),
      marker: 50,
      note: `0–2% · ${t('charts.lowerBetter')}`,
      miss: errPct >= 1
    },
    {
      label: t('slo.availability'),
      result: `${fmt(availPct, 1)}% / SLO >99.5%`,
      fill: clampPct(((availPct - 98) / 2) * 100),
      marker: 75,
      note: `98–100% · ${t('charts.higherBetter')}`,
      miss: availPct > 0 && availPct < 99.5
    }
  ];
  const outside = slo.filter((s) => s.miss).length;

  const percentiles = [
    { label: 'P50', value: p50 || 200, cls: '' },
    { label: 'P75', value: p50 && p95 ? p50 + (p95 - p50) * 0.5 : 275, cls: 'p2' },
    { label: 'P90', value: p50 && p95 ? p50 + (p95 - p50) * 0.8 : 350, cls: 'p3' },
    { label: 'P95', value: p95 || 425, cls: 'p4' },
    { label: 'P99', value: p95 ? p95 * 1.2 : 625, cls: '' }
  ];
  const pMax = Math.max(...percentiles.map((p) => p.value), 1);

  return (
    <>
      <QualityChrome ctx={ctx} />
      <div className="performance-row">
        <Card title={t('charts.response24')} className="line-card">
          <span className="chart-unit blue-line">ms</span>
          <p className="chart-note">{series.length ? t('charts.liveRt') : t('charts.mock')}</p>
          <div className="line-chart">
            {series.length ? (
              <ResponsiveContainer>
                <LineChart data={series}>
                  <Tooltip />
                  <Line type="monotone" dataKey="p50" stroke="#2563eb" strokeWidth={2} dot={false} />
                  <Line type="monotone" dataKey="p95" stroke="#7c3aed" strokeWidth={2} dot={false} />
                </LineChart>
              </ResponsiveContainer>
            ) : (
              <>
                <img src={`${A}/1e213.svg`} alt="" />
                <img src={`${A}/c7f60.svg`} alt="" />
              </>
            )}
          </div>
          <div className="axis">
            {sampleTicks(series.map((s) => s.t)).map((t) => (
              <span key={t}>{t}</span>
            ))}
          </div>
        </Card>
        <Card title={t('charts.throughput24')} className="line-card">
          <span className="chart-unit green-line">req/s</span>
          <p className="chart-note">{series.length ? t('charts.liveRps') : t('charts.mock')}</p>
          <div className="line-chart">
            {series.length ? (
              <ResponsiveContainer>
                <LineChart data={series}>
                  <Tooltip />
                  <Line type="monotone" dataKey="rps" stroke="#10b981" strokeWidth={2} dot={false} />
                </LineChart>
              </ResponsiveContainer>
            ) : (
              <>
                <img src={`${A}/2cedf.svg`} alt="" />
                <img src={`${A}/e2a2b.svg`} alt="" />
              </>
            )}
          </div>
          <div className="axis">
            {sampleTicks(series.map((s) => s.t)).map((t) => (
              <span key={`${t}-rps`}>{t}</span>
            ))}
          </div>
        </Card>
      </div>
      <div className="performance-row comparison">
        <Card title={t('charts.slo')} className="slo-card">
          <span className="outside">{t('charts.outside', { n: outside })}</span>
          <div className="slo-list">
            {slo.map((item) => (
              <div className="slo-item" key={item.label}>
                <div>
                  <span>{item.label}</span>
                  <strong>{item.result}</strong>
                </div>
                <div className="slo-bar">
                  <i style={{ width: `${item.fill}%` }} />
                  <b style={{ left: `${item.marker}%` }} />
                </div>
                <small>{item.note}</small>
              </div>
            ))}
          </div>
        </Card>
        <Card title={t('charts.percentiles')} className="percentile-card">
          <p className="chart-note">{t('charts.lastMeasure')}</p>
          <div className="percentiles">
            {percentiles.map((p) => (
              <div key={p.label}>
                <strong>≈{Math.round(p.value)}</strong>
                <i className={p.cls} style={{ height: (p.value / pMax) * 180 }} />
                <small>{p.label}</small>
              </div>
            ))}
          </div>
        </Card>
      </div>
    </>
  );
}
