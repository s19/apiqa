import { asPercent, clock, fmt, gateTone } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from './PageHeader';
import MenuSelect from './MenuSelect';

const A = '/assets';

function StatusBadge({ kind, ok }) {
  if (ok === true) {
    return <span className="pass">{kind === 'throughput' ? '↑' : '✓ PASS'}</span>;
  }
  if (ok === false) {
    if (kind === 'throughput' || kind === 'error') {
      return <span className="pass">↓</span>;
    }
    return (
      <span className="warning">
        <img src={`${A}/52c90.svg`} alt="" />
      </span>
    );
  }
  return <span className="pass">—</span>;
}

function MetricCard({ title, value, unit, threshold, ok, tone, icon, kind }) {
  return (
    <article className="metric-card">
      <div className="metric-top">
        <div className="metric-label">
          <span className={`metric-icon ${tone}`}>
            <img src={`${A}/${icon}`} alt="" />
          </span>
          {title}
        </div>
        <StatusBadge kind={kind} ok={ok} />
      </div>
      <div>
        <strong>{value}</strong> <span className="unit">{unit}</span>
      </div>
      <p>{threshold}</p>
    </article>
  );
}

export default function QualityChrome({ ctx }) {
  const { latest, summary, gate, selectedEndpoint, selectedProject, endpoints } = ctx;
  const { t, locale } = useLocale();
  const details = latest?.details || {};
  const p95 = details.p95Ms;
  const rps = details.rps;
  const errPct = asPercent(details.errorRate);
  const availPct = asPercent(details.availability);
  const slaP95 = gate?.slaP95Ms ?? 200;
  const targetRps = gate?.targetRps ?? 400;
  const tone = gateTone(latest?.status || summary?.projectGate);

  const download = () => {
    const blob = new Blob([
      `ETC API Quality Assessment\n${selectedEndpoint?.name || 'API'}\nQuality status: ${tone.label}\nScore: ${fmt(latest?.overallScore ?? summary?.averageScore, 0)}`
    ], { type: 'text/plain' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'api-quality-report.txt';
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <>
      <PageHeader title={t('header.title')} subtitle={t('header.subtitle')}>
        <button className="refresh" type="button" onClick={ctx.reload}>{t('header.refresh')}</button>
        <span className="update-chip">{t('header.updated', { time: clock(ctx.updatedAt || latest?.measuredAt, locale) })}</span>
      </PageHeader>
      <div className="filter-bar">
        <b>API</b>
        <span>{t('header.version')}</span>
        <span>
          {t('header.env')} <em>{t('header.production')}</em>
        </span>
        {endpoints.length > 1 ? (
          <MenuSelect
            ariaLabel="API"
            value={ctx.endpointId}
            onChange={ctx.selectEndpoint}
            options={endpoints.map((endpoint) => ({ value: endpoint.id, label: endpoint.name }))}
          />
        ) : (
          <strong>{selectedEndpoint?.name || selectedProject?.name || t('projects.none')}</strong>
        )}
        <mark>⚠ {tone.label}</mark>
        <button type="button" onClick={download}>
          <img src={`${A}/82ad1.svg`} alt="" />
          {t('header.download')}
        </button>
      </div>
      {ctx.error && <p className="login-error">{ctx.error}</p>}
      <section className="metric-grid">
        <MetricCard
          title="Response Time"
          value={fmt(p95, 0)}
          unit="ms"
          threshold={t('metric.thresholdLt', { n: slaP95, unit: 'ms' })}
          ok={p95 == null ? null : p95 < slaP95}
          kind="response"
          tone="blue"
          icon="e0683.svg"
        />
        <MetricCard
          title="Throughput"
          value={fmt(rps, 0)}
          unit="req/s"
          threshold={t('metric.thresholdGt', { n: targetRps, unit: 'r/s' })}
          ok={rps == null ? null : rps >= targetRps}
          kind="throughput"
          tone="purple"
          icon="e6f0d.svg"
        />
        <MetricCard
          title="Error Frequency"
          value={fmt(errPct, 1)}
          unit="%"
          threshold={t('metric.thresholdLt', { n: '1', unit: '%' })}
          ok={errPct == null ? null : errPct < 1}
          kind="error"
          tone="red"
          icon="8bd0d.svg"
        />
        <MetricCard
          title="Availability"
          value={fmt(availPct, 1)}
          unit="%"
          threshold={t('metric.thresholdGt', { n: '99.5', unit: '%' })}
          ok={availPct == null ? null : availPct >= 99.5}
          kind="availability"
          tone="green"
          icon="d2463.svg"
        />
      </section>
    </>
  );
}
