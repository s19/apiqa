import { useEffect, useMemo, useState } from 'react';
import { useParams } from 'react-router-dom';
import {
  Bar, BarChart, CartesianGrid, Cell, Legend, Line, LineChart, Pie, PieChart,
  ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis
} from 'recharts';
import { useQualityContext } from '../../hooks/useQualityContext';
import { securityApi } from '../../services/apiClient';
import { fmt } from '../../lib/quality';
import {
  ABS_MIN_SEC, MIN_SEC, TTFB_SLA_MS, asPct, extrasOf, metricsOf, num
} from '../../lib/criterion';
import { useLocale } from '../../i18n/LocaleContext';
import CriterionShell, { Check, Missing, Submetric, Value } from './CriterionShell';
import OverallQualityCard from './OverallQualityCard';
import PageHeader from '../shell/PageHeader';

function SubTable({ children }) {
  const { t } = useLocale();
  return (
    <div className="criterion-block overflow-x-auto">
      <h3>{t('card.submetrics')}</h3>
      <table className="sub-table">
        <thead>
          <tr>
            <th>{t('card.metric')}</th>
            <th>{t('card.value')}</th>
            <th>{t('card.goal')}</th>
            <th>{t('card.met')}</th>
          </tr>
        </thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  );
}

function ChartBox({ title, children, empty }) {
  return (
    <article className="chart-card">
      <h3>{title}</h3>
      <div className="h-56">{empty ? <p className="empty-chart">{empty}</p> : children}</div>
    </article>
  );
}

function PerfBody({ ctx }) {
  const { t, locale } = useLocale();
  const m = metricsOf(ctx.latest).perf || {};
  const d = ctx.latest?.details || {};
  const gate = ctx.gate || {};
  const errorRate = asPct(m.errorRate ?? d.errorRate);
  const p95 = num(m.p95Ms ?? d.p95Ms);
  const p50 = num(m.p50Ms ?? d.p50Ms);
  const rps = num(m.actualRps ?? d.rps);
  const ttfb = num(m.ttfbMs ?? d.ttfbMs);
  const slaP95 = gate.slaP95Ms ?? 500;
  const slaP50 = gate.slaP50Ms ?? 200;
  const targetRps = gate.targetRps ?? 100;
  const vs = [
    { name: 'p50', fact: p50, sla: slaP50 },
    { name: 'p95', fact: p95, sla: slaP95 },
    { name: 'TTFB', fact: ttfb, sla: TTFB_SLA_MS }
  ].filter((x) => x.fact != null);
  const p95Trend = (ctx.history || []).map((h) => ({
    t: new Date(h.measuredAt).toLocaleDateString(locale),
    p95: num(h.metrics?.perf?.p95Ms ?? h.details?.p95Ms)
  })).filter((r) => r.p95 != null);
  const extras = extrasOf(ctx.latest);
  const perc = extras.percentiles || [
    p50 != null ? { label: 'p50', value: p50 } : null,
    p95 != null ? { label: 'p95', value: p95 } : null
  ].filter(Boolean);
  const pMax = Math.max(...perc.map((p) => p.value), 1);

  return (
    <>
      <SubTable>
        <Submetric name="errorRate" weight={0.3} value={errorRate} unit="%" goal={t('card.nearZero')} ok={errorRate == null ? null : errorRate < 1} />
        <Submetric name="p95" weight={0.25} value={p95} unit=" мс" goal={`≤ ${slaP95} ${t('card.ms')}`} ok={p95 == null ? null : p95 <= slaP95} />
        <Submetric name="p50" weight={0.2} value={p50} unit=" мс" goal={`≤ ${slaP50} ${t('card.ms')}`} ok={p50 == null ? null : p50 <= slaP50} />
        <Submetric name="actualRps" weight={0.15} value={rps} unit="" goal={`≥ ${targetRps} RPS`} ok={rps == null ? null : rps >= targetRps} />
        <Submetric name="TTFB" weight={0.1} value={ttfb} unit=" мс" goal={`≤ ${TTFB_SLA_MS} ${t('card.ms')}`} ok={ttfb == null ? null : ttfb <= TTFB_SLA_MS} />
      </SubTable>
      {rps != null && (
        <div className="rps-progress">
          <span>RPS</span>
          <div><i style={{ width: `${Math.min(100, (rps / targetRps) * 100)}%` }} /></div>
          <b><Value value={rps} digits={0} /> / {targetRps}</b>
        </div>
      )}
      <div className="overall-grid">
        <ChartBox title={t('card.vsSla')} empty={vs.length ? null : t('card.noData')}>
          <ResponsiveContainer>
            <BarChart data={vs}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="name" />
              <YAxis />
              <Tooltip />
              <Bar dataKey="fact" name={t('card.fact')} fill="#163f73" />
              <Bar dataKey="sla" name={t('card.sla')} fill="#c9a64b" />
            </BarChart>
          </ResponsiveContainer>
        </ChartBox>
        <ChartBox title={t('card.p95Trend')} empty={p95Trend.length ? null : t('card.noData')}>
          <ResponsiveContainer>
            <LineChart data={p95Trend}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="t" tick={{ fontSize: 11 }} />
              <YAxis />
              <Tooltip />
              <ReferenceLine y={slaP95} stroke="#ef4444" strokeDasharray="4 4" />
              <Line type="monotone" dataKey="p95" stroke="#2563eb" strokeWidth={2} dot={false} />
            </LineChart>
          </ResponsiveContainer>
        </ChartBox>
      </div>
      <ChartBox title={t('card.percentiles')} empty={perc.length ? null : t('card.noData')}>
        <div className="percentiles">
          {perc.map((p) => (
            <div key={p.label}>
              <strong>{Math.round(p.value)}</strong>
              <i style={{ height: (p.value / pMax) * 160 }} />
              <small>{p.label}</small>
            </div>
          ))}
        </div>
      </ChartBox>
    </>
  );
}

function RelBody({ ctx }) {
  const { t, locale } = useLocale();
  const m = metricsOf(ctx.latest).rel || {};
  const d = ctx.latest?.details || {};
  const extras = extrasOf(ctx.latest);
  const avail = asPct(m.availability ?? d.availability);
  const err = asPct(m.errorRate ?? d.errorRate);
  const fault = asPct(m.faultTolerance);
  const integ = asPct(m.dataIntegrity);
  const mttr = num(m.mttrMinutes);
  const mttrMeasured = extras.mttrMeasured !== false && mttr != null && !(mttr === 0 && extras.mttrMeasured === false);
  const series = (ctx.history || []).map((h) => ({
    t: new Date(h.measuredAt).toLocaleDateString(locale),
    availability: asPct(h.metrics?.rel?.availability ?? h.details?.availability),
    reliability: num(h.scores?.reliability)
  }));
  const status = extras.httpStatus;
  const pie = status ? [
    { name: '2xx', v: status['2xx'] || 0, fill: '#10b981' },
    { name: '4xx', v: status['4xx'] || 0, fill: '#f59e0b' },
    { name: '5xx', v: status['5xx'] || 0, fill: '#ef4444' }
  ] : [];

  return (
    <>
      <SubTable>
        <Submetric name="availability" weight={0.4} value={avail} unit="%" goal="≥ 99.5%" ok={avail == null ? null : avail >= 99.5} />
        <Submetric name="errorRate" weight={0.2} value={err} unit="%" goal={t('card.lowerBetter')} ok={err == null ? null : err < 1} />
        <Submetric name="faultTolerance" weight={0.2} value={fault} unit="%" goal={t('card.client4xx')} ok={fault == null ? null : fault >= 95} />
        <Submetric name="dataIntegrity" weight={0.2} value={integ} unit="%" goal={t('card.nearHundred')} ok={integ == null ? null : integ >= 99} />
      </SubTable>
      <div className="mttr-row">
        <span>MTTR</span>
        {mttr == null ? (
          <span className="badge-ok">{t('report.byRegulation')}</span>
        ) : (
          <>
            <b><Value value={mttr} digits={0} suffix={` ${t('card.min')}`} /></b>
            <span className={mttr > 30 ? 'badge-fail' : 'badge-ok'}>
              {mttr > 30 ? t('card.penaltyOn') : t('card.penaltyOff')}
            </span>
          </>
        )}
      </div>
      <div className="overall-grid">
        <ChartBox title={t('reliability.chart')} empty={series.some((s) => s.availability != null) ? null : t('card.noData')}>
          <ResponsiveContainer>
            <LineChart data={series}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="t" tick={{ fontSize: 11 }} />
              <YAxis domain={[0, 100]} />
              <Tooltip />
              <Line type="monotone" dataKey="availability" name="Availability" stroke="#2563eb" />
              <Line type="monotone" dataKey="reliability" name="Reliability" stroke="#10b981" />
            </LineChart>
          </ResponsiveContainer>
        </ChartBox>
        <ChartBox title={t('card.statusShare')} empty={pie.length ? null : t('card.noData')}>
          <ResponsiveContainer>
            <PieChart>
              <Pie data={pie} dataKey="v" nameKey="name" innerRadius={50} outerRadius={80}>
                {pie.map((p) => <Cell key={p.name} fill={p.fill} />)}
              </Pie>
              <Legend />
              <Tooltip />
            </PieChart>
          </ResponsiveContainer>
        </ChartBox>
      </div>
    </>
  );
}

function ScalBody({ ctx }) {
  const { t } = useLocale();
  const m = metricsOf(ctx.latest).scal || {};
  const extras = extrasOf(ctx.latest);
  const stages = extras.stages || {};
  const stageVus = [1, 4, 8];
  const stageRows = ['low', 'mid', 'high'].map((k) => stages[k]).filter(Boolean).map((s, i) => ({
    name: `VU ${s.vus ?? stageVus[i]}`,
    rps: num(s.rps),
    p95: num(s.p95Ms ?? s.p95),
    ideal: i === 0 ? num(s.rps) : (num(stages.low?.rps) ?? 0) * ((s.vus || stageVus[i]) / (stages.low?.vus || stageVus[0]))
  }));
  const cpu = asPct(m.cpuUsage);
  const mem = asPct(m.memoryUsage);
  const src = extras.resourceSource;
  const limits = extras.resourceLimits;

  return (
    <>
      {extras.testServer === true && <p className="criterion-source"><span className="badge-warn">{t('projects.allowHttp')}</span></p>}
      <SubTable>
        <Submetric name="throughputScaling" weight={0.35} value={asPct(m.throughputScaling)} unit="%" goal={t('card.linearScale')} ok={num(m.throughputScaling) == null ? null : num(m.throughputScaling) >= 0.8} />
        <Submetric name="latencyDegradation" weight={0.25} value={asPct(m.latencyDegradation)} unit="%" goal={t('card.noDegrade')} ok={num(m.latencyDegradation) == null ? null : num(m.latencyDegradation) <= 0.3} />
        <Submetric name="cpuUsage" weight={0.2} value={cpu} unit="%" goal={t('card.lowerBetter')} ok={cpu == null ? null : cpu < 80} />
        <Submetric name="memoryUsage" weight={0.2} value={mem} unit="%" goal={t('card.lowerBetter')} ok={mem == null ? null : mem < 80} />
      </SubTable>
      <p className="criterion-source">
        {t('card.resourceSource')}: {src || t('card.noData')}
        {src === 'fallback' && <span className="badge-warn">{t('card.fallback')}</span>}
        {limits ? ` · ${t('card.limits')}: ${limits.cpu || ''} ${limits.ram || ''}` : ` · ${t('card.limitsUnknown')}`}
      </p>
      <div className="overall-grid">
        <ChartBox title={t('card.rpsStages')} empty={stageRows.length ? null : t('card.noData')}>
          <ResponsiveContainer>
            <LineChart data={stageRows}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="name" />
              <YAxis />
              <Tooltip />
              <Line type="monotone" dataKey="rps" name="RPS" stroke="#163f73" strokeWidth={2} />
              <Line type="monotone" dataKey="ideal" name={t('card.ideal')} stroke="#94a3b8" strokeDasharray="6 4" />
            </LineChart>
          </ResponsiveContainer>
        </ChartBox>
        <ChartBox title={t('card.p95Stages')} empty={stageRows.some((s) => s.p95 != null) ? null : t('card.noData')}>
          <ResponsiveContainer>
            <BarChart data={stageRows}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="name" />
              <YAxis />
              <Tooltip />
              <Bar dataKey="p95" fill="#7c3aed" />
            </BarChart>
          </ResponsiveContainer>
        </ChartBox>
      </div>
    </>
  );
}

function FuncBody({ ctx }) {
  const { t } = useLocale();
  const m = metricsOf(ctx.latest).func || {};
  const matrix = extrasOf(ctx.latest).funcMatrix || [];
  const checks = ['completeness', 'correctness', 'contractConformance', 'httpCompliance', 'idempotency'];
  return (
    <>
      <SubTable>
        <Submetric name="completeness" weight={0.25} value={asPct(m.completeness)} unit="%" goal={t('card.documentedStatus')} ok={num(m.completeness) == null ? null : num(m.completeness) >= 0.95} />
        <Submetric name="correctness" weight={0.25} value={asPct(m.correctness)} unit="%" goal={t('card.correct')} ok={num(m.correctness) == null ? null : num(m.correctness) >= 0.95} />
        <Submetric name="contractConformance" weight={0.2} value={asPct(m.contractConformance)} unit="%" goal={t('card.schema')} ok={num(m.contractConformance) == null ? null : num(m.contractConformance) >= 0.95} />
        <Submetric name="httpCompliance" weight={0.2} value={asPct(m.httpCompliance)} unit="%" goal="404 / 405 / HEAD" ok={num(m.httpCompliance) == null ? null : num(m.httpCompliance) >= 0.95} />
        <Submetric name="idempotency" weight={0.1} value={asPct(m.idempotency)} unit="%" goal={t('card.sameResult')} ok={num(m.idempotency) == null ? null : num(m.idempotency) >= 0.95} />
      </SubTable>
      <ChartBox title={t('card.funcMatrix')} empty={matrix.length ? null : t('card.noData')}>
        <table className="matrix-table">
          <thead>
            <tr>
              <th>{t('card.endpoint')}</th>
              {checks.map((c) => <th key={c}>{c}</th>)}
            </tr>
          </thead>
          <tbody>
            {matrix.map((row) => (
              <tr key={row.endpoint}>
                <td>{row.endpoint}</td>
                {checks.map((c) => <td key={c}><Check ok={row[c]} /></td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </ChartBox>
    </>
  );
}

function SecBody({ ctx, alerts, scan }) {
  const { t } = useLocale();
  const m = metricsOf(ctx.latest).sec || {};
  const testServer = extrasOf(ctx.latest).testServer === true;
  const high = num(m.countHigh);
  const med = num(m.countMedium);
  const low = num(m.countLow);
  const info = num(m.countInfo);
  const port = metricsOf(ctx.latest).port || {};
  const extras = extrasOf(ctx.latest);
  const secrets = extras.secrets || [];
  const secretsCount = num(m.hardcodedSecretsCount ?? port.hardcodedSecretsCount);
  const secretsTotal = num(m.totalChecks ?? port.totalChecks);
  const secretsRatio = secretsCount == null && secretsTotal == null
    ? null
    : (secretsTotal > 0 ? Math.min(1, (secretsCount || 0) / secretsTotal) : ((secretsCount || 0) > 0 ? 1 : 0));
  const score = num(ctx.latest?.scores?.security);
  const steps = [
    { name: '100', v: 100 },
    { name: 'High', v: -(high || 0) * 30 },
    { name: 'Medium', v: -(med || 0) * 10 },
    { name: 'Low', v: -(low || 0) * 3 },
    { name: 'Info', v: -(info || 0) * 0.5 },
    { name: t('card.flags'), v: -(m.authEnforcementFailed ? 25 : 0) - (testServer ? 0 : (m.tlsDisabled ? 30 : 0)) - (m.sensitiveDataExposed ? 20 : 0) },
    { name: 'Secrets', v: secretsRatio == null ? 0 : -20 * secretsRatio }
  ];
  let acc = 0;
  const water = steps.map((s) => {
    acc += s.v;
    return { ...s, acc: Math.max(0, acc) };
  });
  const pie = [
    { name: 'High', v: high || 0, fill: '#ef4444' },
    { name: 'Medium', v: med || 0, fill: '#f59e0b' },
    { name: 'Low', v: low || 0, fill: '#eab308' },
    { name: 'Info', v: info || 0, fill: '#94a3b8' }
  ];

  return (
    <>
      {score != null && score < ABS_MIN_SEC && <p className="block-banner">{t('card.releaseBlock')}</p>}
      <div className="sec-flags">
        <span>{t('card.minSec')}: <b>{MIN_SEC}</b> · Sec <Value value={score} /></span>
        <Check ok={m.authEnforcementFailed == null ? null : !m.authEnforcementFailed} yes={m.authDeclared === false ? t('card.authOpen') : t('card.authOk')} no={t('card.authFail')} />
        <Check ok={testServer ? true : (m.tlsDisabled == null ? null : !m.tlsDisabled)} yes={testServer ? t('report.testServer') : t('card.tlsOn')} no={t('card.tlsOff')} />
        <Check ok={m.sensitiveDataExposed == null ? null : !m.sensitiveDataExposed} yes={t('card.dataOk')} no={t('card.dataLeak')} />
      </div>
      <SubTable>
        <Submetric name="hardcodedSecretsCount" value={secretsCount} unit="" goal="0" ok={secretsCount == null ? null : secretsCount === 0} />
      </SubTable>
      <section className="criterion-block">
        <h3>semgrep</h3>
        {secretsCount === 0 && <p className="check-yes">{t('card.noSecrets')}</p>}
        {secrets.length > 0 && (
          <ul className="diag-list">
            {secrets.map((s, i) => <li key={i}>{s.file}:{s.line}</li>)}
          </ul>
        )}
        {secretsCount == null && secrets.length === 0 && <Missing />}
      </section>
      <div className="overall-grid">
        <ChartBox title={t('card.findings')} empty={high == null && med == null ? t('card.noData') : null}>
          <ResponsiveContainer>
            <PieChart>
              <Pie data={pie} dataKey="v" nameKey="name" innerRadius={45} outerRadius={75}>
                {pie.map((p) => <Cell key={p.name} fill={p.fill} />)}
              </Pie>
              <Legend />
              <Tooltip />
            </PieChart>
          </ResponsiveContainer>
        </ChartBox>
        <ChartBox title={t('card.waterfall')} empty={high == null && med == null ? t('card.noData') : null}>
          <ResponsiveContainer>
            <BarChart data={water}>
              <XAxis dataKey="name" tick={{ fontSize: 11 }} />
              <YAxis domain={[0, 100]} />
              <Tooltip />
              <Bar dataKey="acc" fill="#163f73" />
            </BarChart>
          </ResponsiveContainer>
        </ChartBox>
      </div>
      <section className="criterion-block">
        <h3>{t('card.zapTable')}</h3>
        {!alerts?.length ? <p className="empty-chart">{t('card.noData')}</p> : (
          <table className="sub-table">
            <thead>
              <tr>
                <th>{t('card.alert')}</th>
                <th>{t('card.risk')}</th>
                <th>URL</th>
                <th>CWE</th>
                <th>{t('card.solution')}</th>
              </tr>
            </thead>
            <tbody>
              {alerts.map((a) => (
                <tr key={a.alertId + a.url}>
                  <td>{a.name}</td>
                  <td>{a.risk}</td>
                  <td className="url-cell">{a.url}</td>
                  <td>{a.cweId || '—'}</td>
                  <td>{a.solution}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {scan?.reportUrl && <p className="criterion-source">ZAP: {scan.reportUrl}</p>}
      </section>
    </>
  );
}

function CompBody({ ctx }) {
  const { t, locale } = useLocale();
  const m = metricsOf(ctx.latest).comp || {};
  const extras = extrasOf(ctx.latest);
  const breaking = extras.oasdiff?.changes || [];
  const spectralHist = (ctx.history || []).map((h) => ({
    t: new Date(h.measuredAt).toLocaleDateString(locale),
    errors: h.extras?.spectral?.errors,
    warnings: h.extras?.spectral?.warnings
  })).filter((r) => r.errors != null || r.warnings != null);
  const bc = num(m.backwardCompatibility);

  return (
    <>
      <SubTable>
        <Submetric name="interoperability" weight={0.3} value={asPct(m.interoperability)} unit="%" goal="Accept / Content-Type" ok={num(m.interoperability) == null ? null : num(m.interoperability) >= 0.95} />
        <Submetric name="backwardCompatibility" weight={0.25} value={asPct(m.backwardCompatibility)} unit="%" goal={t('card.noBreaking')} ok={bc == null ? null : bc >= 1} />
        <Submetric name="openApiCompliance" weight={0.25} value={asPct(m.openApiCompliance)} unit="%" goal="Spectral" ok={num(m.openApiCompliance) == null ? null : num(m.openApiCompliance) >= 0.9} />
        <Submetric name="contentNegotiation" weight={0.2} value={asPct(m.contentNegotiation)} unit="%" goal="406 / 415" ok={num(m.contentNegotiation) == null ? null : num(m.contentNegotiation) >= 0.95} />
      </SubTable>
      <p>
        {bc == null ? <Missing /> : bc >= 1
          ? <span className="badge-ok">{t('card.noBreaking')}</span>
          : <span className="badge-fail">{t('card.breaking', { n: extras.oasdiff?.breaking ?? '—' })}</span>}
        {extras.spectral && <span className="ml-3 text-sm text-slate-500">Spectral: {extras.spectral.errors} / {extras.spectral.warnings}</span>}
      </p>
      <ChartBox title={t('card.spectralTrend')} empty={spectralHist.length ? null : t('card.noData')}>
        <ResponsiveContainer>
          <BarChart data={spectralHist}>
            <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
            <XAxis dataKey="t" tick={{ fontSize: 11 }} />
            <YAxis />
            <Tooltip />
            <Bar dataKey="errors" name={t('card.errors')} fill="#ef4444" />
            <Bar dataKey="warnings" name={t('card.warns')} fill="#f59e0b" />
          </BarChart>
        </ResponsiveContainer>
      </ChartBox>
      <section className="criterion-block">
        <h3>{t('card.breakingTable')}</h3>
        {!breaking.length ? <p className="empty-chart">{t('card.noData')}</p> : (
          <table className="sub-table">
            <thead>
              <tr>
                <th>{t('card.method')}</th>
                <th>{t('card.path')}</th>
                <th>{t('card.change')}</th>
              </tr>
            </thead>
            <tbody>
              {breaking.slice(0, 40).map((c, i) => (
                <tr key={i}>
                  <td>{c.method || c.operation || '—'}</td>
                  <td>{c.path || c.id || '—'}</td>
                  <td>{c.text || c.description || c.section || JSON.stringify(c)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>
    </>
  );
}

function DocBody({ ctx }) {
  const { t } = useLocale();
  const m = metricsOf(ctx.latest).doc || {};
  const ops = extrasOf(ctx.latest).docOps || [];
  const bars = [
    { k: 'openApiCoverage', w: 0.4, v: asPct(m.openApiCoverage) },
    { k: 'schemaCompleteness', w: 0.3, v: asPct(m.schemaCompleteness) },
    { k: 'errorCodesCoverage', w: 0.2, v: asPct(m.errorCodesCoverage) }
  ];
  return (
    <>
      {bars.map((b) => (
        <div className="doc-bar" key={b.k}>
          <span>{b.k} ({(b.w * 100).toFixed(0)}%)</span>
          <div><i style={{ width: `${b.v ?? 0}%` }} /></div>
          <b>{b.v == null ? <Missing /> : `${fmt(b.v, 0)}%`}</b>
        </div>
      ))}
      <p className="mttr-row">
        changelogPresence (5%)
        <Check ok={num(m.changelogPresence) == null ? null : num(m.changelogPresence) >= 1} />
      </p>
      <p className="mttr-row">
        readmePresence (5%)
        <Check ok={num(m.readmePresence) == null ? null : num(m.readmePresence) >= 1} />
      </p>
      <ChartBox title={t('card.docMatrix')} empty={ops.length ? null : t('card.noData')}>
        <table className="matrix-table">
          <thead>
            <tr>
              <th>{t('card.operation')}</th>
              <th>summary+description+responses</th>
              <th>2xx schema</th>
              <th>4xx/5xx</th>
            </tr>
          </thead>
          <tbody>
            {ops.map((op) => (
              <tr key={op.id || op.path}>
                <td>{op.method} {op.path}</td>
                <td><Check ok={op.described} /></td>
                <td><Check ok={op.schema} /></td>
                <td><Check ok={op.errors} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </ChartBox>
    </>
  );
}

function PortBody({ ctx }) {
  const { t } = useLocale();
  const m = metricsOf(ctx.latest).port || {};
  const extras = extrasOf(ctx.latest);
  const checks = extras.replaceability || {};
  const labels = {
    envExample: '.env.example',
    docker: 'Dockerfile / compose'
  };
  const matrix = extras.matrix?.versions || extras.matrix?.images || [];

  return (
    <>
      <SubTable>
        <Submetric name="installability (if CI/CD pipeline)" weight={0.375} value={asPct(m.installability)} unit="%" goal="docker compose" ok={num(m.installability) == null ? null : num(m.installability) >= 1} />
        <Submetric name="adaptability" weight={0.375} value={asPct(m.adaptability)} unit="%" goal={t('card.noLatest')} ok={num(m.adaptability) == null ? null : num(m.adaptability) >= 1} />
        <Submetric name="replaceability" weight={0.25} value={asPct(m.replaceability)} unit="%" goal="2/2" ok={num(m.replaceability) == null ? null : num(m.replaceability) >= 1} />
      </SubTable>
      {extras.matrix && <p>{t('card.matrixScore')}: {extras.matrix.passed ?? '—'} / {extras.matrix.total ?? '—'}</p>}
      {(extras.images || []).length > 0 && (
        <ul className="check-list">
          {extras.images.map((image, index) => (
            <li key={`${image.name}-${index}`}>
              <span>{image.name}</span>
              <Check ok={image.ok} />
            </li>
          ))}
        </ul>
      )}
      {matrix.length > 0 && (
        <ul className="check-list">
          {matrix.map((v) => (
            <li key={v.name || v.tag}>
              <span>{v.name || v.tag}</span>
              <Check ok={v.ok ?? v.passed} />
            </li>
          ))}
        </ul>
      )}
      <section className="criterion-block">
        <h3>{t('card.replaceability')}</h3>
        <ul className="check-list">
          {Object.keys(labels).map((k) => (
            <li key={k}>
              <span>{labels[k]}</span>
              <Check ok={checks[k] == null ? null : !!checks[k]} />
            </li>
          ))}
        </ul>
      </section>
    </>
  );
}

const BODIES = {
  performance: PerfBody,
  reliability: RelBody,
  scalability: ScalBody,
  functional: FuncBody,
  security: SecBody,
  compatibility: CompBody,
  documentation: DocBody,
  portability: PortBody
};

function checklistFor(key, ctx) {
  const m = metricsOf(ctx.latest);
  const d = ctx.latest?.details || {};
  const gate = ctx.gate || {};
  if (key === 'performance') {
    const p95 = num(m.perf?.p95Ms ?? d.p95Ms);
    const p50 = num(m.perf?.p50Ms ?? d.p50Ms);
    const rps = num(m.perf?.actualRps ?? d.rps);
    return [
      { label: `p95 ≤ SLA (${gate.slaP95Ms ?? 500} мс)`, ok: p95 == null ? null : p95 <= (gate.slaP95Ms ?? 500) },
      { label: `p50 ≤ SLA (${gate.slaP50Ms ?? 200} мс)`, ok: p50 == null ? null : p50 <= (gate.slaP50Ms ?? 200) },
      { label: `RPS ≥ ${gate.targetRps ?? 100}`, ok: rps == null ? null : rps >= (gate.targetRps ?? 100) }
    ];
  }
  if (key === 'portability') {
    const checks = extrasOf(ctx.latest).replaceability || {};
    return Object.entries(checks).map(([k, v]) => ({ label: k, ok: !!v }));
  }
  return [];
}

function diagnosticsFor(key, ctx) {
  const extras = extrasOf(ctx.latest);
  const list = extras.diagnostics?.[key] || extras.failures || [];
  if (Array.isArray(list) && list.length && typeof list[0] === 'string') return list;
  if (key === 'compatibility' && extras.oasdiff?.breaking) {
    return [`oasdiff: ${extras.oasdiff.breaking} breaking`];
  }
  return Array.isArray(list) ? list.map((x) => x.message || JSON.stringify(x)) : [];
}

export function CriterionDetail({ criterionKey, ctx, embedded = false }) {
  const { t } = useLocale();
  const [alerts, setAlerts] = useState([]);
  const [scan, setScan] = useState(null);
  const Body = BODIES[criterionKey];

  useEffect(() => {
    if (criterionKey !== 'security' || !ctx.endpointId) return undefined;
    let cancelled = false;
    securityApi.history(ctx.endpointId).then((r) => {
      const latest = r.data?.[0];
      if (!latest || cancelled) return undefined;
      setScan(latest);
      return securityApi.alerts(latest.id).then((a) => { if (!cancelled) setAlerts(a.data || []); });
    }).catch(() => { if (!cancelled) { setScan(null); setAlerts([]); } });
    return () => { cancelled = true; };
  }, [criterionKey, ctx.endpointId]);

  const checklist = useMemo(
    () => (criterionKey ? checklistFor(criterionKey, ctx) : []),
    [criterionKey, ctx.latest, ctx.gate]
  );
  const diagnostics = useMemo(
    () => (criterionKey ? diagnosticsFor(criterionKey, ctx) : []),
    [criterionKey, ctx.latest]
  );

  if (!Body) return <p className="text-slate-500">{t('card.noData')}</p>;

  return (
    <CriterionShell
      ctx={ctx}
      criterionKey={criterionKey}
      subtitle={t('criteria.subtitle')}
      checklist={checklist}
      diagnostics={diagnostics}
      embedded={embedded}
    >
      <Body ctx={ctx} alerts={alerts} scan={scan} />
    </CriterionShell>
  );
}

export default function CriterionPage() {
  const { t } = useLocale();
  const { key } = useParams();
  const ctx = useQualityContext();

  if (!key) {
    return (
      <div className="space-y-4">
        <PageHeader title={t('criteria.title')} subtitle={t('criteria.subtitle')} />
        <OverallQualityCard ctx={ctx} />
      </div>
    );
  }

  return <CriterionDetail criterionKey={key} ctx={ctx} />;
}
